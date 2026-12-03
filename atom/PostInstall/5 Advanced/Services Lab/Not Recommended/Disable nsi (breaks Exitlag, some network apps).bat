@echo off
echo Disabling nsi (this breaks Exitlag, network dependant apps, games' voicechat)

sc config nsi start= disabled >NUL 2>&1
sc stop nsi >NUL 2>&1