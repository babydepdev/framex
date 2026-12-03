@echo off
title Disable HomeGroup
echo Disabling HomeGroup...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config HomeGroupListener start= disabled >nul
sc config HomeGroupProvider start= disabled >nul
sc stop HomeGroupListener >nul 2>&1
sc stop HomeGroupProvider >nul 2>&1
echo HomeGroup disabled.
pause
