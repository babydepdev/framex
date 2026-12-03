@echo off
title Disable Windows Update
echo WARNING: Disabling Windows Update leaves you vulnerable!
echo Disabling Windows Update...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config wuauserv start= disabled >nul
sc stop wuauserv >nul 2>&1
sc config bits start= disabled >nul
sc stop bits >nul 2>&1
sc config dosvc start= disabled >nul
sc stop dosvc >nul 2>&1
sc config cryptsvc start= disabled >nul
sc stop cryptsvc >nul 2>&1
sc config trustedinstaller start= disabled >nul
sc stop trustedinstaller >nul 2>&1
sc config wsservice start= disabled >nul
sc stop wsservice >nul 2>&1
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "NoAutoUpdate" /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "AUOptions" /t REG_DWORD /d 2 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "ScheduledInstallDay" /t REG_DWORD /d 0 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "ScheduledInstallTime" /t REG_DWORD /d 3 /f >nul
echo Windows Update disabled.
pause
