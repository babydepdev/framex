@echo off
title Revert Paging File
echo Re-enabling Paging File...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
wmic computersystem where name="%computername%" set AutomaticManagedPagefile=True >nul
echo Paging File re-enabled. Restart required.
pause
