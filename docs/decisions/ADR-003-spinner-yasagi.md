# ADR-003: Spinner yasağının otomatik denetimi
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** Kural: API beklerken her zaman `Skeleton`; `ActivityIndicator`, `ProgressBar`, `CircularProgressIndicator` yasak. İnsan incelemesine bırakılırsa kaçar.
**Karar:** İki katman. (1) `mobile/eslint.config.js`: `no-restricted-imports` (react-native `ActivityIndicator`, `ProgressBarAndroid`; `*ActivityIndicator*`/`ProgressBar*` yolları) ve `no-restricted-syntax` (JSX etiketi ve `RN.ActivityIndicator` üye erişimi) hata verir; `mobile/__tests__/spinner-lint.test.ts` kuralı doğrular. (2) `scripts/check-forbidden.mjs`: ESLint'in görmediği Kotlin/Java/XML dahil tüm mobil kaynakta aynı adları ve tüm repoda `AccessibilityService` kullanımını metin olarak tarar; pre-commit ve CI'da çalışır. Kuralı tanımlayan dosyalar allowlist'te.
**Alternatif:** Özel ESLint eklentisi (bakım yükü, aynı sonuç); yalnızca kod incelemesi (güvenilmez).
