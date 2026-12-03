@echo off
title Disable Wallet Service
echo Disabling Wallet Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WalletService start= disabled >nul
sc stop WalletService >nul 2>&1
echo Wallet Service disabled.
pause
