@echo off
title Revert Windows Camera Frame Server
echo Reverting Windows Camera Frame Server...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config FrameServer start= manual >nul
sc start FrameServer >nul 2>&1
echo Windows Camera Frame Server reverted.
pause