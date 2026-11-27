using System.Security.Cryptography;
using System.Text;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

public static class PurchaseTokens
{
    public const int MaxLength = 2048;

    /// <summary><c>IFieldEncryptor</c> amacı (AAD); şifreli değer başka kolona taşınırsa çözülmez.</summary>
    public const string Purpose = "subscriptions.purchase_token";

    public static bool IsWellFormed(string? token) =>
        !string.IsNullOrEmpty(token) && token.Length <= MaxLength && token.All(c => c is > ' ' and < (char)127);

    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    /// <summary>
    /// Satın alımda <c>obfuscatedAccountId</c> olarak gönderilen değer: kullanıcı kimliğinin SHA-256 özeti (64 hex).
    /// Token başka bir hesaba bağlanamaz (ADR-037).
    /// </summary>
    public static string AccountId(Guid userId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("D"))));
}
