@echo off
echo Enabling Network Services

sc config NetSetupSvc start= demand >NUL 2>&1
sc config Netman start= demand >NUL 2>&1
sc config netprofm start= demand >NUL 2>&1
sc config NlaSvc start= auto >NUL 2>&1
:: sc config NcbService start= demand >NUL 2>&1 @REM Used only for store apps
sc start Netman >NUL 2>&1
sc start netprofm >NUL 2>&1
sc start NlaSvc >NUL 2>&1
sc start NetSetupSvc >NUL 2>&1
:: sc start NcbService >NUL 2>&1