@echo off
echo Disabling hidserv (this will break keyboard hotkeys for Windows functions)

sc config hidserv start= disabled >NUL 2>&1
sc stop hidserv >NUL 2>&1