@echo off
title Revert Pagefile
echo Re-enabling Pagefile...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
wmic computersystem where name="%computername%" set AutomaticManagedPagefile=True >nul
echo Pagefile re-enabled. Restart required.
pause
