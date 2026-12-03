@echo off
title Revert Disable SQM CEIP
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Re-enabling SQM CEIP...
reg delete "HKLM\SOFTWARE\Microsoft\SQMClient\IE" /v "CEIPEnable" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\SQMClient\IE" /v "SqmLoggerRunning" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\SQMClient\Reliability" /v "CEIPEnable" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\SQMClient\Reliability" /v "SqmLoggerRunning" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\SQMClient\Windows" /v "CEIPEnable" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\SQMClient\Windows" /v "DisableOptinExperience" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\SQMClient\Windows" /v "SqmLoggerRunning" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\AppV\CEIP" /v "CEIPEnable" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Messenger\Client" /v "CEIP" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\SQMClient\Windows" /v "CEIPEnable" /f >nul 2>&1
reg delete "HKLM\Software\Policies\Microsoft\Internet Explorer\SQM" /v "DisableCustomerImprovementProgram" /f >nul 2>&1
echo Done.
pause
