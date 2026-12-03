@echo off
title Revert Delivery Optimization
echo Enabling Delivery Optimization...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization" /v "DODownloadMode" /f >nul 2>&1
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config" /v "DODownloadMode" /t REG_DWORD /d 1 /f >nul
sc config DoSvc start= demand >nul
sc start DoSvc >nul 2>&1
echo Delivery Optimization enabled.
pause
