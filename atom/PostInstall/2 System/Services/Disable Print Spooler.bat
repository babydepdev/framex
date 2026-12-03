@echo off
title Disable Print Spooler

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Print Spooler...
reg add "HKLM\SYSTEM\CurrentControlSet\Services\Spooler" /v "Start" /t REG_DWORD /d "4" /f
reg add "HKLM\SYSTEM\CurrentControlSet\Services\PrintNotify" /v "Start" /t REG_DWORD /d "4" /f
sc stop Spooler >nul 2>&1 & sc config Spooler start= disabled >nul 2>&1
sc stop PrintNotify >nul 2>&1 & sc config PrintNotify start= disabled >nul 2>&1
echo Done.
pause
