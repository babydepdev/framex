@echo off
title Revert CPU Core Parking
echo Re-enabling CPU Core Parking...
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
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerSettings\54533251-82be-4824-96c1-47b60b740d00\0cc5b647-c1df-4637-891a-dec35c318583" /v "Value" /f >nul 2>&1
reg delete "HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerSettings\54533251-82be-4824-96c1-47b60b740d00\0cc5b647-c1df-4637-891a-dec35c318583" /v "Attributes" /f >nul 2>&1
echo CPU Core Parking re-enabled.
pause
