@echo off
title Silicone Tycoon overnight run
rem ---------------------------------------------------------------
rem  Overnight balance run. Double-click before bed.
rem
rem  Pulls the latest code, builds, runs the unit tests, then plays
rem  headless games until the list is done or 9 hours pass, keeping
rem  the PC awake meanwhile (it can sleep again once it finishes).
rem
rem  Options, for example:
rem     overnight.bat -Hours 6          a shorter night
rem     overnight.bat -Quick            a two-minute check that it works
rem     overnight.bat -NoPull           use the code as it is
rem     overnight.bat -Parallel 4       games at once inside each job
rem
rem  In the morning: runs\overnight\latest.txt is the report.
rem  Tell Claude "overnight done" and it can read the results.
rem ---------------------------------------------------------------
cd /d "%~dp0.."
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0overnight.ps1" %*
echo.
echo Report: runs\overnight\latest.txt
pause
