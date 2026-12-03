@echo off
title Revert Print Spooler
echo Reverting Print Spooler...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config Spooler start= auto >nul
sc start Spooler >nul 2>&1
echo Print Spooler reverted.
pause