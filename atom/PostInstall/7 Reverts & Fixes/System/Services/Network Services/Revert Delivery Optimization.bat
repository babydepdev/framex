@echo off
title Revert Delivery Optimization
echo Reverting Delivery Optimization...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization" /v "DODownloadMode" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config" /v "DODownloadMode" /f >nul 2>&1
sc config DoSvc start= delayed-auto >nul
sc start DoSvc >nul 2>&1
echo Delivery Optimization reverted.
pause