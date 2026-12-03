@echo off
title Revert Windows Biometric Service
echo Reverting Windows Biometric Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WbioSrvc start= manual >nul
sc start WbioSrvc >nul 2>&1
echo Windows Biometric Service reverted.
pause