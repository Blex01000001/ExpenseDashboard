# Builds the files of one GitHub Release into -OutDir (see .github/workflows/ci.yml):
# the app zip, release.txt ("<version> <sha256 of the zip>"), launch.ps1 and the bat.
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutDir
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$null = New-Item -ItemType Directory -Force -Path $OutDir
$publish = Join-Path ([IO.Path]::GetTempPath()) "expense-dashboard-$Version"

# Framework-dependent keeps updates around 5 MB; the launcher checks for the runtime.
dotnet publish "$repo/src/ExpenseDashboard.Web" -c Release -r win-x64 --self-contained false -o $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
Copy-Item "$repo/launcher/launch.ps1" $publish

$zip = Join-Path $OutDir 'ExpenseDashboard-win-x64.zip'
Compress-Archive -Path "$publish/*" -DestinationPath $zip -Force
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path (Resolve-Path $OutDir) 'release.txt'), "$Version $hash`n")
Copy-Item "$repo/launcher/launch.ps1", "$repo/launcher/ExpenseDashboard.bat" $OutDir
Remove-Item $publish -Recurse -Force
