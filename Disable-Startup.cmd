@echo off
setlocal
set "MENTOR_DIR=%~dp0"
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $n='MentorustWiredLogon-'+$env:USERNAME; $t=Get-ScheduledTask -TaskName $n -ErrorAction SilentlyContinue; if($t){if($t.Actions.Execute -ne (Join-Path $env:MENTOR_DIR 'MentorustSilent.exe')){throw 'Task belongs to another installation'}; Unregister-ScheduledTask -TaskName $n -Confirm:$false}; Write-Host OK"
pause
