@echo off
title Disable Edge Update Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Edge Update Services...
for %%s in (MicrosoftEdgeUpdateService MicrosoftEdgeUpdateServicem edgeupdate edgeupdatem MicrosoftEdgeElevationService) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
