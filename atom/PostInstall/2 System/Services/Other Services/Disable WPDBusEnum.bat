@echo off
title Disable WPDBusEnum
echo Disabling WPDBusEnum...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WPDBusEnum start= disabled >nul
sc stop WPDBusEnum >nul 2>&1
echo WPDBusEnum disabled.
pause
