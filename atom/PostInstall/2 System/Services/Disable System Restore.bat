@echo off
title Disable System Restore
echo Disabling System Restore...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
vssadmin delete shadows /all /quiet >nul 2>&1
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore" /v "DisableSR" /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore" /v "DisableSR" /t REG_DWORD /d 1 /f >nul
sc config swprv start= disabled >nul 2>&1
sc config vss start= disabled >nul 2>&1
sc stop swprv >nul 2>&1
sc stop vss >nul 2>&1
echo System Restore disabled.
pause
