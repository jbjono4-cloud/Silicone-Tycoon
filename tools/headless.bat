@echo off
setlocal EnableExtensions
title Silicone Tycoon headless run

rem ---------------------------------------------------------------
rem  Plays whole games with no window while you playtest, and writes a
rem  balance report. Runs at low priority so Godot stays smooth.
rem
rem  Double-click: three games, 1970 to 2026, normal world events.
rem  Or pass options, for example:
rem     headless.bat --start=1995 --seeds=1,2,3,4 --events=0
rem     headless.bat --idle                 (the rivals' world with no company)
rem     headless.bat --type=fabless --end=2000
rem     headless.bat --scenario=memory_war
rem
rem  Results: runs\headless\summary.txt (findings and a year-by-year
rem  table), and a folder per seed with monthly CSVs and the news.
rem  Use --out=runs\somewhere to keep an earlier run.
rem ---------------------------------------------------------------
for %%I in ("%~dp0..") do set "ROOT=%%~fI"
cd /d "%ROOT%"

where dotnet >nul 2>&1
if errorlevel 1 (
    echo The .NET SDK was not found. It comes with the Godot .NET setup; install .NET 8 or later from https://dot.net and try again.
    goto :finish
)

echo Building the headless runner...
dotnet build tools\SimRunner -c Release -v quiet -nologo > runs_headless_build.txt 2>&1
if errorlevel 1 (
    type runs_headless_build.txt
    echo.
    echo The build failed. Paste the errors above to Claude.
    goto :finish
)
del runs_headless_build.txt >nul 2>&1

if not exist runs mkdir runs
echo Running. Progress prints once a game year; this takes a while for a full 1970-2026 run.
echo.
dotnet tools\SimRunner\bin\Release\net8.0\SimRunner.dll %*
set "CODE=%ERRORLEVEL%"
echo.
if "%CODE%"=="0" echo Finished: nothing marked BROKEN.
if "%CODE%"=="1" echo Finished: some findings are marked BROKEN. See runs\headless\summary.txt.
if "%CODE%"=="2" echo A game hit an error. See runs\headless\summary.txt and tell Claude "headless done".

:finish
echo.
pause
endlocal
