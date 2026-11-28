# ADR-059: Üretimde eksik ücretli ayar açılışı durdurur

**Tarih:** 2026-11-28 | **Durum:** Kabul

**Bağlam:** Ücretli/dış hizmet işleri (Anthropic, Azure, Play Console, RTDN, anahtarlar, pinler) en sona bırakıldı. Eksik ayarla üretimin sessizce yanlış çalışması (ör. RTDN kimliği yoksa her iade push'u reddedilir, Google client ID yoksa giriş hep başarısız) riskliydi.

**Karar:** Backend: mevcut `ValidateOnStart` doğrulamalarına `GoogleAuth:ClientIds` (Development/Testing dışı) ve `Credits:Rtdn:Audience` + `ServiceAccountEmail` (yalnızca Production) eklendi. Servis kayıtları `Hosting/ApiServices.cs`'e taşındı; `ProductionConfigurationTests` Production'da eksik her anahtarın mesajda adlandığını, tam ayarla ve Development/Testing'de geçtiğini doğrular. Mobil: `plugins/releaseConfig.js`, `COPCATAN_RELEASE=1` ile zorunlu `EXPO_PUBLIC_*` ve pinler yoksa derlemeyi durdurur. Kurulum listesi: `docs/ucretli-kurulum.md`.

**Alternatif:** Çalışma anında uyarı logu (fark edilmeyebilir); servis hesabı JSON'larını zorunlu kılmak (workload identity/ADC ile gereksiz olabilir, isteğe bağlı bırakıldı).
