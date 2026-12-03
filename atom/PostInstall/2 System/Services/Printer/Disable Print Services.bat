@echo off
title Disable Print Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Print Services...
for %%s in (Spooler PrintNotify) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
