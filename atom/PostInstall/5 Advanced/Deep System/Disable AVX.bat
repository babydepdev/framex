@echo off
title Disable AVX
echo WARNING: Disabling AVX may cause compatibility issues!
echo Disabling AVX...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel" /v "DisableAvx" /t REG_DWORD /d 1 /f >nul 2>&1
echo AVX disabled. Restart required.
pause
