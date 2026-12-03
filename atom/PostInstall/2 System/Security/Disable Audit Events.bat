@echo off
title Disable Audit Events

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Audit Events...
auditpol /set /subcategory:"Process Termination" /success:disable /failure:enable
auditpol /set /subcategory:"RPC Events" /success:disable /failure:enable
auditpol /set /subcategory:"Filtering Platform Connection" /success:disable /failure:enable
auditpol /set /subcategory:"DPAPI Activity" /success:disable /failure:disable
auditpol /set /subcategory:"IPsec Driver" /success:disable /failure:enable
auditpol /set /subcategory:"Other System Events" /success:disable /failure:enable
auditpol /set /subcategory:"Security State Change" /success:disable /failure:enable
auditpol /set /subcategory:"Security System Extension" /success:disable /failure:enable
auditpol /set /subcategory:"System Integrity" /success:disable /failure:enable
echo Done.
pause
