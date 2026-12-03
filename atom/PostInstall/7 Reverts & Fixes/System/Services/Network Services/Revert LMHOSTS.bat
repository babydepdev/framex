@echo off
title Revert LMHOSTS
echo Reverting LMHOSTS...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SYSTEM\CurrentControlSet\Services\NetBT\Parameters" /v "EnableLMHosts" /f >nul 2>&1
echo LMHOSTS reverted.
pause