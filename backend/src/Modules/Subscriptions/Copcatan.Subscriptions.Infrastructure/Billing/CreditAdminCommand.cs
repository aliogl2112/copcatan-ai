using System.Globalization;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>
/// Kara liste yönetimi yalnızca sunucu yöneticisinde (ADR-038); uygulamada veya API'de karşılığı yok.
/// <c>dotnet Copcatan.Api.dll credits-blocklist</c> listeler, <c>credits-unblock &lt;index-hex&gt;</c> kaldırır
/// (ör. ikinci el cihaz). Düz cihaz/hesap kimliği yazılmaz; yalnızca blind index ve borç.
/// </summary>
public static class CreditAdminCommand
{
    public const string ListVerb = "credits-blocklist";
    public const string UnblockVerb = "credits-unblock";

    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        var scope = services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
            if (args.Contains(ListVerb, StringComparer.OrdinalIgnoreCase))
            {
                var blocks = await db.CreditBlocks.AsNoTracking().OrderByDescending(b => b.UpdatedAt).Take(500)
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
                foreach (var b in blocks)
                {
                    await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                        $"{Convert.ToHexStringLower(b.Index)}\t{b.Kind}\tborç={b.Debt}\t{b.UpdatedAt:O}")).ConfigureAwait(false);
                }

                return 0;
            }

            var position = args.ToList().FindIndex(a => string.Equals(a, UnblockVerb, StringComparison.OrdinalIgnoreCase));
            if (position < 0 || position + 1 >= args.Count)
            {
                await output.WriteLineAsync($"Kullanım: {ListVerb} | {UnblockVerb} <index-hex>").ConfigureAwait(false);
                return 2;
            }

            byte[] index;
            try
            {
                index = Convert.FromHexString(args[position + 1]);
            }
            catch (FormatException)
            {
                await output.WriteLineAsync("Geçersiz index.").ConfigureAwait(false);
                return 2;
            }

            var removed = await db.CreditBlocks.Where(b => b.Index == index).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(removed == 1 ? "Kara listeden kaldırıldı." : "Kayıt bulunamadı.").ConfigureAwait(false);
            return removed == 1 ? 0 : 1;
        }
    }
}
