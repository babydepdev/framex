@echo off
title Revert Windows Time Service
echo Reverting Windows Time Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config W32Time start= auto >nul
sc start W32Time >nul 2>&1
echo Windows Time Service reverted.
pause
