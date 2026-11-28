# Sen yokken yapılanlar (2026-11-28)

Ücretli iş yapılmadı (gerçek model, Azure). F7'ye başlanmadı (onayın gerekiyor).

1. **F9 (PR #17):** Hesabımı sil, Play beyan metinleri, demo video senaryosu ve mağaza metinleri (`docs/play/`). F8 dalı F9'a birleştirildi, PROGRESS çakışması çözüldü, eski kayıtlar `docs/progress-archive/` altına taşındı.
2. **F8 (PR #16):** Ücretsiz kısım bitti, CI yeşil. Kalanlar staging, alan adı veya ücret istiyor.
3. **Gerçek öneri istemcisi (PR #18, ADR-053):** Overlay artık gerçek API'yi şifreli çağırabiliyor. Release'te imza anahtarı yoksa öneri üretilmiyor; debug'da varsayılan kaynak hâlâ önizleme.
4. **Yaş beyanı yanlış hesap kapatma (PR #18 içinde, ADR-054):** Sunucu yöneticisi komutu `account-close-underage <userId>`.

**Senden beklenen:**
- **GitHub Actions durdu:** a1dc0ae'deki işler başlatılmadı. GitHub ödemenin başarısız olduğunu veya harcama limitinin dolduğunu söylüyor (Settings → Billing & plans). Bu commit yalnızca yerelde test edildi; c388523'e kadar CI ve Güvenlik yeşil.
- **Merge:** #16 → #17 → #18 sırasıyla. Otomatik mod merge'e izin vermedi.
- **#18'in tabanı:** #17 merge edilince main'e çevir.
- **Cihazda deneme:** `.env` içine `EXPO_PUBLIC_SUGGESTION_SOURCE=remote`. Yerel sunucu gerçek modele giderse ücretli olur.
