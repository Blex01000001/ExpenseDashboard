# 由 ExpenseDashboard.bat 呼叫：更新 → 啟動網站 → 開瀏覽器。關掉視窗，網站就停止。
#
# 要能在 Windows 內建的 Windows PowerShell 5.1 執行；檔案必須是 UTF-8 with BOM。
# 這個檔案會跟著每個版本一起發佈，新版確認能啟動後才會換掉安裝資料夾裡的舊檔。
#
# 安裝資料夾（預設 %LOCALAPPDATA%\ExpenseDashboard）：
#   app\<版本>\   程式，保留目前與上一版        current.txt  目前版本
#   data\         資料庫，更新程式時不會覆蓋    failed.txt   啟動失敗過、不再嘗試的版本
#   backup\       更新前的資料庫備份，保留 5 份
#
# 測試用環境變數：EXPENSE_DASHBOARD_HOME、_RELEASES（bat 會設定預設值）、_PORT、_NO_BROWSER。

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # 進度列會讓 5.1 的下載慢很多
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Root = $env:EXPENSE_DASHBOARD_HOME
$Releases = $env:EXPENSE_DASHBOARD_RELEASES
$Port = if ($env:EXPENSE_DASHBOARD_PORT) { $env:EXPENSE_DASHBOARD_PORT } else { '5290' }
$Url = "http://localhost:$Port"
$AppDir = Join-Path $Root 'app'
$DataDir = Join-Path $Root 'data'
$BackupDir = Join-Path $Root 'backup'
$CurrentFile = Join-Path $Root 'current.txt'
$FailedFile = Join-Path $Root 'failed.txt'
$Database = Join-Path $DataDir 'expenses.db'
$BackupsToKeep = 5

function Read-State([string]$Path) {
    if (Test-Path -LiteralPath $Path) { return ([IO.File]::ReadAllText($Path)).Trim() }
    return ''
}

function Get-VersionDir([string]$Version) { Join-Path $AppDir $Version }

# 'ours'：記帳儀表板正在執行；'other'：連接埠被別的程式占用；'none'：沒有人在聽。
function Get-SiteState {
    # 先查有沒有人在聽：Windows 連到沒人聽的埠要好幾秒才會被拒絕，看起來和逾時一樣。
    $listeners = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
    if (-not ($listeners | Where-Object { $_.Port -eq [int]$Port })) { return 'none' }

    $request = [Net.WebRequest]::Create("$Url/ping")
    $request.Proxy = $null
    $request.Timeout = 3000
    $request.ReadWriteTimeout = 3000
    try {
        $response = $request.GetResponse()
        try {
            $text = (New-Object IO.StreamReader($response.GetResponseStream())).ReadToEnd()
        }
        finally { $response.Close() }
        if ($text -eq 'ExpenseDashboard') { return 'ours' }
        return 'other'
    }
    catch { return 'other' }
}

function Open-Site {
    Write-Host "網址：$Url"
    if (-not $env:EXPENSE_DASHBOARD_NO_BROWSER) { Start-Process $Url }
}

function Assert-Runtime {
    $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
    $runtimes = @()
    try { $runtimes = @(& $dotnet --list-runtimes) } catch { }
    if (-not ($runtimes -match '^Microsoft\.AspNetCore\.App 10\.')) {
        throw '找不到 ASP.NET Core 10 執行環境。請到 https://dotnet.microsoft.com/download/dotnet/10.0 安裝 ASP.NET Core Runtime 10（x64）後再試一次。'
    }
}

# 回傳最新版的 @{ Version; Sha256 }；沒有網路或查詢失敗時回傳 $null。
function Get-LatestRelease {
    $file = Join-Path $Root 'release.tmp'
    try {
        Invoke-WebRequest -UseBasicParsing -TimeoutSec 5 -Uri "$Releases/latest/download/release.txt" -OutFile $file
        $parts = (Read-State $file) -split '\s+'
        # 版本會拿來組路徑與網址，格式不對就不採用。
        if ($parts.Count -ne 2 -or $parts[0] -notmatch '^v[0-9][0-9.]*$' -or $parts[1] -notmatch '^[0-9a-fA-F]{64}$') {
            throw '版本資訊的格式不正確。'
        }
        return @{ Version = $parts[0]; Sha256 = $parts[1] }
    }
    catch {
        Write-Host "無法檢查更新：$($_.Exception.Message)"
        return $null
    }
    finally { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
}

function Install-Release($Release) {
    $target = Get-VersionDir $Release.Version
    $partial = "$target.partial"
    $zip = "$target.zip"
    $null = New-Item -ItemType Directory -Force -Path $AppDir
    try {
        Invoke-WebRequest -UseBasicParsing -TimeoutSec 300 -OutFile $zip `
            -Uri "$Releases/download/$($Release.Version)/ExpenseDashboard-win-x64.zip"
        if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $Release.Sha256) {
            throw '下載的檔案不完整（雜湊值不符）。'
        }
        foreach ($old in $partial, $target) {
            if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
        }
        Expand-Archive -LiteralPath $zip -DestinationPath $partial
        # 防毒軟體可能正在掃描剛解壓縮的檔案，改名失敗就稍等再試。
        for ($attempt = 1; ; $attempt++) {
            try { Move-Item -LiteralPath $partial -Destination $target; break }
            catch { if ($attempt -ge 5) { throw }; Start-Sleep -Seconds 1 }
        }
    }
    finally { Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue }
}

# 複製資料庫。還沒併回主檔的資料在 -wal；-shm 可由 -wal 重建，不複製。
# 主檔最後才複製：中途失敗時不會留下看似完整的資料庫。
function Copy-Database([string]$From, [string]$ToDir) {
    $null = New-Item -ItemType Directory -Force -Path $ToDir
    $to = Join-Path $ToDir 'expenses.db'
    foreach ($suffix in '-wal', '-shm') {
        if (Test-Path -LiteralPath "$to$suffix") { Remove-Item -LiteralPath "$to$suffix" -Force }
    }
    if (Test-Path -LiteralPath "$From-wal") { Copy-Item -LiteralPath "$From-wal" -Destination "$to-wal" }
    Copy-Item -LiteralPath $From -Destination $to -Force
}

# 找出可以匯入的資料庫；有問題時丟出說明。可指定檔案，也可指定專案資料夾。
function Resolve-OldDatabase([string]$Answer) {
    $path = $Answer.Trim().Trim('"')
    if (Test-Path -LiteralPath $path -PathType Container) {
        $candidates = 'expenses.db', 'App_Data\expenses.db', 'src\ExpenseDashboard.Web\App_Data\expenses.db' |
            ForEach-Object { Join-Path $path $_ } | Where-Object { Test-Path -LiteralPath $_ }
        $path = @($candidates)[0]
    }
    if (-not $path -or -not (Test-Path -LiteralPath $path -PathType Leaf)) { throw '找不到資料庫檔案。' }

    $path = (Resolve-Path -LiteralPath $path).ProviderPath

    # 獨占開啟：網站還在用這個檔案時會失敗，避免複製到一半的資料。
    try { $stream = [IO.File]::Open($path, 'Open', 'Read', 'None') }
    catch { throw '檔案正在使用中。請先停止 Visual Studio 裡執行的網站再試。' }
    try {
        $header = New-Object byte[] 15
        $null = $stream.Read($header, 0, 15)
    }
    finally { $stream.Dispose() }
    if ([Text.Encoding]::ASCII.GetString($header) -ne 'SQLite format 3') { throw '這不是記帳儀表板的資料庫檔案。' }
    return $path
}

function Import-OldDatabase {
    Write-Host ''
    Write-Host '第一次使用：要沿用原本的資料嗎？'
    Write-Host '請把專案資料夾或 expenses.db 拖進這個視窗再按 Enter（原檔不會更動）。'
    Write-Host '不需要的話直接按 Enter，會從空白資料開始。'
    while ($true) {
        $answer = Read-Host '位置'
        if (-not $answer -or -not $answer.Trim()) { return }
        try {
            Copy-Database (Resolve-OldDatabase $answer) $DataDir
            Write-Host '已複製原本的資料。'
            return
        }
        catch { Write-Host $_.Exception.Message }
    }
}

function Backup-Database([string]$Version) {
    if (-not (Test-Path -LiteralPath $Database)) { return $null }
    $dir = Join-Path $BackupDir "$(Get-Date -Format 'yyyyMMdd-HHmmss')-before-$Version"
    Copy-Database $Database $dir
    Get-ChildItem -LiteralPath $BackupDir -Directory | Sort-Object Name -Descending |
        Select-Object -Skip $BackupsToKeep | Remove-Item -Recurse -Force
    return $dir
}

function Start-Site([string]$Version) {
    $dir = Get-VersionDir $Version
    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:ASPNETCORE_URLS = $Url
    $env:ConnectionStrings__Expenses = "Data Source=""$Database"""
    $env:Logging__LogLevel__Default = 'Warning'
    [Environment]::SetEnvironmentVariable('Logging__LogLevel__Microsoft.AspNetCore.HttpsPolicy', 'Error')
    $null = New-Item -ItemType Directory -Force -Path $DataDir
    $process = Start-Process -FilePath (Join-Path $dir 'ExpenseDashboard.Web.exe') -WorkingDirectory $dir -NoNewWindow -PassThru
    $null = $process.Handle   # 先取得 handle，結束後才讀得到 ExitCode
    return $process
}

function Stop-Site($Process) {
    if ($Process -and -not $Process.HasExited) {
        $Process.Kill()
        $null = $Process.WaitForExit(10000)
    }
}

function Wait-Site($Process, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if ($Process.HasExited) { return $false }
        if ((Get-SiteState) -eq 'ours') { return $true }
        Start-Sleep -Milliseconds 300
    }
    return $false
}

# 新版確認能用之後才呼叫：記錄版本、換上新版的啟動腳本、清掉更舊的版本。
function Complete-Update([string]$Version, [string]$Previous) {
    [IO.File]::WriteAllText($CurrentFile, $Version)
    $script = Join-Path (Get-VersionDir $Version) 'launch.ps1'
    if (Test-Path -LiteralPath $script) {
        $installed = Join-Path $Root 'launch.ps1'
        Copy-Item -LiteralPath $script -Destination "$installed.new" -Force
        Move-Item -LiteralPath "$installed.new" -Destination $installed -Force
    }
    Get-ChildItem -LiteralPath $AppDir -Directory | Where-Object { $_.Name -ne $Version -and $_.Name -ne $Previous } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
}

function Invoke-Launcher {
    $state = Get-SiteState
    if ($state -eq 'ours') {
        Write-Host '記帳儀表板已經在執行，直接開啟瀏覽器。'
        Open-Site
        return
    }
    if ($state -eq 'other') { throw "連接埠 $Port 被其他程式占用，無法啟動。" }

    Assert-Runtime

    $current = Read-State $CurrentFile
    if ($current -and -not (Test-Path -LiteralPath (Get-VersionDir $current))) { $current = '' }

    Write-Host '檢查更新中…'
    $version = $current
    $latest = Get-LatestRelease
    if ($latest -and $latest.Version -ne $current) {
        if ($current -and $latest.Version -eq (Read-State $FailedFile)) {
            Write-Host "新版 $($latest.Version) 先前無法啟動，略過。"
        }
        else {
            Write-Host "下載新版 $($latest.Version)…"
            try { Install-Release $latest; $version = $latest.Version }
            catch {
                if (-not $current) { throw }
                Write-Host "更新失敗，改用現有版本：$($_.Exception.Message)"
            }
        }
    }
    if (-not $version) { throw '還沒有安裝任何版本，第一次啟動需要網路。' }

    if (-not (Test-Path -LiteralPath $Database)) { Import-OldDatabase }

    $process = $null
    try {
        if ($version -ne $current) {
            $backup = Backup-Database $version
            Write-Host "啟動 $version…"
            $process = Start-Site $version
            if (Wait-Site $process 30) {
                Complete-Update $version $current
            }
            else {
                Stop-Site $process
                if ($backup) { Copy-Database (Join-Path $backup 'expenses.db') $DataDir }
                if (-not $current) { throw "$version 無法啟動。" }
                [IO.File]::WriteAllText($FailedFile, $version)
                Write-Host "新版 $version 無法啟動，已還原資料並改用 $current。"
                $version = $current
                $process = $null
            }
        }
        if (-not $process) {
            Write-Host "啟動 $version…"
            $process = Start-Site $version
            if (-not (Wait-Site $process 60)) { throw "$version 無法啟動。" }
        }

        Write-Host ''
        Write-Host "記帳儀表板 $version 執行中。關閉這個視窗就會停止。"
        Open-Site
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "網站意外停止（代碼 $($process.ExitCode)）。" }
    }
    finally { Stop-Site $process }
}

# 連點兩次 bat：第二個視窗等第一個啟動好，再開瀏覽器即可，避免同時更新。
$mutex = New-Object Threading.Mutex($false, "Local\ExpenseDashboard-$Port")
$owned = $false
try {
    try { $owned = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $owned = $true }
    if (-not $owned) {
        Write-Host '另一個視窗正在啟動記帳儀表板，請稍候…'
        $deadline = (Get-Date).AddMinutes(3)
        while ((Get-SiteState) -ne 'ours') {
            if ((Get-Date) -gt $deadline) { throw '等候逾時，請查看另一個視窗的訊息。' }
            Start-Sleep -Milliseconds 500
        }
        Open-Site
    }
    else { Invoke-Launcher }
    exit 0
}
catch {
    Write-Host ''
    Write-Host "錯誤：$($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    if ($owned) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
