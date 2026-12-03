@echo off
title Re-enable Windows Hello and Biometrics
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Biometrics" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\PassportForWork" /v Enabled /f >nul 2>&1
for %%s in (NgcSvc NgcCtnrSvc WbioSrvc) do ( sc config %%s start= demand >nul 2>&1 )
echo Done.
pause
