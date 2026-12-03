@echo off
title Revert Start Menu Position
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Start Menu Position...
REG ADD "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v TaskbarAl /t REG_DWORD /d 1 /f >nul 2>&1
echo Done.
pause
