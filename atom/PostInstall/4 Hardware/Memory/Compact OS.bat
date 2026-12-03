@echo off
title Compact OS
echo Compacting OS files...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
compact.exe /compactos:always >nul
echo OS compacted.
pause
