@echo off
title Disable Certificate Propagation
echo Disabling Certificate Propagation...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config CertPropSvc start= disabled >nul
sc stop CertPropSvc >nul 2>&1
echo Certificate Propagation disabled.
pause
