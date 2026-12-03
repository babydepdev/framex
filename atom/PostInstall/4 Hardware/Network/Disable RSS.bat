@echo off
title Disable RSS
echo Disabling Receive Side Scaling...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
netsh int tcp set global rss=disabled >nul
echo RSS disabled.
pause
