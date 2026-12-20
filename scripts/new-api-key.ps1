<#
.SYNOPSIS
    為用戶端產生新的 API 金鑰；用戶端不存在時一併建立。
    資料庫只存雜湊，金鑰僅在此顯示一次。

.EXAMPLE
    pwsh ./scripts/new-api-key.ps1 -ClientId client-aoi -Roles AOI_Operator
    pwsh ./scripts/new-api-key.ps1 -ClientId client-aoi -KeyName '2027 輪替' -ExpiresInDays 365
#>
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Za-z0-9._-]{1,64}$')]
    [string]$ClientId,
    [string[]]$Roles = @(),
    [ValidateLength(1, 100)]
    [string]$KeyName = 'default',
    [ValidateRange(0, 3650)]
    [int]$ExpiresInDays = 0,   # 0 = 不過期
    [string]$Server = '(localdb)\MSSQLLocalDB',
    [string]$Database = 'SKERPAPI'
)

$ErrorActionPreference = 'Stop'

$bytes = [byte[]]::new(32)
[System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
$apiKey = [Convert]::ToHexString($bytes).ToLowerInvariant()
$hash = [System.Security.Cryptography.SHA256]::HashData([System.Text.Encoding]::UTF8.GetBytes($apiKey))

$connection = [System.Data.SqlClient.SqlConnection]::new(
    "Data Source=$Server;Initial Catalog=$Database;Integrated Security=True;Connect Timeout=60")
try {
    $connection.Open()
    $transaction = $connection.BeginTransaction()

    function Invoke-Sql([string]$Sql, [hashtable]$Parameters) {
        $command = $connection.CreateCommand()
        $command.Transaction = $transaction
        $command.CommandText = $Sql
        foreach ($name in $Parameters.Keys) {
            [void]$command.Parameters.AddWithValue("@$name", $Parameters[$name])
        }
        [void]$command.ExecuteNonQuery()
    }

    Invoke-Sql @'
IF NOT EXISTS (SELECT 1 FROM dbo.ApiClient WHERE ClientId = @id)
    INSERT INTO dbo.ApiClient (ClientId, ClientName) VALUES (@id, @id);
'@ @{ id = $ClientId }

    foreach ($role in $Roles) {
        Invoke-Sql @'
IF NOT EXISTS (SELECT 1 FROM dbo.ClientRole WHERE ClientId = @id AND RoleId = @role)
    INSERT INTO dbo.ClientRole (ClientId, RoleId) VALUES (@id, @role);
'@ @{ id = $ClientId; role = $role }
    }

    Invoke-Sql @'
INSERT INTO dbo.ApiClientKey (ClientId, KeyHash, KeyName, ExpiresAt)
VALUES (@id, @hash, @name, CASE WHEN @days = 0 THEN NULL ELSE DATEADD(DAY, @days, SYSUTCDATETIME()) END);
'@ @{ id = $ClientId; hash = $hash; name = $KeyName; days = $ExpiresInDays }

    $transaction.Commit()
}
finally { $connection.Dispose() }

Write-Host "API key for '$ClientId' (shown once, store it safely):" -ForegroundColor Yellow
Write-Output $apiKey
