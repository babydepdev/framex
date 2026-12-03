@echo off
title Revert Windows Update
echo Reverting Windows Update...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config wuauserv start= auto >nul
sc start wuauserv >nul 2>&1
sc config bits start= delayed-auto >nul
sc start bits >nul 2>&1
sc config dosvc start= delayed-auto >nul
sc start dosvc >nul 2>&1
sc config cryptsvc start= auto >nul
sc start cryptsvc >nul 2>&1
sc config trustedinstaller start= demand >nul
sc start trustedinstaller >nul 2>&1
sc config wsservice start= demand >nul
sc start wsservice >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "NoAutoUpdate" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "AUOptions" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "ScheduledInstallDay" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v "ScheduledInstallTime" /f >nul 2>&1
echo Windows Update reverted.
pause