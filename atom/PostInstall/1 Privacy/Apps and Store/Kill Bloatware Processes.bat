@echo off
title Kill Bloatware Processes

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Kill Bloatware Processes...
taskkill /F /IM OneDrive.exe >nul 2>&1
taskkill /F /IM SearchApp.exe >nul 2>&1
taskkill /F /IM YourPhone.exe >nul 2>&1
taskkill /F /IM Widgets.exe >nul 2>&1
taskkill /F /IM GameBar.exe >nul 2>&1
taskkill /F /IM GameBarFTServer.exe >nul 2>&1
echo Done.
pause
