# Run on Primary server as the Windows user that already runs Plex, with Administrator rights.
$ErrorActionPreference='Stop'
$server=''
$monitor=''
function Read-LanAddress([string]$Prompt,[string]$Default){
    $value=Read-Host "$Prompt [$Default]"
    if([string]::IsNullOrWhiteSpace($value)){$value=$Default}
    if($value -notmatch '^\d{1,3}(\.\d{1,3}){3}$'){throw 'Enter a private IPv4 address.'}
    $ip=$null
    if(-not [Net.IPAddress]::TryParse($value,[ref]$ip) -or $ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork){throw 'Invalid IPv4 address.'}
    $parts=$ip.GetAddressBytes()
    if(-not ($parts[0] -eq 10 -or ($parts[0] -eq 172 -and $parts[1] -ge 16 -and $parts[1] -le 31) -or ($parts[0] -eq 192 -and $parts[1] -eq 168))){throw 'Private LAN addresses only.'}
    return $ip.ToString()
}
$server=Read-LanAddress 'This server LAN IPv4' $server
$monitor=Read-LanAddress 'Home Lab dashboard LAN IPv4' $monitor

$port=8447
$task='Home Lab Community Plex Recovery Agent'
$rule='Home Lab Community Plex Recovery - Monitor Only'
$dir=Join-Path $env:ProgramData 'HomeLabCommunityPlexControl'
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
$account=$identity.Name
if(-not ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Run as Administrator.'}
$nic=Get-NetIPAddress -AddressFamily IPv4 -IPAddress $server -ErrorAction SilentlyContinue | Select-Object -First 1
if(!$nic){throw "This is not Primary server ($server). No changes made."}
if((Test-Path -LiteralPath $dir) -or (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) -or (Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue)){throw 'An existing recovery installation was found; no changes made.'}
if(Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue){throw "Port $port is already in use."}
$plex=@(Get-CimInstance Win32_Process -Filter "Name='Plex Media Server.exe'")
if($plex.Count -ne 1 -or !$plex[0].ExecutablePath){throw 'Start Plex Media Server normally before installing the agent.'}
$owner=Invoke-CimMethod -InputObject $plex[0] -MethodName GetOwnerSid
if($owner.ReturnValue -ne 0 -or $owner.Sid -ne $identity.User.Value -or $plex[0].SessionId -ne (Get-Process -Id $PID).SessionId){throw 'Run under the same logged-in Windows account and session as Plex. No changes made.'}
$exe=$plex[0].ExecutablePath
if(-not (Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Plex executable not found.'}
try {
    $res=Invoke-WebRequest -Uri 'http://127.0.0.1:32400/identity' -UseBasicParsing -TimeoutSec 5
    $machine=([xml]$res.Content).MediaContainer.machineIdentifier
    if(!$machine){throw 'Missing identity'}
}catch{throw 'Plex must respond to its local identity API before the watchdog can be safely configured.'}
Write-Host "Plex executable: $exe"
Write-Host "Plex account: $account"
Write-Host "Installs a limited, logged-in-user agent on HTTPS $server port $port; only $monitor can submit predefined recovery actions. Watchdog starts OFF."
if((Read-Host 'Type YES to proceed') -cne 'YES'){return}
$prefix="https://${server}:8447/"
$ipport="${server}:8447"
$cert=$null;$ssl=$false;$url=$false;$firewall=$false;$registered=$false
try {
    New-Item -ItemType Directory -Path $dir | Out-Null
    $sid='*'+$identity.User.Value+':(OI)(CI)F'
    & icacls.exe $dir /inheritance:r /grant:r $sid '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
    if($LASTEXITCODE -ne 0){throw 'Could not secure the agent directory.'}
    $rng=[Security.Cryptography.RandomNumberGenerator]::Create()
    try{$random=New-Object byte[] 32;$rng.GetBytes($random)}finally{$rng.Dispose()}
    $key=[BitConverter]::ToString($random).Replace('-','').ToLowerInvariant()
    $cert=New-SelfSignedCertificate -DnsName 'HomeLabCommunityPlexControl' -CertStoreLocation 'Cert:\LocalMachine\My' -KeyAlgorithm RSA -KeyLength 2048 -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(3)
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$pin=[BitConverter]::ToString($sha.ComputeHash($cert.RawData)).Replace('-','')}finally{$sha.Dispose()}
    & netsh.exe http add sslcert "ipport=$ipport" "certhash=$($cert.Thumbprint)" 'appid={119b9be2-b59e-4ab2-9c4b-cc0c90e3118b}' 'certstorename=MY'
    if($LASTEXITCODE -ne 0){throw 'HTTPS certificate binding failed.'};$ssl=$true
    & netsh.exe http add urlacl "url=$prefix" "user=$account" 'listen=yes'
    if($LASTEXITCODE -ne 0){throw 'HTTPS URL reservation failed.'};$url=$true
    $agent=@'
$ErrorActionPreference='Stop'
$dir=$PSScriptRoot
$cfg=Get-Content -LiteralPath (Join-Path $dir 'config.json') -Raw | ConvertFrom-Json
$stateFile=Join-Path $dir 'watchdog.json'
$logFile=Join-Path $dir 'activity.log'
$lastAction='Agent started'
$watchdog=$false
$lastAuto=[datetime]::MinValue
$failures=0
$lastManual=[datetime]::MinValue
$health=$false
$nextCheck=[datetime]::MinValue
try {
    $state=Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
    $watchdog=$state.enabled -eq $true
    if($state.lastAuto){$lastAuto=[datetime]::Parse($state.lastAuto).ToUniversalTime()}
} catch {}
function Save-State {
    $tmp=$stateFile+'.tmp'
    @{enabled=$script:watchdog;lastAuto=$script:lastAuto.ToString('o')} | ConvertTo-Json -Compress | Set-Content -LiteralPath $tmp -Encoding UTF8
    if(Test-Path -LiteralPath $stateFile){[IO.File]::Replace($tmp,$stateFile,($stateFile+'.bak'))}else{[IO.File]::Move($tmp,$stateFile)}
}
function Log-Action([string]$message){
    $script:lastAction=(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')+' / '+$message
    Add-Content -LiteralPath $logFile -Value $script:lastAction
}
function Get-PlexProcess {
    $all=@(Get-Process -Name 'Plex Media Server' -ErrorAction SilentlyContinue)
    if($all.Count -eq 0){return $null}
    if($all.Count -ne 1){throw 'Multiple Plex server processes; refusing to modify them.'}
    $p=$all[0]
    if($p.SessionId -ne (Get-Process -Id $PID).SessionId -or $p.Path -ine $cfg.exe){throw 'Plex is running under another session or executable path; refusing to modify it.'}
    return $p
}
function Test-Plex {
    try {
        $r=Invoke-WebRequest -Uri 'http://127.0.0.1:32400/identity' -UseBasicParsing -TimeoutSec 3
        $xml=[xml]$r.Content
        return ($r.StatusCode -eq 200 -and [string]$xml.MediaContainer.machineIdentifier -eq [string]$cfg.machine)
    }catch{return $false}
}
function Recover-Plex([string]$action){
    $p=Get-PlexProcess
    if($action -eq 'start' -and $p){return 'Plex is already running; no duplicate launched.'}
    if($p){
        if($action -eq 'force-restart'){
            # Verify the exact process in this session before terminating it.
            $p.Kill()
            if(-not $p.WaitForExit(12000)){throw 'Plex did not terminate.'}
        }else{
            & "$env:SystemRoot\System32\taskkill.exe" /PID $p.Id 2>&1 | Out-Null
            if(-not $p.WaitForExit(15000)){throw 'Normal shutdown did not complete. Use Force restart only if necessary.'}
        }
    }
    if(Get-PlexProcess){throw 'Plex is already running; no duplicate launched.'}
    if(-not (Test-Path -LiteralPath $cfg.exe -PathType Leaf)){throw 'Plex executable is no longer at the installed location.'}
    Start-Process -FilePath $cfg.exe -WorkingDirectory (Split-Path -Parent $cfg.exe)
    $until=[datetime]::UtcNow.AddSeconds(40)
    do {
        Start-Sleep -Seconds 2
        if(Test-Plex){$script:health=$true;$script:failures=0;return 'Plex restarted and its identity endpoint is responding.'}
    }while([datetime]::UtcNow -lt $until)
    throw 'Plex was launched but did not respond before the verification timeout.'
}
function Safe-Key([string]$supplied){
    if(!$supplied -or $supplied.Length -ne $cfg.key.Length){return $false}
    $diff=0
    for($i=0;$i -lt $supplied.Length;$i++){$diff=$diff -bor ([int][char]$supplied[$i] -bxor [int][char]$cfg.key[$i])}
    return $diff -eq 0
}
function Status([bool]$ok,[string]$message){
    $running=$false
    try{$running=$null -ne (Get-PlexProcess)}catch{}
    return @{ok=$ok;message=$message;running=$running;healthy=$script:health;watchdog=$script:watchdog;lastAction=$script:lastAction;failures=$script:failures}
}
function Send-Reply($ctx,$data,[int]$code=200){
    $bytes=[Text.Encoding]::UTF8.GetBytes(($data | ConvertTo-Json -Compress -Depth 5))
    $ctx.Response.StatusCode=$code
    $ctx.Response.ContentType='application/json; charset=utf-8'
    $ctx.Response.Headers['Cache-Control']='no-store'
    $ctx.Response.KeepAlive=$false
    $ctx.Response.ContentLength64=$bytes.Length
    $ctx.Response.OutputStream.Write($bytes,0,$bytes.Length)
}
$listener=[Net.HttpListener]::new()
$listener.Prefixes.Add("https://$($cfg.server):8447/")
$listener.Start()
Log-Action 'Agent online'
try {
    $pending=$listener.BeginGetContext($null,$null)
    while($listener.IsListening){
        if($pending.AsyncWaitHandle.WaitOne(500)){
            $ctx=$listener.EndGetContext($pending)
            $pending=$listener.BeginGetContext($null,$null)
            try {
                $req=$ctx.Request
                if($req.RemoteEndPoint.Address.ToString() -ne $cfg.monitor -or -not (Safe-Key $req.Headers['X-Control-Key'])){
                    Send-Reply $ctx @{ok=$false} 403
                    continue
                }
                $action=$req.Url.AbsolutePath
                if($req.Url.Query -ne '' -or ($action -eq '/status' -and $req.HttpMethod -ne 'GET') -or ($action -ne '/status' -and $req.HttpMethod -ne 'POST') -or $req.HasEntityBody){
                    Send-Reply $ctx @{ok=$false} 405
                    continue
                }
                if($action -eq '/status'){
                    Send-Reply $ctx (Status $true '')
                    continue
                }
                if($action -notin @('/start','/restart','/force-restart','/watchdog-on','/watchdog-off')){
                    Send-Reply $ctx @{ok=$false} 404
                    continue
                }
                $ok=$true
                try {
                    if($action -eq '/watchdog-on'){
                        $script:watchdog=$true;$script:failures=0
                        Save-State
                        $message='Watchdog enabled; normal recovery only.'
                    }elseif($action -eq '/watchdog-off'){
                        $script:watchdog=$false;$script:failures=0
                        Save-State
                        $message='Watchdog disabled.'
                    }elseif(([datetime]::UtcNow-$lastManual).TotalSeconds -lt 20){
                        $message='Wait 20 seconds between manual recovery attempts.';$ok=$false
                    }else{
                        $lastManual=[datetime]::UtcNow
                        $script:lastAuto=$lastManual
                        Save-State
                        $message=Recover-Plex $action.TrimStart('/')
                    }
                }catch{$ok=$false;$message=$_.Exception.Message}
                $script:health=Test-Plex
                Log-Action ("Manual "+$action+": "+$message)
                Send-Reply $ctx (Status $ok $message)
            }catch{
                try{Send-Reply $ctx @{ok=$false;message='Control request failed.'} 503}catch{}
            }finally{try{$ctx.Response.Close()}catch{}}
        }
        if([datetime]::UtcNow -ge $nextCheck){
            $nextCheck=[datetime]::UtcNow.AddSeconds(20)
            $health=Test-Plex
            if($health){$failures=0}elseif($watchdog){$failures++}
            if($watchdog -and $failures -ge 3 -and ([datetime]::UtcNow-$lastAuto).TotalMinutes -ge 30){
                $lastAuto=[datetime]::UtcNow
                try{
                    Save-State
                    Log-Action 'Watchdog recovery started (normal shutdown only)'
                    $message=Recover-Plex 'restart'
                    Log-Action ("Watchdog: "+$message)
                }catch{
                    $watchdog=$false
                    try{Save-State}catch{}
                    Log-Action ("Watchdog disabled after unsuccessful recovery: "+$_.Exception.Message)
                }
                $health=Test-Plex
                $failures=0
            }
        }
    }
}finally{$listener.Close()}
'@
    $agentPath=Join-Path $dir 'Agent.ps1'
    [IO.File]::WriteAllText($agentPath,$agent)
    @{server=$server;monitor=$monitor;key=$key;exe=$exe;machine=[string]$machine;pin=$pin} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'config.json') -Encoding UTF8
    New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalAddress $server -LocalPort $port -RemoteAddress $monitor -InterfaceAlias $nic.InterfaceAlias -Profile Any | Out-Null
    $firewall=$true
    $launcher=Join-Path $dir 'LaunchHidden.vbs'
    $psExe="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    $vbs='Set shell = CreateObject("WScript.Shell")' + [Environment]::NewLine +
        'result = shell.Run(Chr(34) & "'+$psExe+'" & Chr(34) & " -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File " & Chr(34) & "'+$agentPath+'" & Chr(34), 0, True)' + [Environment]::NewLine +
        'WScript.Quit result'
    [IO.File]::WriteAllText($launcher,$vbs,[Text.Encoding]::ASCII)
    $action=New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\wscript.exe" -Argument ('//B //Nologo "'+$launcher+'"')
    $principal=New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
    $settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $task -Action $action -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $account) -Principal $principal -Settings $settings | Out-Null
    $registered=$true
    Start-ScheduledTask -TaskName $task
    for($i=0;$i -lt 15;$i++){
        if(Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue){break}
        Start-Sleep -Seconds 1
    }
    if(-not (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)){throw 'Agent did not begin listening; inspect the task.'}
    Write-Host "SERVER: $server (HTTPS port 8447)" -ForegroundColor Green
    Write-Host "CONTROL KEY: $key" -ForegroundColor Yellow
    Write-Host "CERTIFICATE SHA256: $pin" -ForegroundColor Yellow
    Write-Host 'Plex recovery agent ready. The watchdog remains disabled until enabled from the monitor.' -ForegroundColor Green
}catch{
    if($registered){Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue;Unregister-ScheduledTask -TaskName $task -Confirm:$false -ErrorAction SilentlyContinue}
    if($firewall){Remove-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue}
    if($url){& netsh.exe http delete urlacl "url=$prefix" | Out-Null}
    if($ssl){& netsh.exe http delete sslcert "ipport=$ipport" | Out-Null}
    if($cert){Remove-Item -LiteralPath ("Cert:\LocalMachine\My\"+$cert.Thumbprint) -ErrorAction SilentlyContinue}
    Write-Warning "Setup did not finish. If you retry, rename the partial folder $dir first. Existing Plex settings were not changed."
    throw
}
