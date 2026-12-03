@echo off
title Disable TSX
echo Disabling Transactional Synchronization Extensions...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel" /v "DisableTsx" /t REG_DWORD /d 1 /f >nul
echo TSX disabled. Restart required.
pause
