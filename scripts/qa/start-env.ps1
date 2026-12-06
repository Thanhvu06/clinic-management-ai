[CmdletBinding()]
param(
    [Parameter(Mandatory)][int]$FrontendPort,
    [Parameter(Mandatory)][int]$BackendPort,
    [Parameter(Mandatory)][string]$Database,
    [Parameter(Mandatory)][string]$Worktree,
    [string]$Name,
    [string]$RunRoot = 'E:\test-thu',
    [switch]$Rebuild,
    [int]$TimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'

function Write-Step([string]$Message) { Write-Host "==> $Message" }

function Test-PortListening([int]$Port) {
    [bool](Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue)
}

function Invoke-Sql([string]$Server, [string]$Query) {
    $output = & sqlcmd -S $Server -E -b -h -1 -W -l 15 -Q "set nocount on; $Query" 2>&1
    if ($LASTEXITCODE -ne 0) { return $null }
    ($output | Where-Object { $_ -and $_.ToString().Trim() }) -join "`n"
}

function Wait-Http([string]$Url, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        try {
            Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 5 | Out-Null
            return $true
        } catch [System.Net.WebException] {
            if ($_.Exception.Response) { return $true }
        } catch { }
        Start-Sleep -Seconds 2
    }
    $false
}

function Resolve-LocalDbServer([string]$DatabaseName) {
    $info = (& sqllocaldb info MSSQLLocalDB 2>&1) -join "`n"
    if ($info -notmatch 'State:\s+Running') {
        Write-Step 'LocalDB MSSQLLocalDB chưa chạy, đang start'
        & sqllocaldb start MSSQLLocalDB | Out-Host
        $info = (& sqllocaldb info MSSQLLocalDB 2>&1) -join "`n"
    }

    $alias = '(localdb)\mssqllocaldb'
    $dbId = Invoke-Sql $alias "select isnull(cast(db_id(N'$DatabaseName') as varchar(10)), 'missing')"
    if ($dbId) {
        if ($dbId -eq 'missing') { throw "Không thấy DB $DatabaseName trên $alias; script không tạo DB." }
        return $alias
    }

    # The alias breaks when LocalDB registry state drifts (docs/demo-reset.md); the pipe still reaches the running instance.
    if ($info -match 'Instance pipe name:\s+(\S+)') {
        $pipe = $Matches[1]
        $dbId = Invoke-Sql $pipe "select isnull(cast(db_id(N'$DatabaseName') as varchar(10)), 'missing')"
        if ($dbId -and $dbId -ne 'missing') {
            Write-Warning "Alias $alias không nối được, dùng named pipe $pipe (đổi sau mỗi lần LocalDB khởi động lại)."
            return $pipe
        }
    }
    throw "Không nối được LocalDB tới DB $DatabaseName. Xem mục Khôi phục LocalDB trong docs/demo-reset.md."
}

function Assert-Ollama {
    $url = 'http://localhost:11434/api/tags'
    try { $tags = Invoke-RestMethod -Uri $url -TimeoutSec 5 } catch { $tags = $null }
    if (-not $tags) {
        $ollama = Get-Command ollama -ErrorAction SilentlyContinue
        if (-not $ollama) { Write-Warning 'Ollama không chạy và không tìm thấy lệnh ollama; chatbot RAG sẽ lỗi.'; return }
        Write-Step 'Ollama chưa chạy, đang bật ollama serve'
        Start-Process -FilePath $ollama.Source -ArgumentList 'serve' -WindowStyle Hidden | Out-Null
        $deadline = (Get-Date).AddSeconds(30)
        while (-not $tags -and (Get-Date) -lt $deadline) {
            Start-Sleep -Seconds 2
            try { $tags = Invoke-RestMethod -Uri $url -TimeoutSec 5 } catch { }
        }
        if (-not $tags) { Write-Warning 'Ollama vẫn không trả lời ở cổng 11434.'; return }
    }
    $names = @($tags.models | ForEach-Object { $_.name })
    foreach ($model in 'bge-m3', 'qwen2.5:7b') {
        if (-not ($names | Where-Object { $_ -eq $model -or $_ -eq "${model}:latest" })) {
            Write-Warning "Ollama thiếu model $model (ollama pull $model)."
        }
    }
    Write-Step "Ollama OK: $($names -join ', ')"
}

$Worktree = (Resolve-Path $Worktree).Path
$commit = (& git -C $Worktree rev-parse --short=7 HEAD).Trim()
if (-not $Name) { $Name = Split-Path $Worktree -Leaf }
$runFolder = Join-Path $RunRoot ("{0}-{1}" -f (Get-Date -Format 'yyyyMMdd'), $Name)
$apiProject = Join-Path $Worktree 'src\backend\ClinicManagement.Api'
$frontend = Join-Path $Worktree 'src\frontend'
$apiExe = Join-Path $apiProject 'bin\Release\net10.0\ClinicManagement.Api.exe'
$buildStamp = Join-Path $apiProject 'bin\Release\net10.0\qa-build-commit.txt'

foreach ($port in $BackendPort, $FrontendPort) {
    if (Test-PortListening $port) { throw "Cổng $port đang bận; dừng môi trường cũ bằng scripts/qa/stop-env.ps1 trước." }
}

$server = Resolve-LocalDbServer $Database
Write-Step "LocalDB: $server, DB $Database"
Assert-Ollama

$builtCommit = if (Test-Path $buildStamp) { (Get-Content $buildStamp -Raw).Trim() } else { '' }
if ($Rebuild -or -not (Test-Path $apiExe) -or $builtCommit -ne $commit) {
    Write-Step "Build backend Release tại $commit"
    & dotnet build $apiProject -c Release --nologo -v q -clp:ErrorsOnly | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Build backend lỗi.' }
    Set-Content -Path $buildStamp -Value $commit -Encoding ascii
}
if (-not (Test-Path (Join-Path $frontend 'node_modules\vite\bin\vite.js'))) {
    Write-Step 'Cài node_modules (npm ci)'
    Push-Location $frontend
    try { & npm ci --no-audit --no-fund | Out-Host } finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw 'npm ci lỗi.' }
}

New-Item -ItemType Directory -Force -Path $runFolder | Out-Null
$backendUrl = "http://localhost:$BackendPort"
$frontendUrl = "http://localhost:$FrontendPort"
$connection = "Server=$server;Database=$Database;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True"

$backendEnv = @{
    ASPNETCORE_ENVIRONMENT = 'Development'
    ConnectionStrings__ClinicManagementDb = $connection
    DemoSeed__Enabled = 'false'
    DemoSeed__SlotCoverageOnly = 'true'
    Rag__IsEnabled = 'true'
}
$frontendEnv = @{ VITE_API_BASE_URL = $backendUrl }

# Windows PowerShell 5.1 Start-Process has no -Environment; children inherit the current process environment.
function Start-Hidden([string]$File, [string[]]$Arguments, [string]$WorkDir, [hashtable]$Environment, [string]$LogName) {
    $saved = @{}
    foreach ($key in $Environment.Keys) {
        $saved[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $Environment[$key], 'Process')
    }
    try {
        Start-Process -FilePath $File -ArgumentList $Arguments -WorkingDirectory $WorkDir -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $runFolder "$LogName.log") `
            -RedirectStandardError (Join-Path $runFolder "$LogName.err.log")
    } finally {
        foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key], 'Process') }
    }
}

Write-Step "Chạy backend $backendUrl"
$backend = Start-Hidden $apiExe @('--urls', $backendUrl) $apiProject $backendEnv 'backend'
Set-Content -Path (Join-Path $runFolder 'backend-pid.txt') -Value $backend.Id -Encoding ascii

Write-Step "Chạy frontend $frontendUrl"
$frontendProcess = Start-Hidden 'node' @('node_modules/vite/bin/vite.js', '--host', 'localhost', '--port', $FrontendPort, '--strictPort') $frontend $frontendEnv 'frontend'
Set-Content -Path (Join-Path $runFolder 'frontend-pid.txt') -Value $frontendProcess.Id -Encoding ascii

[ordered]@{
    commit = $commit; worktree = $Worktree; database = $Database; sqlServer = $server
    backendUrl = $backendUrl; frontendUrl = $frontendUrl; startedAt = (Get-Date).ToString('s')
} | ConvertTo-Json | Set-Content -Path (Join-Path $runFolder 'env.json') -Encoding utf8

$backendReady = Wait-Http "$backendUrl/api/v1/auth/login" $TimeoutSeconds
$frontendReady = Wait-Http "$frontendUrl/login" 60
if (-not $backendReady) { Write-Warning "Backend chưa trả lời sau $TimeoutSeconds giây; xem $runFolder\backend.log" }
if (-not $frontendReady) { Write-Warning "Frontend chưa trả lời; xem $runFolder\frontend.log" }

Write-Host ''
Write-Host "Commit:   $commit ($Worktree)"
Write-Host "DB:       $Database @ $server"
Write-Host "Backend:  $backendUrl (PID $($backend.Id))"
Write-Host "Frontend: $frontendUrl/login (PID $($frontendProcess.Id))"
Write-Host "Log/PID:  $runFolder"
Write-Host "Dừng:     scripts/qa/stop-env.ps1 -RunFolder '$runFolder'"
if (-not ($backendReady -and $frontendReady)) { exit 1 }
