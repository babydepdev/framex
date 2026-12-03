@echo off
title Revert Unnecessary Services
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Unnecessary Services...
for %%s in (
    AeLookupSvc ALG AppIDSvc AppMgmt AppReadiness FontCache hidserv ICSSvc IpxlatCfgSvc
    Kdc KtmRm LicenseManager MSDTC NcaSvc NetSetupSvc NetTcpPortSharing PerfHost pla
    RemoteRegistry SCardSvr SmsRouter SNMPTRAP Spectrum SysMain TabletInputService TapiSrv
    TermService UmRdpService WalletService WarpJITSvc wbengine WbioSrvc WcnSvc Wecsvc
    WEPHostSvc WFDSConMgrSvc WiaRpc wisvc WManSvc WpcMonSvc wscsvc fhsvc CDPSvc CDPUserSvc
    DmEnrollmentSvc EFS Fax GraphicsPerfSvc AutoTimeUpdater
) do ( sc config %%s start= demand >nul 2>&1 )
echo Done.
pause
