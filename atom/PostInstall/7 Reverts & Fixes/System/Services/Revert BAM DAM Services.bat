@echo off
title Revert BAM DAM Services
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting BAM DAM Services...
reg add "HKLM\SYSTEM\CurrentControlSet\Services\bam" /v "Start" /t REG_DWORD /d "3" /f >nul 2>&1
reg add "HKLM\SYSTEM\CurrentControlSet\Services\dam" /v "Start" /t REG_DWORD /d "3" /f >nul 2>&1
for %%s in (bam dam) do ( sc config %%s start= demand >nul 2>&1 )
echo Done.
pause
