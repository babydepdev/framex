@echo off
title Disable Secondary Logon
echo Disabling Secondary Logon...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config seclogon start= disabled >nul
sc stop seclogon >nul 2>&1
echo Secondary Logon disabled.
pause
