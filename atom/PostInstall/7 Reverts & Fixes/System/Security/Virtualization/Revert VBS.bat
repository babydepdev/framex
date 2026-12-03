@echo off
title Revert VBS
echo Reverting Virtualization-Based Security...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard" /v "EnableVirtualizationBasedSecurity" /f >nul 2>&1
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard" /v "RequireMicrosoftSignedBootChain" /f >nul 2>&1
bcdedit /set {current} vsmlaunchtype Auto >nul
bcdedit /set hypervisorlaunchtype auto >nul
echo VBS reverted. Restart required.
pause