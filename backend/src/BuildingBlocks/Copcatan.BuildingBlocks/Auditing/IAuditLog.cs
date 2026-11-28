namespace Copcatan.BuildingBlocks.Auditing;

/// <summary>
/// PII'siz denetim kaydı (§8, ADR-015). Yalnızca olay türü, sonuç, iç kimlikler ve sabit neden kodu yazılır;
/// e-posta, token, IP, cihaz tanımlayıcısı veya serbest metin yazılmaz.
/// </summary>
public interface IAuditLog
{
    Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken);
}

public enum AuditOutcome
{
    Success = 1,
    Failure = 2,
}

/// <summary>
/// Denetim olayı. <c>Type</c> sabit olay türüdür (<see cref="AuditEventTypes"/>); <c>Reason</c> sabit, makine okunur
/// neden kodudur (ör. "invalid_nonce"), serbest metin değildir.
/// </summary>
public sealed record AuditEvent(string Type, AuditOutcome Outcome, Guid? UserId = null, Guid? DeviceId = null, string? Reason = null);

public static class AuditEventTypes
{
    public const string LoginSucceeded = "auth.login.succeeded";
    public const string LoginFailed = "auth.login.failed";
    public const string AgeGateDenied = "auth.age_gate.denied";
    public const string RefreshReuseDetected = "auth.refresh.reuse_detected";
    public const string RefreshFailed = "auth.refresh.failed";
    public const string Logout = "auth.logout";
    public const string AccessTokenInvalid = "auth.access_token.invalid";
    public const string AuthorizationDenied = "authz.denied";
    public const string IntegrityFailed = "integrity.failed";
    public const string DeviceRevoked = "identity.device.revoked";
    public const string AccountDeletionRequested = "identity.account.deletion_requested";
    public const string AccountPurged = "identity.account.purged";
    public const string AccountClosedUnderage = "identity.account.closed_underage";
    public const string DataExported = "identity.account.data_exported";
    public const string CreditsPurchased = "credits.purchased";
    public const string CreditsPurchaseRejected = "credits.purchase_rejected";
    public const string CreditsVoided = "credits.voided";
    public const string RtdnRejected = "billing.rtdn.rejected";
}
