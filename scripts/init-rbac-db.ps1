<#
.SYNOPSIS
    建立 RBAC 資料庫（若不存在），並執行 database/*.sql。可重複執行。

.EXAMPLE
    pwsh ./scripts/init-rbac-db.ps1
    pwsh ./scripts/init-rbac-db.ps1 -Server myserver -Database SKERPAPI
#>
param(
    [string]$Server = '(localdb)\MSSQLLocalDB',
    [ValidatePattern('^[A-Za-z0-9_]+$')]
    [string]$Database = 'SKERPAPI'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Invoke-Sql([string]$Catalog, [string]$Sql) {
    $connection = [System.Data.SqlClient.SqlConnection]::new(
        "Data Source=$Server;Initial Catalog=$Catalog;Integrated Security=True;Connect Timeout=60")
    try {
        $connection.Open()
        $command = $connection.CreateCommand()
        $command.CommandText = $Sql
        [void]$command.ExecuteNonQuery()
    }
    finally { $connection.Dispose() }
}

Invoke-Sql 'master' "IF DB_ID(N'$Database') IS NULL CREATE DATABASE [$Database];"
foreach ($file in Get-ChildItem (Join-Path $root 'database') -Filter *.sql | Sort-Object Name) {
    Write-Host "Running $($file.Name)"
    Invoke-Sql $Database (Get-Content $file.FullName -Raw -Encoding utf8)
}
Write-Host "Database '$Database' on '$Server' is ready." -ForegroundColor Green
