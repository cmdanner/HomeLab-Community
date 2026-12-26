$ErrorActionPreference='Stop'
$dir=Join-Path $env:ProgramFiles 'LibreHardwareMonitor'
$exe=Get-ChildItem -LiteralPath $dir -Filter LibreHardwareMonitor.exe -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1
if(!$exe){
 if(Test-Path -LiteralPath $dir){throw 'Existing LibreHardwareMonitor directory has no executable; resolve it first.'}
 Write-Host 'Downloads the official Windows ZIP from the LibreHardwareMonitor GitHub releases. Requires internet access.'
 if((Read-Host 'Continue? Type YES') -cne 'YES'){return}
 [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
 $release=Invoke-RestMethod -Uri 'https://api.github.com/repos/LibreHardwareMonitor/LibreHardwareMonitor/releases/latest' -Headers @{'User-Agent'='HomeLabCommunityInstaller'}
 $asset=$release.assets|Where-Object {$_.name -eq 'LibreHardwareMonitor-net472.zip'}|Select-Object -First 1
 if(!$asset){$asset=$release.assets|Where-Object {$_.name -eq 'LibreHardwareMonitor.zip'}|Select-Object -First 1}
 if(!$asset -or $asset.digest -notmatch '^sha256:([a-fA-F0-9]{64})$'){throw 'Official asset or SHA256 digest unavailable. Use the official release page and install manually; no unverified download performed.'}
 $hash=$Matches[1]
 $zip=Join-Path $env:TEMP ('HomeLabCommunityLHM-'+[guid]::NewGuid().ToString('N')+'.zip')
 try{
  Invoke-WebRequest -Uri $asset.browser_download_url -UseBasicParsing -OutFile $zip
  if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $hash){throw 'SHA256 mismatch.'}
  Expand-Archive -LiteralPath $zip -DestinationPath $dir
 }finally{if(Test-Path -LiteralPath $zip){Remove-Item -LiteralPath $zip -Force}}
 $exe=Get-ChildItem -LiteralPath $dir -Filter LibreHardwareMonitor.exe -Recurse -File|Select-Object -First 1
 if(!$exe){throw 'Executable not found; inspect the extracted release.'}
}
$shell=New-Object -ComObject WScript.Shell
$link=$shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'LibreHardwareMonitor.lnk'))
$link.TargetPath=$exe.FullName;$link.WorkingDirectory=$exe.DirectoryName;$link.IconLocation="$($exe.FullName),0";$link.Save()
Write-Host "LibreHardwareMonitor location: $($exe.FullName)" -ForegroundColor Green
Write-Host 'Open the shortcut as administrator. Install PawnIO if LibreHardwareMonitor requests it. Use Options: Run on Windows Startup and Start Minimized, if present. Enable Remote Web Server port 8085 as described in the setup guide.'
Write-Host 'No firewall settings changed. On Primary server run the LAN Access installer to allow 8085 from the dashboard only; on Secondary server use local 127.0.0.1:8085 via its metrics collector.'
