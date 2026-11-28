# Sen yokken yapılanlar (2026-11-28)

Ücretli iş yapılmadı (gerçek model, Azure). F7'ye başlanmadı (onayın gerekiyor).

1. **F9 (PR #17):** Hesabımı sil, Play beyan metinleri, demo video senaryosu ve mağaza metinleri (`docs/play/`). F8 dalı F9'a birleştirildi, PROGRESS çakışması çözüldü, eski kayıtlar `docs/progress-archive/` altına taşındı.
2. **F8 (PR #16):** Ücretsiz kısım bitti, CI yeşil. Kalanlar staging, alan adı veya ücret istiyor.
3. **Gerçek öneri istemcisi (PR #18, ADR-053):** Overlay artık gerçek API'yi şifreli çağırabiliyor. Release'te imza anahtarı yoksa öneri üretilmiyor; debug'da varsayılan kaynak hâlâ önizleme.
4. **Yaş beyanı yanlış hesap kapatma (PR #18 içinde, ADR-054):** Sunucu yöneticisi komutu `account-close-underage <userId>`.

**Senden beklenen:**
- **Repo public yapıldı, CI yeşil:** a1dc0ae'deki Actions engeli kalktı; PR #19 CI ve Güvenlik yeşil.
- **Merge:** #16 → #17 → #18 sırasıyla. Otomatik mod merge'e izin vermedi.
- **#18'in tabanı:** #17 merge edilince main'e çevir.
- **Cihazda deneme:** `.env` içine `EXPO_PUBLIC_SUGGESTION_SOURCE=remote`. Yerel sunucu gerçek modele giderse ücretli olur.

## Analyze mode ve kimlikli ZAP (2026-11-28)

1. Analyze `mode` alanı backend'de prompt ipucu olarak kullanılıyor (ADR-055); image, chat, profile dışındaki değerler yok sayılır.
2. Kimlikli ZAP taraması eklendi (ADR-056). Actions'ta ilk koşu yeşil (PR #19).
3. PR #16, #17, #18 main'e merge edildi.
4. F7'ye başlanmadı (onayın bekleniyor).
5. Outbox (ADR-057): RTDN artık kaydedilince 204 döner; yeniden denemeyi outbox yapar.
6. Emülatör denemesi raporu: `docs/cihaz-denemesi-2026-11-28.md`.
7. Play Age Signals kullanıcı kararıyla atlandı.
8. Kimlikli ZAP gerçek açık buldu (bozuk gövdeye 500), düzeltildi (ADR-058).

## Ücretsiz tamamlama (2026-11-28)

1. PR #19 main'e merge edildi.
2. Ücretli kurulum listesi: `docs/ucretli-kurulum.md`.
3. Önizleme etiket hatası düzeltildi (56e9735).
4. Girişli cihaz denemesi için worktree'ye `mobile/.env` kopyalanmalı.
