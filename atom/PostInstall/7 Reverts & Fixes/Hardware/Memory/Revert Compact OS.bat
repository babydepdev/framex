@echo off
title Revert Compact OS
echo Uncompacting OS files...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
compact.exe /compactos:never >nul
echo OS uncompacted.
pause
