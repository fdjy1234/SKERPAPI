<#
.SYNOPSIS
    建置並逐一執行 SKERPAPI 所有測試專案。

.DESCRIPTION
    以「逐專案、單節點」方式執行，避免 `dotnet test SKERPAPI.sln` 平行執行
    多個 net48 testhost 時偶發卡住的問題。

.EXAMPLE
    pwsh ./scripts/test.ps1
    pwsh ./scripts/test.ps1 -NoBuild
    pwsh ./scripts/test.ps1 -NoRestore   # 套件已還原、無網路環境
#>
param(
    [switch]$NoBuild,
    [switch]$NoRestore,
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $NoBuild) {
        $buildArgs = @('build', 'SKERPAPI.sln', '--nologo', '-c', $Configuration, '-m:1', '-nodeReuse:false', '-p:UseSharedCompilation=false')
        if ($NoRestore) { $buildArgs += '--no-restore' }
        dotnet @buildArgs
        if ($LASTEXITCODE -ne 0) { throw "Build failed." }
    }

    $projects = Get-ChildItem -Path tests -Recurse -Filter *.Tests.csproj | Sort-Object Name
    $failed = @()
    foreach ($proj in $projects) {
        Write-Host "`n=== $($proj.BaseName) ===" -ForegroundColor Cyan
        dotnet test $proj.FullName --nologo --no-build -c $Configuration --blame-hang-timeout 120s
        if ($LASTEXITCODE -ne 0) { $failed += $proj.BaseName }
    }

    if ($failed.Count -gt 0) {
        throw "Test failures in: $($failed -join ', ')"
    }
    Write-Host "`nAll test projects passed." -ForegroundColor Green
}
finally {
    Pop-Location
}
