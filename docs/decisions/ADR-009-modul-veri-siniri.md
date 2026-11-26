# ADR-009: Modül başına DbContext, şema ve migration
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** ADR-004 modüller arası doğrudan tablo erişimini yasaklıyor; Suggestions ileride ayrı servise çıkabilir. Tek MSSQL veritabanı kullanılır.
**Karar:** Her modülün Infrastructure projesinde kendi `DbContext`'i ve SQL şeması (`identity`, `subscriptions`, `suggestions`, `usage`, `consent`) var; migration geçmişi de o şemadaki `__EFMigrationsHistory` tablosunda. Modüller arası FK yok, yalnızca `UserId` değeri taşınır. Ortak EF ayarları (SQL Server retry, şema, hassas veri loglamasının kapalı olması) `Copcatan.BuildingBlocks` içindeki `ModuleDbContext` ve `AddModuleDbContext`'te. Migration'lar uygulama açılışında otomatik uygulanmaz (§8: uygulama ve migration DB kullanıcıları ayrı): `dotnet run --project src/Api -- migrate` ayrı bir iş olarak, migration kullanıcısının bağlantı dizesiyle çalışır. Tasarım zamanı için her modülde `IDesignTimeDbContextFactory` (bağlantı açmaz).
**Alternatif:** Tek paylaşılan DbContext (sınırlar bulanıklaşır, servis ayırma zorlaşır); modül başına ayrı veritabanı (erken maliyet, işletim yükü).
