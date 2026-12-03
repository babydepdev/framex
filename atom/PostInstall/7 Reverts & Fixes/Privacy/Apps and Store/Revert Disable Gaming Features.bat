@echo off
title Re-enable Gaming Features
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR" /f >nul 2>&1
for %%s in (XblAuthManager XblGameSave XboxNetApiSvc GamingServices) do (
    sc config %%s start= demand >nul 2>&1
)
echo Done.
pause
