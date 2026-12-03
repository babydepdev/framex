@echo off
title Revert Network Discovery
echo Enabling Network Discovery...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\LanmanWorkstation" /v "EnableInsecureGuestLogons" /f >nul 2>&1
sc config FDResPub start= demand >nul
sc config fdHOST start= demand >nul
sc start FDResPub >nul 2>&1
sc start fdHOST >nul 2>&1
echo Network Discovery enabled.
pause
