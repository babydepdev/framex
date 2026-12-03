@echo off
echo Enabling hidserv

sc config hidserv start= demand >NUL 2>&1
sc start hidserv >NUL 2>&1