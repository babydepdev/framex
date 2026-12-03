@echo off
title Clear Temp Folders
echo Clearing temp folders...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
rd /s /q %temp% >nul 2>&1
rd /s /q C:\Windows\Temp >nul 2>&1
rd /s /q C:\Windows\Prefetch >nul 2>&1
md %temp% >nul 2>&1
md C:\Windows\Temp >nul 2>&1
md C:\Windows\Prefetch >nul 2>&1
echo Temp folders cleared.
pause
