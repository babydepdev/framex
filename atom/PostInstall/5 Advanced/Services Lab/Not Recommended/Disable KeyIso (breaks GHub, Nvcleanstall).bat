@echo off
echo Disabling KeyIso (this breaks Logitech GHub and NVCleanstall driver downloader)

sc config KeyIso start= disabled >NUL 2>&1
sc stop KeyIso >NUL 2>&1