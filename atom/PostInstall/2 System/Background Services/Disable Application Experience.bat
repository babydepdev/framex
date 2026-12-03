@echo off
title Disable Application Experience
echo Disabling Application Experience tasks...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config AeLookupSvc start= disabled >nul 2>&1
sc stop AeLookupSvc >nul 2>&1
sc config pimindexmaintenancesvc start= disabled >nul 2>&1
sc stop pimindexmaintenancesvc >nul 2>&1
echo Application Experience disabled.
pause
