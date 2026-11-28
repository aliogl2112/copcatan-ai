# ADR-049: "Bildir" (AI içerik şikâyeti) ve 👍/👎
Tarih: 2026-11-27 | Durum: Kabul (F9)

**Bağlam:** Play AI-generated content politikası uygulama içi bildirim ister (§4.5, §11). §8 öneri metinlerinin saklanmamasını ister; bildirimin incelenebilmesi için ise metin gerekir.
**Karar:** `POST /v1/suggestions/feedback` {tone, helpful}: yalnızca ton ve oy (mevcut `Feedback` tablosu). `POST /v1/suggestions/reports` {tone, text ≤ 500, reason: sexual|harassment|hate|minor|self_harm|other}: yalnızca kullanıcının bildirdiği öneri metni kolon şifrelemesiyle (AES-256-GCM, amaç `suggestions.report_text`) ve prompt sürümüyle saklanır; ekran görüntüsü, bağlam token'ı ve karşı tarafın mesajı alınmaz. Saklama `Suggestions:Reports:Retention` (90 gün), arka plan işi siler; kalıcı hesap silmede de silinir. İnceleme arayüzü ve moderasyon akışı F9 sonrası (yönetici komutu).
**Alternatif:** Metni hiç saklamamak (bildirim incelenemez, politika amacı karşılanmaz); bağlamı da saklamak (§8'e aykırı, ekran içeriği).
