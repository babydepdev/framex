@echo off
title Revert Core Parking
echo Re-enabling Core Parking...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powercfg -setacvalueindex scheme_current sub_processor CPMINCORES 0
powercfg -setdcvalueindex scheme_current sub_processor CPMINCORES 0
powercfg -setacvalueindex scheme_current sub_processor CPMAXCORES 0
powercfg -setdcvalueindex scheme_current sub_processor CPMAXCORES 0
powercfg /setactive scheme_current
echo Core Parking re-enabled.
pause
