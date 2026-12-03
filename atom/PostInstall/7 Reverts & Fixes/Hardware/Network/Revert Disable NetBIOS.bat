@echo off
title Revert NetBIOS
echo Enabling NetBIOS...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
wmic nicconfig where (IPEnabled=TRUE) call SetTcpipNetbios 1 >nul 2>&1
sc config NetBT start= demand >nul
sc start NetBT >nul 2>&1
echo NetBIOS enabled.
pause
