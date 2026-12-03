@echo off
title Revert RUN ME FIRST
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting RUN ME FIRST...
assoc .pow=
reg delete "HKEY_CLASSES_ROOT\PowerPlanFile" /f >nul 2>&1
echo Done.
pause
