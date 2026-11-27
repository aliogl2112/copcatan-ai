using Copcatan.BuildingBlocks.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Copcatan.BuildingBlocks.Security.Envelope;

public static class EnvelopeSetup
{
    public static IServiceCollection AddCopcatanEnvelope(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var allowEphemeral = SecurityEnvironment.AllowsEphemeralKeys(environment);
        services.AddOptions<EnvelopeOptions>()
            .Bind(configuration.GetSection(EnvelopeOptions.SectionName))
            .Validate(o => allowEphemeral || (o.Keys.Count > 0 && !string.IsNullOrWhiteSpace(o.SigningKeyPem)), "Envelope:Keys ve Envelope:SigningKeyPem tanımlı değil.")
            .Validate(o => o.MaxClockSkew > TimeSpan.Zero && o.MaxClockSkew <= TimeSpan.FromMinutes(10), "Envelope:MaxClockSkew 0-10 dk olmalı.")
            .Validate(o => o.PublicKeyLifetime > TimeSpan.Zero && o.PublicKeyLifetime <= TimeSpan.FromDays(7), "Envelope:PublicKeyLifetime 0-7 gün olmalı.")
            .ValidateOnStart();
        services.AddSingleton<EnvelopeKeyRing>();
        services.AddSingleton<EnvelopeService>();
        return services;
    }
}
