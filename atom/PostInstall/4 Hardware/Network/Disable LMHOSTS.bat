@echo off
title Disable LMHOSTS
echo Disabling LMHOSTS lookup...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Services\NetBT\Parameters" /v "EnableLMHosts" /t REG_DWORD /d 0 /f >nul
echo LMHOSTS disabled.
pause
