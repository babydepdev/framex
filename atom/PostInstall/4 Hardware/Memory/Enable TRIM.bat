@echo off
title Enable TRIM
echo Enabling TRIM...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
fsutil behavior set DisableDeleteNotify 0 >nul
echo TRIM enabled.
pause
