$ErrorActionPreference='Stop'
$task='Home Lab Community PowerPanel Auto Minimize'
$dir=Join-Path $env:ProgramData 'HomeLabCommunityUPS'
$scriptPath=Join-Path $dir 'MinimizePowerPanel.ps1'
$launcher=Join-Path $dir 'MinimizePowerPanel.vbs'
$account=(Get-ScheduledTask -TaskName 'Home Lab Community UPS Monitor').Principal.UserId
if(!$account -or !(Test-Path -LiteralPath $dir)){throw 'Install the UPS collector first.'}
if(Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue){throw 'Auto-minimize task already installed. Existing setup unchanged.'}
if(!(Test-Path -LiteralPath 'C:\Program Files (x86)\CyberPower PowerPanel Personal\PowerPanel Personal.exe')){throw 'PowerPanel Personal is not installed at its expected path.'}
$code=@'
$ErrorActionPreference='Stop'
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class PowerPanelWindow {
 [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
}
"@
$exe='C:\Program Files (x86)\CyberPower PowerPanel Personal\PowerPanel Personal.exe'
$session=(Get-Process -Id $PID).SessionId
function Get-PowerPanelWindow {
 Get-Process -Name 'PowerPanel Personal' -ErrorAction SilentlyContinue | Where-Object {$_.SessionId -eq $session -and $_.MainWindowHandle -ne 0} | Select-Object -First 1
}
Start-Sleep -Seconds 10
if(-not (Get-PowerPanelWindow)){Start-Process -FilePath $exe -WindowStyle Minimized}
for($i=0;$i -lt 45;$i++){
 $process=Get-PowerPanelWindow
 if($process){
  [PowerPanelWindow]::ShowWindowAsync($process.MainWindowHandle,6)|Out-Null
  Start-Sleep -Milliseconds 500
  if([PowerPanelWindow]::IsIconic($process.MainWindowHandle)){exit 0}
 }
 Start-Sleep -Seconds 1
}
exit 1
'@
Set-Content -LiteralPath $scriptPath -Value $code -Encoding UTF8
$psExe="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
$vbs='Set shell = CreateObject("WScript.Shell")'+[Environment]::NewLine+
 'result = shell.Run(Chr(34) & "'+$psExe+'" & Chr(34) & " -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File " & Chr(34) & "'+$scriptPath+'" & Chr(34), 0, True)'+[Environment]::NewLine+'WScript.Quit result'
[IO.File]::WriteAllText($launcher,$vbs,[Text.Encoding]::ASCII)
$action=New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\wscript.exe" -Argument ('//B //Nologo "'+$launcher+'"')
$trigger=New-ScheduledTaskTrigger -AtLogOn -User $account
$principal=New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
$settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 2)
Register-ScheduledTask -TaskName $task -Action $action -Trigger $trigger -Principal $principal -Settings $settings|Out-Null
Start-ScheduledTask -TaskName $task
Write-Host 'PowerPanel auto-minimize task installed. After 60 seconds check that LastTaskResult is 0 and UPS readings remain visible.' -ForegroundColor Green
