@echo off
title Revert NetBIOS
echo Reverting NetBIOS...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
wmic nicconfig where (IPEnabled=TRUE) call SetTcpipNetbios 0 >nul 2>&1
sc config NetBT start= system >nul
echo NetBIOS reverted.
pause