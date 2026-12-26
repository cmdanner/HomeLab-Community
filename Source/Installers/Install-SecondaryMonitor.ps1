# Run on Secondary server in elevated Windows PowerShell.
$ErrorActionPreference = 'Stop'
$server = ''
$monitor = ''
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

$port = 8086
$task = 'Home Lab Community Secondary server Metrics'
$rule = 'Home Lab Community Secondary server Metrics - Monitor Only'
$dir = Join-Path $env:ProgramData 'HomeLabCommunitySecondaryMetrics'
$lhmDir = Join-Path $env:ProgramFiles 'LibreHardwareMonitor'
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not ([Security.Principal.WindowsPrincipal]::new($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run as administrator.' }
$nic = Get-NetIPAddress -AddressFamily IPv4 -IPAddress $server -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $nic) { throw "This is not Secondary server ($server). No changes made." }
if ((Test-Path $dir) -or (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) -or (Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue)) { throw 'Previous collector installation exists. No changes made.' }
if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) { throw "Port $port in use." }
Write-Host "Install LHM and a read-only metrics task, HTTP port $port restricted to $monitor." -ForegroundColor Cyan
if ((Read-Host 'Continue? Type YES') -cne 'YES') { return }
$exe = Get-ChildItem -LiteralPath $lhmDir -Filter LibreHardwareMonitor.exe -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $exe) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $release = Invoke-RestMethod 'https://api.github.com/repos/LibreHardwareMonitor/LibreHardwareMonitor/releases/latest' -Headers @{'User-Agent'='HomeLabCommunity-Secondary'}
    $asset = $release.assets | Where-Object { $_.name -eq 'LibreHardwareMonitor-net472.zip' } | Select-Object -First 1
    if (-not $asset) { $asset = $release.assets | Where-Object { $_.name -eq 'LibreHardwareMonitor.zip' } | Select-Object -First 1 }
    if (-not $asset) { throw 'Official Windows ZIP not found. Install LibreHardwareMonitor manually and rerun.' }
    $zip = Join-Path $env:TEMP ('Secondary-LHM-' + [guid]::NewGuid().ToString('N') + '.zip')
    Invoke-WebRequest -UseBasicParsing -Uri $asset.browser_download_url -OutFile $zip
    if ($asset.digest -notmatch '^sha256:([a-fA-F0-9]{64})$') { throw 'No SHA256 digest supplied. Install manually and rerun.' }
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $Matches[1]) { throw 'SHA256 verification failed.' }
    if (Test-Path $lhmDir) { throw "Existing LHM folder has no executable; resolve before installing." }
    Expand-Archive -LiteralPath $zip -DestinationPath $lhmDir
    $exe = Get-ChildItem -LiteralPath $lhmDir -Filter LibreHardwareMonitor.exe -Recurse -File | Select-Object -First 1
    if (-not $exe) { throw 'LHM executable missing.' }
    Remove-Item -LiteralPath $zip -Force
    Write-Host 'LibreHardwareMonitor installed; SHA256 verified.' -ForegroundColor Green
}
$collector = @'
$ErrorActionPreference = 'Stop'
$key = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'key.txt')).Trim()
$network=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'network.json') -Raw | ConvertFrom-Json
$listener = [Net.HttpListener]::new()
$listener.Prefixes.Add("http://$($network.server):8086/")
$listener.Start()
try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        try {
            $req = $ctx.Request
            if ($req.RemoteEndPoint.Address.ToString() -ne $network.monitor -or -not [string]::Equals($req.Headers['X-Api-Key'], $key, [StringComparison]::Ordinal)) {
                $ctx.Response.StatusCode = 403
                continue
            }
            if ($req.HttpMethod -ne 'GET' -or $req.Url.AbsolutePath -ne '/metrics') {
                $ctx.Response.StatusCode = 404
                continue
            }
            $os = Get-CimInstance Win32_OperatingSystem
            $cpu = (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average
            $volumes = @(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object {
                @{ name = $_.DeviceID; sizeBytes = $_.Size; freeBytes = $_.FreeSpace }
            })
            $hardware = $null
            try { $hardware = Invoke-RestMethod 'http://127.0.0.1:8085/data.json' -TimeoutSec 2 } catch {}
            $stats = @{
                schema = 'homelabcommunity-secondary-v1'
                cpuPercent = $cpu
                ramPercent = [math]::Round(100 * (1 - $os.FreePhysicalMemory / $os.TotalVisibleMemorySize),1)
                uptimeSeconds = [math]::Max(0, ((Get-Date) - $os.LastBootUpTime).TotalSeconds)
                volumes = $volumes
                hardware = $hardware
            }
            $bytes = [Text.Encoding]::UTF8.GetBytes(($stats | ConvertTo-Json -Depth 100 -Compress))
            $ctx.Response.ContentType = 'application/json; charset=utf-8'
            $ctx.Response.Headers['Cache-Control'] = 'no-store'
            $ctx.Response.ContentLength64 = $bytes.Length
            $ctx.Response.OutputStream.Write($bytes,0,$bytes.Length)
        } catch { try { $ctx.Response.StatusCode = 503 } catch {} }
        finally { try { $ctx.Response.Close() } catch {} }
    }
} finally { $listener.Close() }
'@
New-Item -ItemType Directory -Path $dir | Out-Null
& icacls.exe $dir /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Unable to restrict collector folder.' }
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $random = New-Object byte[] 32; $rng.GetBytes($random) } finally { $rng.Dispose() }
$key = [BitConverter]::ToString($random).Replace('-','').ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $dir 'key.txt'), $key)
@{server=$server;monitor=$monitor} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'network.json') -Encoding UTF8
$agent = Join-Path $dir 'Collector.ps1'
[IO.File]::WriteAllText($agent, $collector)
$action = New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument ('-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "' + $agent + '"')
$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
try {
    New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalPort $port -LocalAddress $server -RemoteAddress $monitor -InterfaceAlias $nic.InterfaceAlias -Profile Any | Out-Null
    Register-ScheduledTask -TaskName $task -Action $action -Trigger (New-ScheduledTaskTrigger -AtStartup) -Principal $principal -Settings $settings | Out-Null
    Start-ScheduledTask -TaskName $task
    for ($i=0; $i -lt 15; $i++) {
        if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) { break }
        Start-Sleep -Seconds 1
    }
    if (-not (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)) { throw 'Collector did not start; inspect scheduled task.' }
} catch {
    Disable-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue | Out-Null
    Remove-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue
    throw
}
Write-Host "Collector ready: http://${server}:8086" -ForegroundColor Green
Write-Host "API KEY (keep private): $key" -ForegroundColor Yellow
Write-Host 'Enable LHM remote web server on port 8085 and Run On Windows Startup. Do not open port 8085 in the firewall.'


