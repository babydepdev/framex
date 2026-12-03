@echo off
title Revert CTFMON
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting CTFMON...
reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run" /v "ctfmon" /f >nul 2>&1
echo Done.
pause
