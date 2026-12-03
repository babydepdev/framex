@echo off
title Revert Application Experience
echo Reverting Application Experience...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config AeLookupSvc start= demand >nul 2>&1
sc start AeLookupSvc >nul 2>&1
sc config pimindexmaintenancesvc start= demand >nul 2>&1
sc start pimindexmaintenancesvc >nul 2>&1
echo Application Experience reverted.
pause
