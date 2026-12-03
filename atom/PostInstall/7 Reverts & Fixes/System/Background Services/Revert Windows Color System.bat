@echo off
title Revert Windows Color System
echo Reverting Windows Color System...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WcsPlugInService start= demand >nul
sc start WcsPlugInService >nul 2>&1
echo Windows Color System reverted.
pause
