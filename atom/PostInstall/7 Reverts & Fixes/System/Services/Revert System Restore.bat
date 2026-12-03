@echo off
title Revert System Restore
echo Reverting System Restore...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore" /v "DisableSR" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore" /v "DisableSR" /f >nul 2>&1
sc config swprv start= demand >nul 2>&1
sc config vss start= demand >nul 2>&1
sc start swprv >nul 2>&1
sc start vss >nul 2>&1
echo System Restore reverted.
pause
