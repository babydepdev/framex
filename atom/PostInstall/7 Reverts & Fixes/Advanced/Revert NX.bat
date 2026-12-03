@echo off
title Revert NX
echo Reverting NX...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} nx OptIn >nul
echo NX reverted. Restart required.
pause