@echo off
echo Enabling WMI

sc config Winmgmt start= demand >NUL 2>&1
sc start Winmgmt >NUL 2>&1