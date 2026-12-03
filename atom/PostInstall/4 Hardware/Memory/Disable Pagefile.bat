@echo off
title Disable Pagefile
echo WARNING: Only use if you have 32GB+ RAM
echo Disabling Pagefile...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
wmic computersystem where name="%computername%" set AutomaticManagedPagefile=False >nul
wmic pagefileset where name="C:\\pagefile.sys" set InitialSize=0,MaximumSize=0 >nul 2>&1
echo Pagefile disabled. Restart required.
pause
