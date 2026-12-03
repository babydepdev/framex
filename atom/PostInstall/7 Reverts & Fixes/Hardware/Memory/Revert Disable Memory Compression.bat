@echo off
title Revert Memory Compression
echo Enabling Memory Compression...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powershell -Command "Enable-MMAgent -MemoryCompression" >nul 2>&1
echo Memory Compression enabled.
pause
