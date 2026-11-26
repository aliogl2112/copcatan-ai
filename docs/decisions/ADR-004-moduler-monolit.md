# ADR-004: Durumsuz modüler monolit (Clean Architecture)
Tarih: 2026-11-26 | Durum: Kabul (PRODUCT_PROMPT §5)

**Bağlam:** Hedef 1M MAU, pikte ~150 analiz/sn; ekip küçük, mikroservis işletim maliyeti erken.
**Karar:** Tek dağıtılabilir ASP.NET Core API, modüller: Identity, Subscriptions, Suggestions, Usage, Consent. Her modül kendi Domain/Application/Infrastructure katmanına sahip, modüller arası çağrı yalnızca açık arayüz veya olay (Outbox) ile; başka modülün tablosuna doğrudan erişim yok. Durum Redis/MSSQL'de, API durumsuz ve yatay ölçeklenir. Sıcak modül (Suggestions) gerekirse ayrı servise çıkarılır. Ortak derleme ayarları `backend/Directory.Build.props`, paket sürümleri `Directory.Packages.props` (merkezi), çözüm `Copcatan.slnx`. Proje yapısı F1'de kurulur.
**Alternatif:** Mikroservisler (erken karmaşıklık); katmansız tek proje (modül sınırları bulanıklaşır).
