@echo off
echo Enabling nsi

sc config nsi start= auto >NUL 2>&1
sc start nsi >NUL 2>&1