# ADR-011: API konteyner imajı
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** §5 Docker + Azure Container Apps/AKS; Trivy yapılandırma taraması CI'da.
**Karar:** `backend/Dockerfile` çok aşamalı: `mcr.microsoft.com/dotnet/sdk:10.0.404-noble` ile kilitli geri yükleme + publish, çalışma imajı `aspnet:10.0.15-noble-chiseled-extra` (kabuksuz, paket yöneticisiz, root olmayan `$APP_UID`; `-extra` ICU + tzdata içerir çünkü Microsoft.Data.SqlClient invariant globalization modunda bağlantı açmaz). İki imaj da etiket + `sha256` digest ile sabit; Dependabot `docker` ekosistemi günceller. Port 8080. Konteyner HEALTHCHECK yok (chiseled'da curl yok); orkestratör `/health/live` ve `/health/ready` problarını kullanır. CI imajı derler.
**Alternatif:** Tam `aspnet:10.0` imajı (daha büyük saldırı yüzeyi); native AOT (EF Core ve Serilog yapılandırma okumasında kısıtlar).
