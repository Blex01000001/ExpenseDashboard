# End-to-end check of launcher/ExpenseDashboard.bat on Windows, about one minute.
# Serves fake releases from a local web server; needs python and a package made by package-release.ps1.
# Run with Windows PowerShell 5.1 (what users have): powershell -File scripts/test-launcher.ps1 -Package <dir>
param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$Package = (Resolve-Path $Package).Path
# '#', a space and non-ASCII letters, built from code points so this file can stay ASCII.
$work = Join-Path $env:TEMP ("launcher C# " + [char]0x8A18 + [char]0x5E33 + " " + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$site = Join-Path $work 'site'
$null = New-Item -ItemType Directory -Force -Path "$site\latest\download"

$env:EXPENSE_DASHBOARD_PORT = '5391'
$env:EXPENSE_DASHBOARD_RELEASES = 'http://127.0.0.1:5392'
$env:EXPENSE_DASHBOARD_NO_BROWSER = '1'
$ping = 'http://localhost:5391/ping'
$script:bat = $null
$script:runs = 0

function Assert($Condition, [string]$What) {
    if (-not $Condition) { throw "FAILED: $What" }
    Write-Host "  ok: $What"
}
function Publish-Fake([string]$Version, [string]$Zip) {
    $dir = New-Item -ItemType Directory -Force -Path "$site\download\$Version"
    Copy-Item -LiteralPath $Zip -Destination "$dir\ExpenseDashboard-win-x64.zip"
    $hash = (Get-FileHash -LiteralPath $Zip).Hash
    [IO.File]::WriteAllText("$site\latest\download\release.txt", "$Version $hash`n")
    Copy-Item "$Package\launch.ps1" "$site\latest\download\launch.ps1"
}
function Test-Up {
    try { (Invoke-WebRequest -UseBasicParsing -TimeoutSec 3 $ping).Content -eq 'ExpenseDashboard' } catch { $false }
}
function Start-Bat([string]$Answer = '') {
    $script:runs++
    $in = "$work\in$($script:runs).txt"; [IO.File]::WriteAllText($in, "$Answer`r`n", [Console]::InputEncoding)
    Start-Process cmd.exe -ArgumentList '/c', 'ExpenseDashboard.bat' -WorkingDirectory $work -PassThru -NoNewWindow `
        -RedirectStandardInput $in -RedirectStandardOutput "$work\run$($script:runs).log"
}
function Start-Dashboard([string]$Answer = '') {
    $script:bat = Start-Bat $Answer
    for ($i = 0; $i -lt 180 -and -not (Test-Up); $i++) {
        if ($script:bat.HasExited) { break }
        Start-Sleep -Milliseconds 500
    }
    Assert (Test-Up) 'the dashboard answers'
}
function Stop-Dashboard {
    if ($script:bat -and -not $script:bat.HasExited) { taskkill /T /F /PID $script:bat.Id | Out-Null }
    for ($i = 0; $i -lt 40 -and (Test-Up); $i++) { Start-Sleep -Milliseconds 250 }
}
function Get-Current([string]$Dir) {
    # current.txt is written just after the first successful ping.
    Start-Sleep -Seconds 2
    [IO.File]::ReadAllText("$Dir\current.txt").Trim()
}
function Get-Marker([string]$Db) {
    python -c "import sqlite3,sys; print(sqlite3.connect(sys.argv[1]).execute('select v from marker').fetchone()[0])" $Db
}

Copy-Item "$Package\ExpenseDashboard.bat" $work
$server = Start-Process python -ArgumentList '-m', 'http.server', '5392', '--bind', '127.0.0.1' -WorkingDirectory $site -PassThru -WindowStyle Hidden
try {
    $zip = "$Package\ExpenseDashboard-win-x64.zip"

    Write-Host 'First install with empty data'
    $env:EXPENSE_DASHBOARD_HOME = "$work\first"
    Publish-Fake 'v1.1' $zip
    Start-Dashboard
    Assert ((Get-Current "$work\first") -eq 'v1.1') 'v1.1 is installed'
    foreach ($page in '/', '/import', '/app.css', '/_framework/blazor.web.js') {
        Assert ((Invoke-WebRequest -UseBasicParsing "http://localhost:5391$page").StatusCode -eq 200) "$page loads"
    }
    Write-Host 'Second double-click while running'
    $second = Start-Bat
    Assert ($second.WaitForExit(30000)) 'the second bat exits'
    Assert (Test-Up) 'the first one keeps running'
    Stop-Dashboard
    Assert (-not (Test-Up)) 'closing the window stops the site'

    Write-Host 'First install importing the project folder'
    $project = "$work\C#\ExpenseDashboard"
    $null = New-Item -ItemType Directory -Force -Path "$project\src\ExpenseDashboard.Web\App_Data"
    $old = "$project\src\ExpenseDashboard.Web\App_Data\expenses.db"
    python -c "import sqlite3,sys; s=sqlite3.connect(sys.argv[1]); d=sqlite3.connect(sys.argv[2]); s.backup(d); d.execute('create table marker(v)'); d.execute('insert into marker values(42)'); d.commit(); d.close()" "$work\first\data\expenses.db" $old
    if ($LASTEXITCODE -ne 0) { throw 'Could not prepare the old database.' }
    $oldHash = (Get-FileHash -LiteralPath $old).Hash
    $root = "$work\second"; $env:EXPENSE_DASHBOARD_HOME = $root
    # Relative to the bat: redirected input cannot carry the non-ASCII part of $work.
    Start-Dashboard '"C#\ExpenseDashboard"'
    Assert ((Get-Current $root) -eq 'v1.1') 'v1.1 is installed'
    Assert ((Get-Marker "$root\data\expenses.db") -eq '42') 'old data was copied'
    Assert ((Get-FileHash -LiteralPath $old).Hash -eq $oldHash) 'the original file is untouched'
    Stop-Dashboard

    Write-Host 'Update'
    Publish-Fake 'v1.2' $zip
    Start-Dashboard
    Assert ((Get-Current $root) -eq 'v1.2') 'v1.2 is installed'
    Assert ((Get-Marker "$root\data\expenses.db") -eq '42') 'data survives the update'
    Assert (@(Get-ChildItem "$root\backup" | Where-Object Name -like '*-before-v1.2').Count -eq 1) 'a backup was made'
    Assert (Test-Path -LiteralPath "$root\app\v1.1") 'the previous version is kept'
    Stop-Dashboard

    Write-Host 'Corrupted download'
    Publish-Fake 'v1.3' $zip
    [IO.File]::WriteAllText("$site\download\v1.3\ExpenseDashboard-win-x64.zip", 'truncated')
    Start-Dashboard
    Assert ((Get-Current $root) -eq 'v1.2') 'still on v1.2'
    Stop-Dashboard

    Write-Host 'Broken release that damages the database'
    $broken = New-Item -ItemType Directory -Force -Path "$work\broken"
    # csc writes the exe from a short ASCII path, then it is copied into place.
    $exe = Join-Path $env:RUNNER_TEMP 'broken-app.exe'
    if (-not $env:RUNNER_TEMP) { $exe = "$env:SystemDrive\Windows\Temp\broken-app.exe" }
    Add-Type -OutputType ConsoleApplication -OutputAssembly $exe -TypeDefinition `
        'class P { static int Main() { System.IO.File.WriteAllText(@"..\..\data\expenses.db", "broken"); return 3; } }'
    Copy-Item $exe "$broken\ExpenseDashboard.Web.exe"; Remove-Item $exe
    Compress-Archive -Path "$broken\*" -DestinationPath "$work\broken.zip"
    Publish-Fake 'v1.4' "$work\broken.zip"
    Start-Dashboard
    Assert ((Get-Current $root) -eq 'v1.2') 'went back to v1.2'
    Assert ((Get-Marker "$root\data\expenses.db") -eq '42') 'the database was restored'
    Assert ([IO.File]::ReadAllText("$root\failed.txt") -eq 'v1.4') 'v1.4 is remembered as failed'
    Stop-Dashboard

    Write-Host 'Offline'
    Stop-Process -Id $server.Id
    $backups = @(Get-ChildItem "$root\backup").Count
    Start-Dashboard
    Assert ((Get-Current $root) -eq 'v1.2') 'v1.2 starts without a network'
    Assert (@(Get-ChildItem "$root\backup").Count -eq $backups) 'no backup is made without an update'
    Stop-Dashboard
    Write-Host 'All launcher checks passed.'
}
catch {
    Get-ChildItem $work -Filter 'run*.log' | ForEach-Object { Write-Host "--- $($_.Name)"; Get-Content -LiteralPath $_.FullName | Write-Host }
    throw
}
finally {
    Stop-Dashboard
    if (-not $server.HasExited) { Stop-Process -Id $server.Id }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
