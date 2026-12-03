@echo off
title Revert Program Compatibility Assistant
echo Reverting Program Compatibility Assistant...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat" /v "DisablePCA" /f >nul 2>&1
sc config PcaSvc start= demand >nul
sc start PcaSvc >nul 2>&1
echo Program Compatibility Assistant reverted.
pause
