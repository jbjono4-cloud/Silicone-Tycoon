# Silicone Tycoon overnight run.
#
# Pulls the latest code, builds, runs the unit tests, then works through a list of headless games
# (whole campaigns, later starts, each company type, difficulties, calm and turbulent worlds, every
# scenario) until the list is done or the time budget runs out. Keeps the PC awake while it runs.
#
# Results: runs\overnight\<date-time>\  (overnight.txt is the combined report)
#          runs\overnight\latest.txt     (a copy of the newest report)
#
# Start it with tools\overnight.bat, or:  powershell -ExecutionPolicy Bypass -File tools\overnight.ps1 -Hours 8
param(
    [double]$Hours = 9,          # stop starting new jobs after this long
    [double]$JobHours = 3,       # stop any one job that runs longer than this
    [int]$Parallel = 0,          # games at once inside each job (0: half the cores)
    [switch]$NoPull,             # don't git pull first
    [switch]$Quick               # a short list, for checking the script works
)

$ErrorActionPreference = 'Continue'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $root

# ---- keep the PC awake until this script ends (no admin rights needed; released automatically on exit)
Add-Type -Namespace Win32 -Name Power -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("kernel32.dll")]
public static extern uint SetThreadExecutionState(uint flags);
'@
$ES_CONTINUOUS = [uint32]'0x80000000'; $ES_SYSTEM_REQUIRED = [uint32]'0x00000001'
[void][Win32.Power]::SetThreadExecutionState($ES_CONTINUOUS -bor $ES_SYSTEM_REQUIRED)

$stamp = Get-Date -Format 'yyyy-MM-dd_HHmm'
$out = Join-Path $root "runs\overnight\$stamp"
New-Item -ItemType Directory -Force -Path $out | Out-Null
$report = Join-Path $out 'overnight.txt'
$started = Get-Date
$deadline = $started.AddHours($Hours)

function Log([string]$line) {
    $t = Get-Date -Format 'HH:mm'
    Write-Host "[$t] $line"
    Add-Content -Path $report -Value "[$t] $line"
}

Log "Silicone Tycoon overnight run. Budget $Hours h (each job up to $JobHours h). Results in $out"

# ---- update and build
if (-not $NoPull) {
    $pull = (& git pull 2>&1 | Out-String).Trim()
    Log "git pull: $($pull -split "`n" | Select-Object -Last 1)"
}
Log ("Commit: " + (& git log --oneline -1 2>&1 | Out-String).Trim())

& dotnet build tools\SimRunner -c Release -nologo -v quiet *> (Join-Path $out 'build_runner.txt')
if ($LASTEXITCODE -ne 0) {
    Log "BUILD FAILED for the headless runner: see build_runner.txt. Nothing else can run."
    Copy-Item $report (Join-Path $root 'runs\overnight\latest.txt') -Force
    exit 1
}
Log "Runner built."

$testsFile = Join-Path $out 'tests.txt'
& dotnet test tests\SiliconeTycoon.Sim.Tests -nologo *> $testsFile
$testLine = (Select-String -Path $testsFile -Pattern '(Passed!|Failed!|Total tests|error CS)' | Select-Object -Last 3 | ForEach-Object { $_.Line.Trim() }) -join ' | '
if ($LASTEXITCODE -eq 0) { Log "Unit tests passed. $testLine" } else { Log "UNIT TESTS FAILED (headless runs go ahead anyway). $testLine" }

# ---- the jobs, most useful first
$jobs = @(
    @{ Name = 'campaign';         Args = '--start=1970 --end=2026 --seeds=1,2,3,4' },
    @{ Name = 'world_only';       Args = '--start=1970 --end=2026 --seeds=1,2 --idle' },
    @{ Name = 'from_1995';        Args = '--start=1995 --end=2026 --seeds=1,2,3,4' },
    @{ Name = 'from_2010';        Args = '--start=2010 --end=2026 --seeds=1,2,3,4' },
    @{ Name = 'fabless';          Args = '--start=1970 --end=2026 --seeds=5,6 --type=fabless' },
    @{ Name = 'foundry';          Args = '--start=1970 --end=2026 --seeds=7,8 --type=foundry' },
    @{ Name = 'hard';             Args = '--start=1970 --end=2026 --seeds=9,10 --difficulty=hard' },
    @{ Name = 'brutal_1985';      Args = '--start=1985 --end=2026 --seeds=11,12 --difficulty=brutal' },
    @{ Name = 'easy';             Args = '--start=1970 --end=2026 --seeds=13 --difficulty=easy' },
    @{ Name = 'calm_world';       Args = '--start=1970 --end=2026 --seeds=1 --events=0' },
    @{ Name = 'turbulent_world';  Args = '--start=1970 --end=2026 --seeds=2,3 --events=1.5' }
)
# every scenario, to its end year and a little beyond
$scenarios = Get-Content (Join-Path $root 'data\scenarios.json') -Raw | ConvertFrom-Json
foreach ($sc in $scenarios) {
    $end = [Math]::Max([int]$sc.EndYear, [int]$sc.Year + 5) + 1
    $jobs += @{ Name = "scenario_$($sc.Id)"; Args = "--scenario=$($sc.Id) --end=$end --seeds=1,2" }
}
# more seeds of the main campaign if time is left over
$jobs += @{ Name = 'campaign_more'; Args = '--start=1970 --end=2026 --seeds=21,22,23,24' }

if ($Quick) {
    $jobs = @(
        @{ Name = 'quick_1970'; Args = '--start=1970 --end=1975 --seeds=1' },
        @{ Name = 'quick_2015'; Args = '--start=2015 --end=2017 --seeds=1' }
    )
}

$dll = Join-Path $root 'tools\SimRunner\bin\Release\net8.0\SimRunner.dll'
$parallelArg = if ($Parallel -gt 0) { " --parallel=$Parallel" } else { '' }
$results = @()

foreach ($job in $jobs) {
    if ((Get-Date) -gt $deadline) { Log "Time budget used up: skipping $($job.Name) and the rest."; break }
    $jobOut = Join-Path $out $job.Name
    New-Item -ItemType Directory -Force -Path $jobOut | Out-Null
    $argLine = "`"$dll`" $($job.Args) --out=`"$jobOut`"$parallelArg"
    Log "Starting $($job.Name): $($job.Args)"
    $t0 = Get-Date
    $p = Start-Process -FilePath 'dotnet' -ArgumentList $argLine -NoNewWindow -PassThru `
         -RedirectStandardOutput (Join-Path $jobOut 'console.txt') -RedirectStandardError (Join-Path $jobOut 'errors.txt')
    try { $p.PriorityClass = 'BelowNormal' } catch { }
    $limitMs = [int][Math]::Min([double][int]::MaxValue, $JobHours * 3600 * 1000)
    $finished = $p.WaitForExit($limitMs)
    if (-not $finished) {
        try { $p.Kill() } catch { }
        $code = 'TIMEOUT'
    } else {
        $p.WaitForExit()
        $code = $p.ExitCode
    }
    $mins = [Math]::Round(((Get-Date) - $t0).TotalMinutes, 1)
    $status = switch ("$code") { '0' { 'clean' } '1' { 'BROKEN findings' } '2' { 'EXCEPTION' } 'TIMEOUT' { "TIMED OUT after $JobHours h" } default { "exit $code" } }
    Log "Finished $($job.Name) in $mins min: $status"
    $results += [pscustomobject]@{ Job = $job.Name; Args = $job.Args; Status = $status; Minutes = $mins; Folder = $jobOut }
}

# ---- the combined report
Add-Content $report ''
Add-Content $report '==================== Summary ===================='
foreach ($r in $results) { Add-Content $report ("{0,-28} {1,-22} {2,7} min   {3}" -f $r.Job, $r.Status, $r.Minutes, $r.Args) }
Add-Content $report ''
Add-Content $report 'Findings that came up in more than one job:'
$all = @()
foreach ($r in $results) {
    $sum = Join-Path $r.Folder 'summary.txt'
    if (Test-Path $sum) {
        Select-String -Path $sum -Pattern '^\s+\[(BROKEN|CHECK)\] (.+?):\s+(.+?)\s+\(seeds' | ForEach-Object {
            $all += [pscustomobject]@{ Job = $r.Job; Sev = $_.Matches[0].Groups[1].Value; Where = $_.Matches[0].Groups[2].Value; What = $_.Matches[0].Groups[3].Value }
        }
    }
}
$grouped = $all | Group-Object { "$($_.Sev)|$($_.Where)|$($_.What)" } | Sort-Object @{ Expression = { if ($_.Group[0].Sev -eq 'BROKEN') { 0 } else { 1 } } }, @{ Expression = 'Count'; Descending = $true }
$shown = 0
foreach ($g in $grouped) {
    $first = $g.Group[0]
    Add-Content $report ("  [{0}] {1}: {2}  ({3} jobs: {4})" -f $first.Sev, $first.Where, $first.What, $g.Count, (($g.Group | ForEach-Object { $_.Job } | Select-Object -Unique) -join ', '))
    $shown++
    if ($shown -ge 60) { Add-Content $report '  ...'; break }
}
if ($shown -eq 0) { Add-Content $report '  none' }
Add-Content $report ''
Add-Content $report 'Each job folder has summary.txt (findings and a year-by-year table), console.txt, errors.txt and a folder per seed with monthly CSVs.'
$total = [Math]::Round(((Get-Date) - $started).TotalHours, 1)
Log "All done in $total h."

Copy-Item $report (Join-Path $root 'runs\overnight\latest.txt') -Force
[void][Win32.Power]::SetThreadExecutionState($ES_CONTINUOUS)
