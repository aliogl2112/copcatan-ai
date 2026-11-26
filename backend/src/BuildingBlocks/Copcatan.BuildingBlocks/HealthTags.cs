namespace Copcatan.BuildingBlocks;

/// <summary>Health check etiketleri. <c>/health/ready</c> yalnızca <see cref="Ready"/> etiketli kontrolleri çalıştırır.</summary>
public static class HealthTags
{
    public const string Ready = "ready";
}
