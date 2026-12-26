$ErrorActionPreference='Stop'
function PrivateIP([string]$s){
 $ip=$null
 if($s -notmatch '^\d{1,3}(\.\d{1,3}){3}$' -or -not [Net.IPAddress]::TryParse($s,[ref]$ip)){throw 'Invalid IPv4 address.'}
 $b=$ip.GetAddressBytes()
 if($b.Length -ne 4 -or -not ($b[0] -eq 10 -or ($b[0] -eq 172 -and $b[1] -ge 16 -and $b[1] -le 31) -or ($b[0] -eq 192 -and $b[1] -eq 168))){throw 'Private LAN IPv4 only.'}
 return $ip.ToString()
}
$local=PrivateIP (Read-Host 'This server LAN IPv4 (required)')
$remote=PrivateIP (Read-Host 'Dashboard LAN IPv4 (required)')
$nic=Get-NetIPAddress -IPAddress $local -AddressFamily IPv4 -ErrorAction Stop|Select-Object -First 1
Write-Host 'Select only one service at a time:'
Write-Host '1: Sonarr (8989); 2: Radarr (7878); 3: SABnzbd HTTPS (9090); 4: Primary server LibreHardwareMonitor (8085)'
$choice=Read-Host 'Selection'
switch($choice){
 '1' {$name='Sonarr';$port=8989;$pattern='Sonarr'}
 '2' {$name='Radarr';$port=7878;$pattern='Radarr'}
 '3' {$name='SABnzbd HTTPS';$port=9090;$pattern='SABnzbd'}
 '4' {$name='LibreHardwareMonitor';$port=8085;$pattern='LibreHardwareMonitor'}
 default {throw 'No selection made.'}
}
$custom=Read-Host "Actual port [$port]"
if($custom){$port=0;if(-not [int]::TryParse($custom,[ref]$port) -or $port -lt 1 -or $port -gt 65535){throw 'Invalid port.'}}
$listen=Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue
if(!$listen){throw "Nothing listening on TCP $port. Configure the application first."}
Write-Host "Adds a narrow inbound TCP allow for $name on $local port $port from $remote only. Other existing allow or block rules remain unchanged."
$blocks=@(Get-NetFirewallRule -DisplayName "*$pattern*" -ErrorAction SilentlyContinue | Where-Object {$_.Enabled -eq 'True' -and $_.Direction -eq 'Inbound' -and $_.Action -eq 'Block'})
if($blocks.Count){$blocks|Format-Table DisplayName,Profile;throw 'Existing explicit app block rules can override allows. Review them individually; no rules changed.'}
$rule="Home Lab Community LAN - $name - $port - $remote"
if(Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue){throw 'This rule already exists; no change.'}
if((Read-Host 'Type YES to add this rule') -cne 'YES'){return}
New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalAddress $local -LocalPort $port -RemoteAddress $remote -InterfaceAlias $nic.InterfaceAlias -Profile Any|Out-Null
Write-Host 'Scoped allow created. Test connectivity from the dashboard. Review existing broader or overriding rules independently.' -ForegroundColor Green
