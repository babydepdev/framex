@echo off
title Unblock Microsoft Account
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System" /v NoConnectedUser /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\MicrosoftAccount" /f >nul 2>&1
sc config wlidsvc start= demand >nul 2>&1
echo Done.
pause
