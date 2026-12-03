@echo off
title Revert Game Mode Fullscreen
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Game Mode Fullscreen...
reg delete "HKEY_CURRENT_USER\SYSTEM\GameConfigStore\Children\fefe78e0-cf54-411d-9154-04b8f488bea2" /v "Flags" /f >nul 2>&1
echo Done.
pause
