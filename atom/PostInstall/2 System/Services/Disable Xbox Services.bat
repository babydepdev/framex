@echo off
title Disable Xbox Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Xbox Services...
for %%s in (XboxGipSvc XblAuthManager XblGameSave XboxNetApiSvc GamingServices) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
