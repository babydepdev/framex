@echo off
title Revert Connected User Experiences
echo Reverting Connected User Experiences...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config diagtrack start= auto >nul
sc start diagtrack >nul 2>&1
sc config dmwappushservice start= auto >nul
sc start dmwappushservice >nul 2>&1
echo Connected User Experiences reverted.
pause
