@echo off
title Disable Network Discovery
echo Disabling Network Discovery...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\LanmanWorkstation" /v "EnableInsecureGuestLogons" /t REG_DWORD /d 0 /f >nul
sc config FDResPub start= disabled >nul 2>&1
sc config fdHOST start= disabled >nul 2>&1
sc stop FDResPub >nul 2>&1
sc stop fdHOST >nul 2>&1
echo Network Discovery disabled.
pause
