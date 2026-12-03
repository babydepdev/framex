@echo off
title Revert TRIM
echo Disabling TRIM...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
fsutil behavior set DisableDeleteNotify 1 >nul
echo TRIM disabled.
pause
