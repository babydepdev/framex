@echo off
title Disable Boot GUI
echo Disabling Boot GUI...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} quietboot yes >nul
bcdedit /set {current} bootux disabled >nul
bcdedit /set {current} bootmenupolicy legacy >nul
echo Boot GUI disabled.
pause
