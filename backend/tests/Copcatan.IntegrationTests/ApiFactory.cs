using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Copcatan.IntegrationTests;

public sealed class ApiFactory(string connectionString, int maxRetryCount = 0) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Copcatan", connectionString);
        // Test çıktısını sade tutar; beklenen DB hataları Error düzeyinde yine görünür.
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("Database:MaxRetryCount", maxRetryCount.ToString(CultureInfo.InvariantCulture));
    }
}
