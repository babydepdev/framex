@echo off
title Revert AVX
echo Reverting AVX...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel" /v "DisableAvx" /f >nul 2>&1
echo AVX reverted. Restart required.
pause