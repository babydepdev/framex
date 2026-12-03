@echo off
title Disable BAM DAM Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable BAM DAM Services...
reg add "HKLM\SYSTEM\CurrentControlSet\Services\bam" /v "Start" /t REG_DWORD /d "4" /f
reg add "HKLM\SYSTEM\CurrentControlSet\Services\dam" /v "Start" /t REG_DWORD /d "4" /f
for %%s in (bam dam) do ( sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1 )
echo Done.
pause
