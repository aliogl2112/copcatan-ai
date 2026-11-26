# ADR-012: Backend test stratejisi
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** §6: xUnit + Testcontainers (MSSQL). Gerçek veritabanı davranışı (şema, rowversion, datetimeoffset) bellek içi sağlayıcıyla doğrulanamaz.
**Karar:** İki proje: `Copcatan.UnitTests` (Docker gerektirmez: mimari sınır testleri yansıma ile, domain, log redaksiyonu) ve `Copcatan.IntegrationTests` (Testcontainers.MsSql, `mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04`, tüm koşu için tek konteyner; `WebApplicationFactory` ile health uçları, migration'lar, modül başına kayıt-okuma). xUnit v3, Microsoft Testing Platform ile çalışır (`global.json` `test.runner`). Mimari testleri için NetArchTest yerine `Assembly.GetReferencedAssemblies` (ek bağımlılık yok). EF InMemory/SQLite kullanılmaz.
**Alternatif:** EF InMemory (ilişkisel davranışı taklit etmez); her test sınıfına ayrı konteyner (yavaş).
