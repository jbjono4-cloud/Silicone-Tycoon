@echo off
setlocal EnableExtensions EnableDelayedExpansion
title Silicon Tycoon sync

rem ---------------------------------------------------------------
rem  Silicon Tycoon sync: clones the repo the first time, then pulls
rem  the latest changes on every run after that.
rem  Double-click it, or run it from a command prompt.
rem  Run from inside the project's tools folder it syncs that copy;
rem  anywhere else (e.g. the desktop) it uses PROJECT_DIR below.
rem ---------------------------------------------------------------
set "REPO_URL=https://github.com/jbjono4-cloud/Silicone-Tycoon.git"
set "PROJECT_DIR=C:\Users\jbank\Music\Godot_v4.7.2-stable_mono_win64\Silicone-Tycoon"
set "BRANCH=main"
for %%I in ("%~dp0..") do if exist "%%~fI\.git" set "PROJECT_DIR=%%~fI"

where git >nul 2>&1
if errorlevel 1 (
    echo Git was not found. Install Git for Windows from https://git-scm.com and try again.
    goto :finish
)

if not exist "%PROJECT_DIR%\.git" (
    echo First run: cloning into
    echo   %PROJECT_DIR%
    echo.
    git clone -b %BRANCH% "%REPO_URL%" "%PROJECT_DIR%"
    if errorlevel 1 (
        echo.
        echo Clone failed. Check your internet connection and that the folder is empty or does not exist.
        goto :finish
    )
    echo.
    echo Done. Open project.godot in Godot, press Build, then Run.
    goto :finish
)

cd /d "%PROJECT_DIR%"
echo Syncing %PROJECT_DIR%
echo.

rem Godot rewrites these two files when it opens the project (version
rem numbers and settings). Throw those automatic edits away so the pull
rem never conflicts; Godot re-applies them next time it opens.
git checkout -- "project.godot" "SiliconeTycoon.csproj" >nul 2>&1

rem Keep any other local edits safe instead of losing them.
set "STASHED=0"
for /f %%A in ('git status --porcelain --untracked-files=no') do set "STASHED=1"
if "!STASHED!"=="1" (
    echo You have local changes. Saving them in git stash before pulling...
    git stash push -m "sync auto-stash %DATE% %TIME%"
    echo.
)

git fetch origin
if errorlevel 1 (
    echo.
    echo Could not reach GitHub. Check your internet connection.
    goto :restore
)

git pull --ff-only origin %BRANCH%
if errorlevel 1 (
    echo.
    echo The pull could not fast-forward. Your copy has commits that GitHub does not.
    echo Paste the output above to Claude and it will sort it out.
    goto :restore
)

echo.
echo Latest changes:
git log -5 --pretty=format:"  %%h  %%ad  %%s" --date=short
echo.

:restore
if "!STASHED!"=="1" (
    echo.
    echo Putting your local changes back...
    git stash pop
    if errorlevel 1 (
        echo Your changes clash with the update. They are still saved: run "git stash list" to see them.
    )
)

echo.
echo Done. Open or reload the project in Godot and press Build.

:finish
echo.
pause
endlocal
