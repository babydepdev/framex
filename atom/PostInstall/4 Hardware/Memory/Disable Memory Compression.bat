@echo off
title Disable Memory Compression
echo Disabling Memory Compression...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powershell -Command "Disable-MMAgent -MemoryCompression" >nul 2>&1
echo Memory Compression disabled.
pause
