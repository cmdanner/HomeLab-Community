# Run on each Windows server after enabling local HDSentinel XML export.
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

$port=8449
$task='Home Lab Community Storage Health'
$rule='Home Lab Community Storage Health - Read Only'
$dir=Join-Path $env:ProgramData 'HomeLabCommunityStorage'
$id=[Security.Principal.WindowsIdentity]::GetCurrent()
$account=$id.Name
if(-not ([Security.Principal.WindowsPrincipal]::new($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Run as Administrator.'}
$nic=Get-NetIPAddress -AddressFamily IPv4 -IPAddress $server -ErrorAction SilentlyContinue | Select-Object -First 1
if(!$nic){throw 'Server address not found; no changes made.'}
if((Test-Path -LiteralPath $dir) -or (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) -or (Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue)){throw 'A storage collector installation already exists.'}
if(Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue){throw "Port $port already in use."}
$path=Read-Host 'Full local HDSentinel XML report path (no quotes)'
if($path -notmatch '^[A-Za-z]:\\' -or !(Test-Path -LiteralPath $path -PathType Leaf)){throw 'Enable the HDSentinel XML export and wait for the report first.'}
$path=(Get-Item -LiteralPath $path).FullName
$checkSettings=[Xml.XmlReaderSettings]::new();$checkSettings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$checkSettings.XmlResolver=$null;$checkSettings.MaxCharactersInDocument=16777216
$f=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
try{$reader=[Xml.XmlReader]::Create($f,$checkSettings);try{$doc=[Xml.XmlDocument]::new();$doc.XmlResolver=$null;$doc.Load($reader)}finally{$reader.Dispose()}}finally{$f.Dispose()}
$count=$doc.SelectNodes('/Hard_Disk_Sentinel/*[starts-with(local-name(),"Physical_Disk_Information_Disk_")]/Hard_Disk_Summary').Count
if(!$count){throw 'Expected Hard Disk Sentinel physical disk summaries not found. No changes made.'}
Write-Host "Validated XML: $count physical disk summaries."
Write-Host "Read-only HTTPS storage collector on $server port 8449 for $monitor only. No disk or Sentinel settings changed."
if((Read-Host 'Type YES to proceed') -cne 'YES'){return}
$prefix="https://${server}:8449/"
$ipport="${server}:8449"
$cert=$null;$ssl=$false;$url=$false;$firewall=$false;$registered=$false
try{
    New-Item -ItemType Directory -Path $dir | Out-Null
    $sid='*'+$id.User.Value+':(OI)(CI)F'
    & icacls.exe $dir /inheritance:r /grant:r $sid '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
    if($LASTEXITCODE -ne 0){throw 'Cannot secure collector directory.'}
    $rng=[Security.Cryptography.RandomNumberGenerator]::Create()
    try{$random=New-Object byte[] 32;$rng.GetBytes($random)}finally{$rng.Dispose()}
    $key=[BitConverter]::ToString($random).Replace('-','').ToLowerInvariant()
    $cert=New-SelfSignedCertificate -DnsName 'HomeLabCommunityStorage' -CertStoreLocation 'Cert:\LocalMachine\My' -KeyAlgorithm RSA -KeyLength 2048 -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(3)
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$pin=[BitConverter]::ToString($sha.ComputeHash($cert.RawData)).Replace('-','')}finally{$sha.Dispose()}
    & netsh.exe http add sslcert "ipport=$ipport" "certhash=$($cert.Thumbprint)" 'appid={b0c94906-a1bf-49d4-88a5-baf6dd5e4411}' 'certstorename=MY'
    if($LASTEXITCODE -ne 0){throw 'HTTPS certificate binding failed.'};$ssl=$true
    & netsh.exe http add urlacl "url=$prefix" 'sddl=D:(A;;GX;;;SY)'
    if($LASTEXITCODE -ne 0){throw 'HTTPS URL reservation failed.'};$url=$true
    $agent=@'
$ErrorActionPreference='Stop'
$cfg=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'config.json') -Raw | ConvertFrom-Json
function Field($node,[string]$name){
 $x=$node.SelectSingleNode($name);if($null -eq $x){return ''};return $x.InnerText.Trim()
}
function Percent([string]$v){
 if($v -match '^\s*(\d{1,3}(?:[.,]\d+)?)\s*(?:%|$)'){
  $n=[double]::Parse($Matches[1].Replace(',','.'),[Globalization.CultureInfo]::InvariantCulture)
  if($n -ge 0 -and $n -le 100){return $n}
 };return $null
}
function TempF([string]$v){
 if($v -match '^\s*(-?\d+(?:[.,]\d+)?)\s*(?:\xB0\s*)?([CF])\b'){
  $unit=$Matches[2];$n=[double]::Parse($Matches[1].Replace(',','.'),[Globalization.CultureInfo]::InvariantCulture)
  if($unit -ieq 'C'){$n=$n*1.8+32}
  if($n -ge -40 -and $n -le 300){return [math]::Round($n,1)}
 };return $null
}
function Read-Health {
 $report=Get-Item -LiteralPath $cfg.report
 if($report.Length -gt 16777216){throw 'Report too large.'}
 $age=[math]::Max(0,([datetime]::UtcNow-$report.LastWriteTimeUtc).TotalSeconds)
 $settings=[Xml.XmlReaderSettings]::new();$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=16777216
 $fs=[IO.File]::Open($report.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
 try{$reader=[Xml.XmlReader]::Create($fs,$settings);try{$doc=[Xml.XmlDocument]::new();$doc.XmlResolver=$null;$doc.Load($reader)}finally{$reader.Dispose()}}finally{$fs.Dispose()}
 $disks=@(foreach($n in $doc.SelectNodes('/Hard_Disk_Sentinel/*[starts-with(local-name(),"Physical_Disk_Information_Disk_")]')){
  $summary=$n.SelectSingleNode('Hard_Disk_Summary');if(!$summary){continue}
  $id=$n.LocalName.Replace('Physical_Disk_Information_Disk_','');$desc=Field $summary 'Description'
  if(!$desc){$desc=Field $summary 'Status'};if(!$desc){$desc=Field $n 'Description'}
  if($desc.Length -gt 1000){$desc=$desc.Substring(0,1000)}
  @{id=$id;model=(Field $summary 'Hard_Disk_Model_ID');health=(Percent (Field $summary 'Health'));performance=(Percent (Field $summary 'Performance'));temperatureF=(TempF (Field $summary 'Current_Temperature'));description=$desc}
 })
 if(!$disks.Count){throw 'No physical disk summaries found in XML report.'}
 $vols=@(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3'|ForEach-Object{if($_.Size -gt 0 -and $null -ne $_.FreeSpace){@{name=$_.DeviceID;sizeBytes=$_.Size;freeBytes=$_.FreeSpace}}})
 @{schema='homelabcommunity-storage-v1';reportAgeSeconds=$age;reportUtc=$report.LastWriteTimeUtc.ToString('o');disks=$disks;volumes=$vols}
}
$listener=[Net.HttpListener]::new()
$listener.Prefixes.Add("https://$($cfg.server):8449/")
$listener.Start()
try{
 while($listener.IsListening){
  $ctx=$listener.GetContext()
  try{
   $req=$ctx.Request
   if($req.RemoteEndPoint.Address.ToString() -ne $cfg.monitor -or -not [string]::Equals($req.Headers['X-Api-Key'],$cfg.key,[StringComparison]::Ordinal)){$ctx.Response.StatusCode=403;continue}
   if($req.HttpMethod -ne 'GET' -or $req.Url.AbsolutePath -ne '/storage' -or $req.Url.Query -ne ''){$ctx.Response.StatusCode=404;continue}
   $bytes=[Text.Encoding]::UTF8.GetBytes(((Read-Health)|ConvertTo-Json -Depth 6 -Compress))
   $ctx.Response.ContentType='application/json; charset=utf-8';$ctx.Response.Headers['Cache-Control']='no-store';$ctx.Response.ContentLength64=$bytes.Length
   $ctx.Response.OutputStream.Write($bytes,0,$bytes.Length)
  }catch{try{$ctx.Response.StatusCode=503}catch{}}
  finally{try{$ctx.Response.Close()}catch{}}
 }
}finally{$listener.Close()}

'@
    $agentPath=Join-Path $dir 'Collector.ps1'
    [IO.File]::WriteAllText($agentPath,$agent)
    @{server=$server;monitor=$monitor;report=$path;key=$key;pin=$pin} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'config.json') -Encoding UTF8
    New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalAddress $server -LocalPort $port -RemoteAddress $monitor -InterfaceAlias $nic.InterfaceAlias -Profile Any | Out-Null
    $firewall=$true
    $action=New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument ('-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "'+$agentPath+'"')
    $principal=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    $settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $task -Action $action -Trigger (New-ScheduledTaskTrigger -AtStartup) -Principal $principal -Settings $settings | Out-Null
    $registered=$true
    Start-ScheduledTask -TaskName $task
    for($i=0;$i -lt 15;$i++){if(Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue){break};Start-Sleep -Seconds 1}
    if(-not (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)){throw 'Storage collector did not begin listening.'}
    Write-Host "URL: https://${server}:8449" -ForegroundColor Green
    Write-Host "API KEY (keep private): $key" -ForegroundColor Yellow
    Write-Host "CERTIFICATE SHA256: $pin" -ForegroundColor Cyan
    Write-Host 'Storage collector ready. Keep HDSentinel XML export enabled.'
}catch{
    if($registered){Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue;Unregister-ScheduledTask -TaskName $task -Confirm:$false -ErrorAction SilentlyContinue}
    if($firewall){Remove-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue}
    if($url){& netsh.exe http delete urlacl "url=$prefix" | Out-Null}
    if($ssl){& netsh.exe http delete sslcert "ipport=$ipport" | Out-Null}
    if($cert){Remove-Item -LiteralPath ("Cert:\LocalMachine\My\"+$cert.Thumbprint) -ErrorAction SilentlyContinue}
    Write-Warning "Setup failed. Rename partial folder $dir before retrying. Other services and HDSentinel settings were untouched."
    throw
}
