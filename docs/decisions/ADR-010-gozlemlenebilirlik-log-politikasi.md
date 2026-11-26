# ADR-010: Gözlemlenebilirlik ve log politikası
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** §5: OpenTelemetry + Serilog; görsel, öneri metni ve PII loglanmaz.
**Karar:** Serilog stdout'a sıkıştırılmış JSON yazar (Container Apps/Log Analytics toplar). `SensitiveDataRedactor` enricher'ı her olayda, iç içe yapılar dahil, hassas adlı özellikleri (e-posta, görsel, öneri/prompt, token, parola, yetki başlığı vb.) ve değer kalıplarını (e-posta, JWT, `data:image`, uzun base64) `[REDACTED]` yapar. İstek logu yalnızca yöntem, yol (sorgu dizesi yok), durum ve süre içerir; gövde ve başlık loglanmaz, health uçları Verbose. EF Core `EnableSensitiveDataLogging` hiç açılmaz, komut logu Warning. OpenTelemetry iz ve metrikleri (ASP.NET Core, HttpClient, runtime) `OTEL_EXPORTER_OTLP_ENDPOINT` varsa OTLP ile gönderilir; URL sorgu dizesi redaksiyonu varsayılan açık kalır.
**Alternatif:** Serilog.Sinks.OpenTelemetry ile logları da OTLP'ye göndermek (ek bağımlılık, stdout toplama yeterli); Application Insights SDK (sağlayıcıya kilit).
