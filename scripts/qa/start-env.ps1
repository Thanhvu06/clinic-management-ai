[CmdletBinding()]
param(
    [Parameter(Mandatory)][int]$FrontendPort,
    [Parameter(Mandatory)][int]$BackendPort,
    [Parameter(Mandatory)][string]$Database,
    [Parameter(Mandatory)][string]$Worktree,
    [string]$Name,
    [string]$RunRoot = 'E:\test-thu',
    [string]$UploadsRoot,
    [string]$SqlServer,
    [switch]$Rebuild,
    [switch]$EnableGemini,
    [ValidateNotNullOrEmpty()][string]$GeminiModel = 'gemini-3.5-flash-lite',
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

# Uploads live outside the worktree so a new worktree for the same DB keeps the files the DB points to.
function Initialize-Uploads([string]$Root, [string]$Server, [string]$DatabaseName, [string]$WorktreePath) {
    $medicines = Join-Path $Root 'medicines'
    New-Item -ItemType Directory -Force -Path $medicines, (Join-Path $Root 'diagnostics') | Out-Null

    $oldUploads = Join-Path $WorktreePath 'src\backend\ClinicManagement.Api\uploads'
    foreach ($kind in 'medicines', 'diagnostics') {
        $source = Join-Path $oldUploads $kind
        if (-not (Test-Path $source)) { continue }
        $destination = Join-Path $Root $kind
        Get-ChildItem -Path $source -File | Where-Object { -not (Test-Path (Join-Path $destination $_.Name)) } |
            Copy-Item -Destination $destination
    }

    $rows = Invoke-Sql $Server "use [$DatabaseName]; select Code + '|' + ImagePath from Medicines where ImagePath is not null"
    if ($null -eq $rows) { Write-Warning "Không đọc được ImagePath của bảng Medicines trong $DatabaseName; bỏ qua khôi phục ảnh thuốc."; return }
    $seedImages = Join-Path $WorktreePath 'src\backend\ClinicManagement.Api\SeedData\medicine-images'
    $restored = 0
    $missing = @()
    foreach ($row in @($rows -split "`n" | Where-Object { $_ -match '\|' })) {
        $code, $imagePath = $row.Trim() -split '\|', 2
        if ($imagePath -notmatch '^[A-Za-z0-9_-]+\.(png|jpg|webp)$') { $missing += "$code ($imagePath)"; continue }
        $extension = $Matches[1]
        $target = Join-Path $medicines $imagePath
        if (Test-Path $target) { continue }
        $names = if ($extension -eq 'jpg') { "$code.jpg", "$code.jpeg" } else { @("$code.$extension") }
        $source = $names | ForEach-Object { Join-Path $seedImages $_ } | Where-Object { Test-Path $_ } | Select-Object -First 1
        if ($code -match '^MED\d{2}$' -and $source) {
            Copy-Item -Path $source -Destination $target
            $restored++
        } else {
            $missing += "$code ($imagePath)"
        }
    }
    Write-Step "Uploads: $Root (khôi phục $restored ảnh thuốc từ SeedData)"
    if ($missing.Count -gt 0) { Write-Warning "Thiếu ảnh thuốc không khôi phục được: $($missing -join ', ')" }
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

$server = if ($SqlServer) { $SqlServer } else { Resolve-LocalDbServer $Database }
Write-Step "LocalDB: $server, DB $Database"
if (-not $UploadsRoot) { $UploadsRoot = Join-Path (Join-Path $RunRoot 'uploads') $Database }
Initialize-Uploads $UploadsRoot $server $Database $Worktree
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

$geminiKey = if ($EnableGemini) {
    $processGeminiKey = [Environment]::GetEnvironmentVariable('GEMINI_API_KEY', 'Process')
    if ([string]::IsNullOrWhiteSpace($processGeminiKey)) {
        [Environment]::GetEnvironmentVariable('GEMINI_API_KEY', 'User')
    } else {
        $processGeminiKey
    }
}
$geminiEnabled = $EnableGemini -and -not [string]::IsNullOrWhiteSpace($geminiKey)
if ($EnableGemini -and -not $geminiEnabled) {
    Write-Warning 'Thiếu GEMINI_API_KEY trong môi trường Windows. Backend sẽ dùng chế độ nội bộ.'
}
$backendEnv = @{
    AiProvider__PatientChatOnly = 'true'
    AiProvider__IsEnabled = if ($geminiEnabled) { 'true' } else { 'false' }
    GEMINI_API_KEY = if ($geminiEnabled) { $geminiKey } else { $null }
    # Development loads user secrets; an environment variable is the only layer that reliably beats them.
    AiProvider__ModelName = if ($geminiEnabled) { $GeminiModel.Trim() } else { $null }
    ASPNETCORE_ENVIRONMENT = 'Development'
    ConnectionStrings__ClinicManagementDb = $connection
    DemoSeed__Enabled = 'false'
    DemoSeed__SlotCoverageOnly = 'true'
    DemoSeed__SurveyDataset = if ($Database -cmatch '^ClinicCare_QA_Survey_\d{8}$') { 'true' } else { 'false' }
    Rag__IsEnabled = 'true'
    Storage__MedicineImagesPath = Join-Path $UploadsRoot 'medicines'
    Storage__DiagnosticAttachmentsPath = Join-Path $UploadsRoot 'diagnostics'
}
$frontendEnv = @{ VITE_API_BASE_URL = $backendUrl; GEMINI_API_KEY = $null }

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
    commit = $commit; worktree = $Worktree; database = $Database; sqlServer = $server; uploads = $UploadsRoot
    backendUrl = $backendUrl; frontendUrl = $frontendUrl; geminiEnabled = $geminiEnabled
    geminiModel = if ($geminiEnabled) { $GeminiModel.Trim() } else { $null }; startedAt = (Get-Date).ToString('s')
} | ConvertTo-Json | Set-Content -Path (Join-Path $runFolder 'env.json') -Encoding utf8

$backendReady = Wait-Http "$backendUrl/api/v1/auth/login" $TimeoutSeconds
$frontendReady = Wait-Http "$frontendUrl/login" 60
if (-not $backendReady) { Write-Warning "Backend chưa trả lời sau $TimeoutSeconds giây; xem $runFolder\backend.log" }
if (-not $frontendReady) { Write-Warning "Frontend chưa trả lời; xem $runFolder\frontend.log" }

Write-Host ''
Write-Host "Commit:   $commit ($Worktree)"
Write-Host "DB:       $Database @ $server"
Write-Host "Uploads:  $UploadsRoot"
Write-Host "Backend:  $backendUrl (PID $($backend.Id))"
Write-Host "Frontend: $frontendUrl/login (PID $($frontendProcess.Id))"
Write-Host "Gemini:   $(if ($geminiEnabled) { "bật, model $($GeminiModel.Trim())" } else { 'tắt' })"
Write-Host "Log/PID:  $runFolder"
Write-Host "Dừng:     scripts/qa/stop-env.ps1 -RunFolder '$runFolder'"
if (-not ($backendReady -and $frontendReady)) { exit 1 }
