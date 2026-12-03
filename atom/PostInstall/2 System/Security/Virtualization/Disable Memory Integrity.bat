@echo off
title Disable Memory Integrity
echo Disabling Memory Integrity...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity" /v "Enabled" /t REG_DWORD /d 0 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity" /v "ChangedInBoot" /t REG_DWORD /d 1 /f >nul
bcdedit /set {current} vsmlaunchtype Off >nul
echo Memory Integrity disabled. Restart required.
pause
