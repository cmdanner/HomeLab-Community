$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'HomeLabCommunity.exe'
$expected='0263C16B17FFC4851D401815E984B02CE8BFCB2FD214BAD452EDBC9D29783285'
if((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $expected){throw 'Dashboard payload hash mismatch.'}
$dir=Join-Path $env:ProgramFiles 'Home Lab Community'
$dest=Join-Path $dir 'HomeLabCommunity.exe'
if(Test-Path -LiteralPath $dest){
 if((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -ne $expected){throw 'A different dashboard version is installed. No changes made; back it up or uninstall it yourself first.'}
}else{
 New-Item -ItemType Directory -Path $dir -Force | Out-Null
 Copy-Item -LiteralPath $source -Destination $dest
 if((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -ne $expected){throw 'Installed executable failed hash verification.'}
}
$desktop=[Environment]::GetFolderPath('DesktopDirectory')
$start=[Environment]::GetFolderPath('Programs')
$shell=New-Object -ComObject WScript.Shell
foreach($loc in @($desktop,$start)){
 if(!$loc){continue}
 $shortcut=$shell.CreateShortcut((Join-Path $loc 'Home Lab Community.lnk'))
 $shortcut.TargetPath=$dest
 $shortcut.WorkingDirectory=$dir
 $shortcut.IconLocation="$dest,0"
 $shortcut.Save()
}
Write-Host 'Home Lab Community 1.0 installed; desktop and Start menu shortcuts created.' -ForegroundColor Green
Write-Host 'Start the dashboard normally from your shortcut. Existing per-user settings were not modified.'
