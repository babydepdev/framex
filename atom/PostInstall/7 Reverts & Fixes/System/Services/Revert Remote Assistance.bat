@echo off
title Revert Remote Assistance
echo Reverting Remote Assistance...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Remote Assistance" /v "fAllowToGetHelp" /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Remote Assistance" /v "fAllowFullControl" /t REG_DWORD /d 1 /f >nul
sc config RemoteRegistry start= demand >nul 2>&1
sc start RemoteRegistry >nul 2>&1
echo Remote Assistance reverted.
pause
