@echo off
title Revert Clear Temp Folders
echo Temp folders cleared - nothing to restore.
echo This reverts the clearing action by ensuring folders exist.
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
md %temp% >nul 2>&1
md C:\Windows\Temp >nul 2>&1
md C:\Windows\Prefetch >nul 2>&1
echo Temp folders verified.
pause
