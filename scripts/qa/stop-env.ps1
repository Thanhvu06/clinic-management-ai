[CmdletBinding(DefaultParameterSetName = 'ByName')]
param(
    [Parameter(Mandatory, ParameterSetName = 'ByFolder')][string]$RunFolder,
    [Parameter(Mandatory, ParameterSetName = 'ByName')][string]$Name,
    [string]$RunRoot = 'E:\test-thu'
)

$ErrorActionPreference = 'Stop'

if ($PSCmdlet.ParameterSetName -eq 'ByName') {
    $latest = Get-ChildItem -Path $RunRoot -Directory -Filter "*-$Name" |
        Where-Object { $_.Name -match "^\d{8}-$([regex]::Escape($Name))$" } |
        Sort-Object Name -Descending | Select-Object -First 1
    if (-not $latest) { throw "Không thấy thư mục chạy *-$Name trong $RunRoot." }
    $RunFolder = $latest.FullName
}
if (-not (Test-Path $RunFolder)) { throw "Không thấy $RunFolder." }

$envFile = Join-Path $RunFolder 'env.json'
$ports = @()
if (Test-Path $envFile) {
    $info = Get-Content $envFile -Raw | ConvertFrom-Json
    $ports = @($info.backendUrl, $info.frontendUrl) | ForEach-Object { ([Uri]$_).Port }
}

foreach ($role in 'frontend', 'backend') {
    $pidFile = Join-Path $RunFolder "$role-pid.txt"
    if (-not (Test-Path $pidFile)) { Write-Host "$role`: không có $pidFile"; continue }
    $processId = [int](Get-Content $pidFile -Raw).Trim()
    if (Get-Process -Id $processId -ErrorAction SilentlyContinue) {
        & taskkill /PID $processId /T /F | Out-Null
        Write-Host "$role`: đã dừng PID $processId"
    } else {
        Write-Host "$role`: PID $processId không còn chạy"
    }
}

Start-Sleep -Seconds 2
$busy = @($ports | Where-Object { Get-NetTCPConnection -State Listen -LocalPort $_ -ErrorAction SilentlyContinue })
if ($busy.Count -gt 0) {
    Write-Warning "Cổng vẫn bận: $($busy -join ', ') (tiến trình không do PID đã ghi quản lý)."
    exit 1
}
Write-Host "Đã dừng môi trường ở $RunFolder"
