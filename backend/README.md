# backend

.NET 10 modüler monolit (Clean Architecture, ADR-004). Modüller: Identity, Subscriptions, Suggestions, Usage, Consent.

```
src/Api                                  ASP.NET Core giriş noktası (health, Serilog, OpenTelemetry, güvenlik başlıkları)
src/BuildingBlocks/Copcatan.BuildingBlocks  modül sözleşmesi (IModule), EF Core ortak ayarları, migration çalıştırıcı
src/Modules/<M>/Copcatan.<M>.Domain          varlıklar, dış bağımlılık yok
src/Modules/<M>/Copcatan.<M>.Application     use case'ler (ilgili fazda)
src/Modules/<M>/Copcatan.<M>.Infrastructure  <M>DbContext (kendi SQL şeması), migration'lar, modül kaydı
tests/Copcatan.UnitTests                 mimari sınırlar, domain, log redaksiyonu (Docker gerekmez)
tests/Copcatan.IntegrationTests          Testcontainers SQL Server 2025: health, migration, kalıcılık
```

## Komutlar

```
dotnet build Copcatan.slnx
dotnet test --solution Copcatan.slnx            # Docker açık olmalı (entegrasyon testleri)
dotnet run --project src/Api                    # ConnectionStrings__Copcatan ortam değişkeni gerekli
dotnet run --project src/Api -- migrate         # tüm modül migration'ları (ayrı iş, ADR-009)
dotnet tool restore
dotnet ef migrations add <Ad> -p src/Modules/<M>/Copcatan.<M>.Infrastructure -s src/Api -c <M>DbContext -o Persistence/Migrations
docker build -t copcatan-api .                  # ADR-011
```

Bağlantı dizesi repoda tutulmaz: yerelde `dotnet user-secrets set ConnectionStrings:Copcatan "<...>" --project src/Api` veya ortam değişkeni.

Uç noktalar: `GET /health/live` (süreç), `GET /health/ready` (veritabanı). OpenAPI yalnızca Development'ta `/openapi/v1.json`.
Telemetri: `OTEL_EXPORTER_OTLP_ENDPOINT` tanımlıysa iz ve metrikler OTLP ile gönderilir. Loglar stdout JSON; hassas veri redaksiyonu ADR-010.
