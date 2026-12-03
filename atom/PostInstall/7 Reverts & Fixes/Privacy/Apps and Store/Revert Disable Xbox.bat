@echo off
title Re-enable Xbox
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
reg delete "HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR" /f >nul 2>&1
echo Done.
pause
