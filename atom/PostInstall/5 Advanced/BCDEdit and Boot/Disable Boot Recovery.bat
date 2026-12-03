@echo off
title Disable Boot Recovery
echo Disabling Boot Recovery...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} recoveryenabled No >nul
bcdedit /set {current} bootstatuspolicy ignoreallfailures >nul
echo Boot Recovery disabled.
pause
