@echo off
title Disable Print Spooler
echo Disabling Print Spooler...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config Spooler start= disabled >nul
sc stop Spooler >nul 2>&1
echo Print Spooler disabled.
pause
