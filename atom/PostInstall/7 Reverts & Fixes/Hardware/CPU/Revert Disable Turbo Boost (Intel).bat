@echo off
title Revert Intel Turbo Boost
echo Enabling Intel Turbo Boost...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powercfg -setacvalueindex scheme_current sub_processor be337238-0d82-4146-a960-4f3749d470c7 1
powercfg -setdcvalueindex scheme_current sub_processor be337238-0d82-4146-a960-4f3749d470c7 1
powercfg /setactive scheme_current
echo Intel Turbo Boost enabled.
pause
