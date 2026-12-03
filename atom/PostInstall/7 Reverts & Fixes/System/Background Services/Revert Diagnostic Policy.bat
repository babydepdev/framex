@echo off
title Revert Diagnostic Policy
echo Reverting Diagnostic Policy...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config DPS start= auto >nul
sc start DPS >nul 2>&1
sc config WdiServiceHost start= demand >nul 2>&1
sc start WdiServiceHost >nul 2>&1
sc config WdiSystemHost start= demand >nul 2>&1
sc start WdiSystemHost >nul 2>&1
echo Diagnostic Policy reverted.
pause
