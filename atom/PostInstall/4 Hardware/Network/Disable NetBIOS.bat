@echo off
title Disable NetBIOS
echo Disabling NetBIOS...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
wmic nicconfig where (IPEnabled=TRUE) call SetTcpipNetbios 2 >nul 2>&1
sc config NetBT start= disabled >nul
sc stop NetBT >nul 2>&1
echo NetBIOS disabled.
pause
