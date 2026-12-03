@echo off
title Revert HPET
echo Reverting High Precision Event Timer...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set disabledynamictick no >nul
bcdedit /set useplatformtick yes >nul
bcdedit /set tscsyncpolicy default >nul 2>&1
echo HPET reverted. Restart required.
pause