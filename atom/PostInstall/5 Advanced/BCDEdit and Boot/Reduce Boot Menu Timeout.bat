@echo off
title Reduce Boot Menu Timeout
echo Reducing Boot Menu Timeout...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /timeout 3 >nul
echo Boot Menu Timeout reduced to 3 seconds.
pause
