@echo off
title Revert Memory Compression
echo Disabling Memory Compression...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powershell.exe "Disable-MMAgent -MemoryCompression"
echo Memory Compression disabled.
pause
