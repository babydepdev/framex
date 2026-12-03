@echo off
title Revert WPDBusEnum
echo Reverting WPDBusEnum...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WPDBusEnum start= manual >nul
sc start WPDBusEnum >nul 2>&1
echo WPDBusEnum reverted.
pause