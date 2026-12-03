@echo off
title Revert Certificate Propagation
echo Reverting Certificate Propagation...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config CertPropSvc start= manual >nul
sc start CertPropSvc >nul 2>&1
echo Certificate Propagation reverted.
pause