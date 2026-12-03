@echo off
title Disable Windows Error Reporting
echo Disabling Windows Error Reporting...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting" /v "Disabled" /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting" /v "Disabled" /t REG_DWORD /d 1 /f >nul
sc config WerSvc start= disabled >nul
sc stop WerSvc >nul 2>&1
echo Windows Error Reporting disabled.
pause
