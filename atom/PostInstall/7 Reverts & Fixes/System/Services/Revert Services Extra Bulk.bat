@echo off
title Revert Services Extra Bulk
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Extra Bulk Disabled Services...
set services="diagnosticshub.standardcollector.service" "DiagTrack" "dmwappushservice" "lfsvc" "MapsBroker" "NetTcpPortSharing" "RemoteAccess" "RemoteRegistry" "SharedAccess" "TrkWks" "WbioSrvc" "ndu" "WerSvc" "Spooler" "Fax" "fhsvc" "gupdate" "gupdatem" "stisvc" "AJRouter" "MSDTC" "WpcMonSvc" "PhoneSvc" "PcaSvc" "WPDBusEnum" "seclogon" "lmhosts" "wisvc" "FontCache" "RetailDemo" "ALG" "SCardSvr" "SCPolicySvc" "ScDeviceEnum" "MessagingService_34048" "EntAppSvc" "Browser" "BDESVC" "iphlpsvc" "edgeupdate" "MicrosoftEdgeElevationService" "edgeupdatem" "SEMgrSvc" "PerfHost" "BcastDVRUserService_48486de" "WpnService" "DoSvc" "SNMPTrap" "SECOMNService" "autotimesvc" "tzautoupdate" "BcastDVRUserService_34048" "PenService_34048" "tapisrv" "HvHost" "vmickvpexchange" "vmicguestinterface" "vmicshutdown" "vmicheartbeat" "vmicvmsession" "vmicrdv" "vmictimesync"
for %%s in (%services%) do ( sc config "%%s" start= demand >nul 2>&1 )
sc config "DiagTrack" start= demand >nul 2>&1
sc config "SysMain" start= demand >nul 2>&1
sc config "WSearch" start= demand >nul 2>&1
sc config "XboxGipSvc" start= demand >nul 2>&1
sc config "XblAuthManager" start= demand >nul 2>&1
sc config "XblGameSave" start= demand >nul 2>&1
sc config "XboxNetApiSvc" start= demand >nul 2>&1
sc config "RetailDemo" start= demand >nul 2>&1
sc config "dmwappushservice" start= demand >nul 2>&1
sc config "Fax" start= demand >nul 2>&1
sc config "RemoteRegistry" start= demand >nul 2>&1
sc config "MapsBroker" start= demand >nul 2>&1
sc config "lfsvc" start= demand >nul 2>&1
sc config "SharedAccess" start= demand >nul 2>&1
sc config "NetTcpPortSharing" start= demand >nul 2>&1
sc config "PhoneSvc" start= demand >nul 2>&1
sc config "WalletService" start= demand >nul 2>&1
sc config "Spooler" start= demand >nul 2>&1
sc config "TrkWks" start= demand >nul 2>&1
sc config "wuauserv" start= demand >nul 2>&1
sc config "diagnosticshub.standardcollector.service" start= demand >nul 2>&1
echo Done.
pause
