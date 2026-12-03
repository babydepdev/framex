@echo off
title Disable VBS
echo Disabling Virtualization-Based Security...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard" /v "EnableVirtualizationBasedSecurity" /t REG_DWORD /d 0 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard" /v "RequireMicrosoftSignedBootChain" /t REG_DWORD /d 0 /f >nul
bcdedit /set {current} vsmlaunchtype Off >nul
bcdedit /set hypervisorlaunchtype off >nul
echo VBS disabled. Restart required.
pause
