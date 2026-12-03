@echo off
title Revert Wallet Service
echo Reverting Wallet Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WalletService start= manual >nul
sc start WalletService >nul 2>&1
echo Wallet Service reverted.
pause