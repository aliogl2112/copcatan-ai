using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Copcatan.BuildingBlocks.Messaging;

public static class OutboxModelBuilderExtensions
{
    public const string TableName = "OutboxMessages";

    /// <summary>Modülün şemasına <c>OutboxMessages</c> tablosunu ekler (her modül kendi outbox'ı; aynı işlemde yazılır).</summary>
    public static ModelBuilder AddOutboxMessages(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable(TableName);
            b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasMaxLength(OutboxMessage.TypeMaxLength).IsUnicode(false);
            b.Property(x => x.Payload).HasMaxLength(OutboxMessage.PayloadMaxLength);
            b.Property(x => x.LastError).HasMaxLength(OutboxMessage.LastErrorMaxLength);
            b.Property(x => x.LockToken).IsConcurrencyToken();
            b.Ignore(x => x.IsPending);
            b.HasIndex(x => x.NextAttemptAt).HasFilter("[ProcessedAt] IS NULL AND [DeadLetteredAt] IS NULL");
            b.HasIndex(x => x.ProcessedAt).HasFilter("[ProcessedAt] IS NOT NULL");
        });
        return modelBuilder;
    }
}

public static class OutboxServiceCollectionExtensions
{
    /// <summary>
    /// Ortak outbox servisleri (bir kez) + <typeparamref name="TContext"/> için dağıtıcı. Taşıyıcı: Service Bus ayarı varsa
    /// Azure Service Bus (gönderici + alıcı), yoksa süreç içi.
    /// </summary>
    public static IServiceCollection AddOutbox<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (!services.Any(d => d.ServiceType == typeof(OutboxProcessor)))
        {
            var section = configuration.GetSection(OutboxOptions.SectionName);
            var connectionString = configuration.GetConnectionString(AzureServiceBusOutboxOptions.ConnectionStringName);
            services.AddOptions<OutboxOptions>()
                .Bind(section)
                .Configure(o => o.AzureServiceBus.ConnectionString = connectionString)
                .Validate(o => o.IsValid(), "Outbox ayarları geçersiz.")
                .ValidateOnStart();
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<OutboxHandlerInvoker>();
            services.AddSingleton<OutboxProcessor>();

            var asb = new AzureServiceBusOutboxOptions();
            section.GetSection("AzureServiceBus").Bind(asb);
            asb.ConnectionString = connectionString;
            if (asb.Enabled)
            {
                services.AddSingleton<ServiceBusClientHolder>();
                services.AddSingleton<IOutboxTransport, AzureServiceBusOutboxTransport>();
                services.AddHostedService<ServiceBusOutboxConsumer>();
            }
            else
            {
                services.AddSingleton<IOutboxTransport, InProcessOutboxTransport>();
            }
        }

        services.AddHostedService<OutboxDispatcherService<TContext>>();
        return services;
    }
}
