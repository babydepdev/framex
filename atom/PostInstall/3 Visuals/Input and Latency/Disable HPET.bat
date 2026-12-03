@echo off
title Disable HPET
echo Disabling High Precision Event Timer...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set disabledynamictick yes >nul
bcdedit /set useplatformtick no >nul
bcdedit /set tscsyncpolicy Enhanced >nul 2>&1
echo HPET disabled. Restart required.
pause
