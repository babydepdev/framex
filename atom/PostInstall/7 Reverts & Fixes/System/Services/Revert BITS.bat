@echo off
title Revert BITS
echo Reverting Background Intelligent Transfer Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config BITS start= delayed-auto >nul
sc start BITS >nul 2>&1
echo BITS reverted.
pause
