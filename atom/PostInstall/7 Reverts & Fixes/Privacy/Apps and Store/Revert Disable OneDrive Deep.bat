@echo off
title Re-enable OneDrive
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\OneDrive" /f >nul 2>&1
echo Done. Note: OneDrive can be reinstalled from the Store.
pause
