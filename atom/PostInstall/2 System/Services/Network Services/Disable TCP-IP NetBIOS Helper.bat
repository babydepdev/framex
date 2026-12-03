@echo off
title Disable TCP/IP NetBIOS Helper
echo Disabling TCP/IP NetBIOS Helper...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config lmhosts start= disabled >nul
sc stop lmhosts >nul 2>&1
echo TCP/IP NetBIOS Helper disabled.
pause
