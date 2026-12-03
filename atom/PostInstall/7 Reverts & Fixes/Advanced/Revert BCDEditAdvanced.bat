@echo off
title Revert BCDEdit Advanced
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting BCDEdit Advanced Settings...
bcdedit /set hypervisorlaunchtype auto
powershell -Command "Enable-MMAgent -PageCombining"
bcdedit /set disabledynamictick no
bcdedit /deletevalue useplatformtick
bcdedit /deletevalue tscsyncpolicy
bcdedit /set {current} forcefipscrypto no
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0000" /v EnableUlps /f >nul 2>&1
echo Done.
pause
