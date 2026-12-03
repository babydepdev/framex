@echo off
title Revert Windows Font Cache
echo Reverting Windows Font Cache...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config FontCache start= auto >nul
sc start FontCache >nul 2>&1
echo Windows Font Cache reverted.
pause
