@echo off
title Disable Diagnostic Policy
echo Disabling Diagnostic Policy...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config DPS start= disabled >nul
sc stop DPS >nul 2>&1
sc config WdiServiceHost start= disabled >nul 2>&1
sc stop WdiServiceHost >nul 2>&1
sc config WdiSystemHost start= disabled >nul 2>&1
sc stop WdiSystemHost >nul 2>&1
echo Diagnostic Policy disabled.
pause
