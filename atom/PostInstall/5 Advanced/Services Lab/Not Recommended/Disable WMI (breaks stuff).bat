@echo off
echo Disabling WMI (this mainly breaks scripts along with other things)

sc config Winmgmt start= disabled >NUL 2>&1
sc stop Winmgmt >NUL 2>&1