@echo off
title Disable Windows Font Cache
echo Disabling Windows Font Cache...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config FontCache start= disabled >nul
sc stop FontCache >nul 2>&1
echo Windows Font Cache disabled.
pause
