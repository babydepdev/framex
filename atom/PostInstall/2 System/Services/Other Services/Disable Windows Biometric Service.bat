@echo off
title Disable Windows Biometric Service
echo Disabling Windows Biometric Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WbioSrvc start= disabled >nul
sc stop WbioSrvc >nul 2>&1
echo Windows Biometric Service disabled.
pause
