@echo off
echo Disabling Windows Connection Manager (this breaks WiFi & Uplay)

sc config Wcmsvc start= disabled >NUL 2>&1
sc stop Wcmsvc >NUL 2>&1