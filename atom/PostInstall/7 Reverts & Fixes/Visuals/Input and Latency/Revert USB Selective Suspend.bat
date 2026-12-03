@echo off
title Revert USB Selective Suspend
echo Reverting USB Selective Suspend...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powercfg /setacvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 1
powercfg /setdcvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 1
powercfg /setactive scheme_current
reg add "HKLM\SYSTEM\CurrentControlSet\Services\USB\Parameters" /v "SelectiveSuspendEnabled" /t REG_DWORD /d 1 /f >nul
echo USB Selective Suspend reverted.
pause