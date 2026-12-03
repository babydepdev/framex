@echo off
title Re-enable Windows Insider
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\PreviewBuild" /f >nul 2>&1
echo Done.
pause
