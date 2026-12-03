@echo off
title Enable Ultimate Performance Power Plan
echo Enabling Ultimate Performance Power Plan...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61 >nul 2>&1
powercfg /setactive e9a42b02-d5df-448d-aa00-03f14749eb61 >nul 2>&1
echo Ultimate Performance Power Plan enabled.
pause
