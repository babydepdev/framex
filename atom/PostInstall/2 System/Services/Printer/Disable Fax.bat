@echo off
title Disable Fax
echo Disabling Fax service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config Fax start= disabled >nul
sc stop Fax >nul 2>&1
echo Fax service disabled.
pause
