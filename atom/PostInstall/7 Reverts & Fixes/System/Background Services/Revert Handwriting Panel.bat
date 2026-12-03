@echo off
title Revert Handwriting Panel
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Handwriting Panel...
sc config TabletInputService start= demand >nul
echo Done.
pause
