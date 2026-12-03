@echo off
echo Disabling Network Services

sc config Netman start= disabled >NUL 2>&1
sc config NetSetupSvc start= disabled >NUL 2>&1
sc config netprofm start= disabled >NUL 2>&1
sc config NlaSvc start= disabled >NUL 2>&1
:: sc config NcbService start= disabled >NUL 2>&1 @REM Used only for store apps
sc stop Netman >NUL 2>&1
sc stop NetSetupSvc >NUL 2>&1
sc stop netprofm >NUL 2>&1
sc stop NlaSvc >NUL 2>&1
:: sc stop NcbService >NUL 2>&1