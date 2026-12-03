@echo off
title Revert Secondary Logon
echo Reverting Secondary Logon...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config seclogon start= manual >nul
sc start seclogon >nul 2>&1
echo Secondary Logon reverted.
pause