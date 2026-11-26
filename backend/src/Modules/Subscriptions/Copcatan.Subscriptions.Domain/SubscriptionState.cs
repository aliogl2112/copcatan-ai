namespace Copcatan.Subscriptions.Domain;

/// <summary>Google Play abonelik durumları (§7).</summary>
public enum SubscriptionState
{
    InTrial,
    Active,
    InGracePeriod,
    OnHold,

    /// <summary>Kullanıcı iptal etti; süre sonuna kadar yetki sürer.</summary>
    Canceled,
    Expired,

    /// <summary>İade veya voided: yetki hemen biter.</summary>
    Revoked,
}
