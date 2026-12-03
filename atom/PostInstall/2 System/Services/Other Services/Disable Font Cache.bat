@echo off
title Disable Font Cache

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Font Cache...
sc stop FontCache >nul 2>&1 & sc config FontCache start= disabled >nul 2>&1
echo Done.
pause
