@echo off
title Revert Credential Guard
echo Reverting Credential Guard...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\Lsa" /v "LsaCfgFlags" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceGuard" /v "EnableVirtualizationBasedSecurity" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceGuard" /v "LsaCfgFlags" /f >nul 2>&1
bcdedit /set {current} vsmlaunchtype Auto >nul
bcdedit /set {current} vm Yes >nul
echo Credential Guard reverted. Restart required.
pause