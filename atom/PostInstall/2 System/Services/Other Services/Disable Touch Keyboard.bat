@echo off
title Disable Touch Keyboard
echo Disabling Touch Keyboard...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config TabletInputService start= disabled >nul
sc stop TabletInputService >nul 2>&1
reg add "HKLM\SOFTWARE\Policies\Microsoft\TabletPC" /v "PreventHandwritingDataSharing" /t REG_DWORD /d 1 /f >nul
echo Touch Keyboard disabled.
pause
