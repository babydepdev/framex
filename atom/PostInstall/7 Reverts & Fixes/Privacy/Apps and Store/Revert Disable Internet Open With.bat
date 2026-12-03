@echo off
title Revert Disable Internet Open With
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Re-enabling Internet Open With...
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer" /v "NoInternetOpenWith" /f >nul 2>&1
echo Done.
pause
