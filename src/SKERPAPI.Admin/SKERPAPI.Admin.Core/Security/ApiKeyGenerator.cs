using System.Security.Cryptography;
using System.Text;

namespace SKERPAPI.Admin.Core.Security;

/// <summary>產生的 API 金鑰：明文只顯示一次，資料庫只存雜湊。</summary>
public sealed record GeneratedApiKey(string PlainKey, byte[] KeyHash);

/// <summary>
/// API 金鑰產生與雜湊。與 scripts/new-api-key.ps1 使用相同格式：
/// 32 bytes 隨機值 → 小寫十六進位字串；資料庫存 SHA-256(UTF-8) 的 32 bytes。
/// </summary>
public static class ApiKeyGenerator
{
    public static GeneratedApiKey Generate()
    {
        var bytes = new byte[32];
        RandomNumberGenerator.Fill(bytes);
        var plainKey = Convert.ToHexString(bytes).ToLowerInvariant();
        return new GeneratedApiKey(plainKey, Hash(plainKey));
    }

    public static byte[] Hash(string plainKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(plainKey);
        return SHA256.HashData(Encoding.UTF8.GetBytes(plainKey));
    }
}
