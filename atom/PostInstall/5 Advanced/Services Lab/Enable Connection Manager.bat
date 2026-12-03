@echo off
echo Enabling Windows Connection Manager

sc config Wcmsvc start= auto >NUL 2>&1
sc start Wcmsvc >NUL 2>&1