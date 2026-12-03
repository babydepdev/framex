@echo off
title Revert Windows Error Reporting
echo Reverting Windows Error Reporting...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting" /v "Disabled" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting" /v "Disabled" /f >nul 2>&1
sc config WerSvc start= demand >nul
sc start WerSvc >nul 2>&1
echo Windows Error Reporting reverted.
pause
