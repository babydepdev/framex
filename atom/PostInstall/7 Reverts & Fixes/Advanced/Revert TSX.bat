@echo off
title Revert TSX
echo Reverting Transactional Synchronization Extensions...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel" /v "DisableTsx" /f >nul 2>&1
echo TSX reverted. Restart required.
pause