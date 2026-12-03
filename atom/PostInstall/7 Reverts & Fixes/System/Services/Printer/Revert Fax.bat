@echo off
title Revert Fax
echo Reverting Fax...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config Fax start= manual >nul
sc start Fax >nul 2>&1
echo Fax reverted.
pause