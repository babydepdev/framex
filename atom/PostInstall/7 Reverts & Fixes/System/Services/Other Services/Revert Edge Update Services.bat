@echo off
title Revert Edge Update Services
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Edge Update Services...
for %%s in (MicrosoftEdgeUpdateService MicrosoftEdgeUpdateServicem edgeupdate edgeupdatem MicrosoftEdgeElevationService) do ( sc config %%s start= demand >nul 2>&1 )
echo Done.
pause
