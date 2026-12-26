# Run on Primary server under the logged-in account running PowerPanel Personal, as Administrator.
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

$port=8448
$task='Home Lab Community UPS Monitor'
$rule='Home Lab Community UPS Monitor - Read Only'
$dir=Join-Path $env:ProgramData 'HomeLabCommunityUPS'
$id=[Security.Principal.WindowsIdentity]::GetCurrent()
$account=$id.Name
if(-not ([Security.Principal.WindowsPrincipal]::new($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Run as Administrator.'}
$nic=Get-NetIPAddress -AddressFamily IPv4 -IPAddress $server -ErrorAction SilentlyContinue | Select-Object -First 1
if(!$nic){throw 'This is not Primary server; no changes made.'}
if((Test-Path -LiteralPath $dir) -or (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) -or (Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue)){throw 'A UPS collector installation already exists.'}
if(Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue){throw "Port $port already in use."}
$p=Get-Process -Name 'PowerPanel Personal' -ErrorAction SilentlyContinue | Where-Object {$_.SessionId -eq (Get-Process -Id $PID).SessionId -and $_.MainWindowHandle -ne 0} | Select-Object -First 1
if(!$p){throw 'Open PowerPanel Personal Current Status in this session before installing.'}
$owner=Invoke-CimMethod -InputObject (Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)") -MethodName GetOwnerSid
if($owner.ReturnValue -ne 0 -or $owner.Sid -ne $id.User.Value){throw 'Run the installer under the same account as PowerPanel.'}
Write-Host 'Installs a read-only HTTPS collector for PowerPanel accessibility data. Does not change PowerPanel, its service, the UPS or the Plex agent.'
if((Read-Host 'Type YES to proceed') -cne 'YES'){return}
$prefix="https://${server}:8448/"
$ipport="${server}:8448"
$cert=$null;$ssl=$false;$url=$false;$firewall=$false;$registered=$false
try{
    New-Item -ItemType Directory -Path $dir | Out-Null
    $sid='*'+$id.User.Value+':(OI)(CI)F'
    & icacls.exe $dir /inheritance:r /grant:r $sid '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
    if($LASTEXITCODE -ne 0){throw 'Cannot secure collector directory.'}
    $rng=[Security.Cryptography.RandomNumberGenerator]::Create()
    try{$random=New-Object byte[] 32;$rng.GetBytes($random)}finally{$rng.Dispose()}
    $key=[BitConverter]::ToString($random).Replace('-','').ToLowerInvariant()
    $cert=New-SelfSignedCertificate -DnsName 'HomeLabCommunityUPS' -CertStoreLocation 'Cert:\LocalMachine\My' -KeyAlgorithm RSA -KeyLength 2048 -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(3)
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$pin=[BitConverter]::ToString($sha.ComputeHash($cert.RawData)).Replace('-','')}finally{$sha.Dispose()}
    & netsh.exe http add sslcert "ipport=$ipport" "certhash=$($cert.Thumbprint)" 'appid={2f2fd6a2-afe7-4824-9367-97bc8fb911c4}' 'certstorename=MY'
    if($LASTEXITCODE -ne 0){throw 'HTTPS certificate binding failed.'};$ssl=$true
    & netsh.exe http add urlacl "url=$prefix" "user=$account" 'listen=yes'
    if($LASTEXITCODE -ne 0){throw 'HTTPS URL reservation failed.'};$url=$true
    $agent=@'
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$dir=$PSScriptRoot
$cfg=Get-Content -LiteralPath (Join-Path $dir 'config.json') -Raw | ConvertFrom-Json
function Find-Value($names,[string]$label){
    $idx=[array]::IndexOf($names,$label)
    if($idx -ge 0 -and $idx+1 -lt $names.Count){return [string]$names[$idx+1]}
    return ''
}
function Number([string]$value,[string]$pattern){
    if($value -match $pattern){
        $n=0.0
        if([double]::TryParse($Matches[1].Replace(',','.'),[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$n)){return $n}
    }
    return $null
}
function Parse-Ups($names){
    $s=@{schema='homelabcommunity-ups-v1';available=$false;status='PowerPanel status unavailable';readAt=(Get-Date -Format 'o')}
    $status=$names | Where-Object {$_ -match '^The UPS is|^Unable to establish communication|^PowerPanel Personal Service is'} | Select-Object -First 1
    if($status){$s.status=[string]$status}
    $source=Find-Value $names 'statuspowersuppliedby'
    if(!$source){$source=Find-Value $names 'powersourcelabel'}
    $charge=Number (Find-Value $names 'Remaining battery capacity') '([0-9]+(?:[.,][0-9]+)?)\s*%'
    if($null -eq $charge){$charge=Number (Find-Value $names 'batterycapacitylabel') '([0-9]+(?:[.,][0-9]+)?)\s*%'}
    $runtime=Number (Find-Value $names 'Remaining battery runtime') '([0-9]+(?:[.,][0-9]+)?)\s*min'
    if($null -eq $runtime){$runtime=Number (Find-Value $names 'remainingruntimelabel') '([0-9]+(?:[.,][0-9]+)?)\s*min'}
    $load=Find-Value $names 'UPS load'
    if(!$source -or $source -match '^Unknown$|^--|label$' -or $null -eq $charge -or $charge -lt 0 -or $charge -gt 100 -or $s.status -match 'Unable to establish|not ready'){
        return $s
    }
    $s.available=$true
    $s.source=$source
    $s.charge=$charge
    $s.runtime=$runtime
    $s.volts=Number (Find-Value $names 'Output voltage') '([0-9]+(?:[.,][0-9]+)?)\s*volt'
    $s.loadPercent=Number $load '([0-9]+(?:[.,][0-9]+)?)\s*%'
    $s.watts=Number $load '([0-9]+(?:[.,][0-9]+)?)\s*watt'
    $s.batteryStatus=Find-Value $names 'Battery status'
    $s.inputCondition=Find-Value $names 'Input power condition'
    $s.outputCondition=Find-Value $names 'Output power condition'
    $s.hardwareStatus=Find-Value $names 'Hardware status'
    $s.batteryHealth=Find-Value $names 'Battery Health'
    return $s
}
function Read-Ups {
    try{
        $p=Get-Process -Name 'PowerPanel Personal' -ErrorAction Stop | Where-Object {$_.SessionId -eq (Get-Process -Id $PID).SessionId} | Select-Object -First 1
        if(!$p -or $p.MainWindowHandle -eq 0){throw 'Open PowerPanel Personal Current Status in the logged-in session.'}
        $root=[System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
        $names=@($root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object {$_.Current.Name} | Where-Object {$_})
        return Parse-Ups $names
    }catch{
        return @{schema='homelabcommunity-ups-v1';available=$false;status='Open PowerPanel Current Status; its window is unavailable';readAt=(Get-Date -Format 'o')}
    }
}
$listener=[Net.HttpListener]::new()
$listener.Prefixes.Add("https://$($cfg.server):8448/")
$listener.Start()
try{
    while($listener.IsListening){
        $ctx=$listener.GetContext()
        try {
            $req=$ctx.Request
            if($req.RemoteEndPoint.Address.ToString() -ne $cfg.monitor -or -not [string]::Equals($req.Headers['X-Api-Key'],$cfg.key,[StringComparison]::Ordinal)){
                $ctx.Response.StatusCode=403;continue
            }
            if($req.HttpMethod -ne 'GET' -or $req.Url.AbsolutePath -ne '/metrics' -or $req.Url.Query -ne ''){
                $ctx.Response.StatusCode=404;continue
            }
            $bytes=[Text.Encoding]::UTF8.GetBytes(((Read-Ups) | ConvertTo-Json -Compress))
            $ctx.Response.ContentType='application/json; charset=utf-8'
            $ctx.Response.Headers['Cache-Control']='no-store'
            $ctx.Response.ContentLength64=$bytes.Length
            $ctx.Response.OutputStream.Write($bytes,0,$bytes.Length)
        }catch{try{$ctx.Response.StatusCode=503}catch{}}
        finally{try{$ctx.Response.Close()}catch{}}
    }
}finally{$listener.Close()}
'@
    $agentPath=Join-Path $dir 'Collector.ps1'
    [IO.File]::WriteAllText($agentPath,$agent)
    @{server=$server;monitor=$monitor;key=$key;pin=$pin} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'config.json') -Encoding UTF8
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
    for($i=0;$i -lt 15;$i++){if(Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue){break};Start-Sleep -Seconds 1}
    if(-not (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)){throw 'UPS collector did not begin listening.'}
    Write-Host "URL: https://${server}:8448" -ForegroundColor Green
    Write-Host "API KEY (keep private): $key" -ForegroundColor Yellow
    Write-Host "CERTIFICATE SHA256: $pin" -ForegroundColor Cyan
    Write-Host 'Keep PowerPanel Personal open on Current Status for complete data. Minimized access depends on PowerPanel.'
}catch{
    if($registered){Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue;Unregister-ScheduledTask -TaskName $task -Confirm:$false -ErrorAction SilentlyContinue}
    if($firewall){Remove-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue}
    if($url){& netsh.exe http delete urlacl "url=$prefix" | Out-Null}
    if($ssl){& netsh.exe http delete sslcert "ipport=$ipport" | Out-Null}
    if($cert){Remove-Item -LiteralPath ("Cert:\LocalMachine\My\"+$cert.Thumbprint) -ErrorAction SilentlyContinue}
    Write-Warning "Setup failed. Rename partial folder $dir before retrying. PowerPanel settings were untouched."
    throw
}
