@echo off
echo Enabling KeyIso

sc config KeyIso start= demand >NUL 2>&1
sc start KeyIso >NUL 2>&1