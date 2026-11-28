# Google Play Data Safety formu taslağı

**Durum: TASLAK.** Play Console'daki güncel soru listesiyle karşılaştırılıp doğrulanmalı; hukukçu onayı. Kaynak: `docs/privacy/veri-envanteri.md`, 2026-11-28.

## Genel

| Soru | Yanıt (taslak) |
| --- | --- |
| Veri toplanıyor veya paylaşılıyor mu? | Evet |
| Aktarım sırasında şifreleniyor mu? | Evet (TLS; ekran görüntüsü ve öneriler ayrıca uygulama katmanında şifreli) |
| Kullanıcı verinin silinmesini isteyebiliyor mu? | Evet (uygulama içi: Ayarlar → Gizlilik ve verilerim → Hesabımı sil; web URL'si henüz yok, yayından önce şart) |
| Bağımsız güvenlik incelemesi | Hayır (MASA değerlendirmesi yapılmadı) |

## Veri türleri

| Kategori / tür | Toplanır | Paylaşılır | Geçici işlenir mi | Zorunlu mu | Amaçlar |
| --- | --- | --- | --- | --- | --- |
| Kişisel bilgi → E-posta adresi | Evet | Hayır | Hayır | Zorunlu (Google ile giriş) | Hesap yönetimi |
| Kişisel bilgi → Kullanıcı kimlikleri (Google hesap kimliği) | Evet | Hayır | Hayır | Zorunlu | Hesap yönetimi, dolandırıcılık önleme |
| Fotoğraflar ve videolar → Fotoğraflar (ekran görüntüsü) | Evet | Evet (yapay zekâ sağlayıcısı, hizmet sağlayıcı olarak) | **Evet** (saklanmaz) | Zorunlu (uygulamanın işlevi) | Uygulama işlevi |
| Mesajlar → Diğer uygulama içi mesajlar (ekranda görünen sohbet) | Evet | Evet (yapay zekâ sağlayıcısı) | **Evet** | Zorunlu | Uygulama işlevi |
| Uygulama etkinliği → Uygulama etkileşimleri (oy, kullanım sayaçları) | Evet | Hayır | Hayır | Zorunlu | Analitik, dolandırıcılık önleme |
| Uygulama etkinliği → Kullanıcı tarafından oluşturulan diğer içerik (bildirilen öneri metni) | Evet | Hayır | Hayır | İsteğe bağlı | Güvenlik, uyumluluk |
| Finansal bilgi → Satın alma geçmişi | Evet | Hayır | Hayır | Zorunlu (satın alanlar için) | Uygulama işlevi, dolandırıcılık önleme |
| Cihaz veya diğer kimlikler → Android ID (yalnızca HMAC özeti) | Evet | Hayır | Hayır | Zorunlu | Dolandırıcılık önleme, güvenlik ve uyumluluk |

Not: Paylaşım tanımında hizmet sağlayıcılara (işleyen) aktarım "paylaşım" sayılmayabilir; Play tanımına göre doğrulanmalı. Kart bilgisi uygulamada hiç alınmaz (ödeme Google Play).

## Kullanıcı hakları (formda ve politikada tutarlı anlatılacak)

- Silme: Play "hesap silme" şartı için hem uygulama içi yol hem web URL'si gerekir. Uç `DELETE /v1/me` hazır, kalıcı silme 30 gün içinde (ADR-047). Uygulama içi yol: Ayarlar → Gizlilik ve verilerim → Hesabımı sil, iki adımlı onay (ADR-051). Web sayfası **açık iş**.
- Veri dışa aktarma: Ayarlar → Gizlilik ve verilerim → Verilerimi indir. Saklanan verinin JSON kopyası paylaşım sayfasıyla verilir (ADR-050). Data Safety formunda ayrı bir soru değildir; gizlilik politikasında anlatılır.
- Rızayı geri çekme: aynı ekranda üç rıza ayrı ayrı geri çekilir, sonra öneri üretilmez (ADR-048). Ekran yakalama için verilen "prominent disclosure" rızası da buradan geri alınır.
- Kısmi silme: bildirilen öneri metinleri 90 gün sonra kendiliğinden silinir (ADR-049); tek tek silme yolu yok.

## Hazırlanacak bağlantılar

- Gizlilik politikası (TR/EN, canlı URL): **açık iş**, alan adı gerekli.
- Hesap silme web sayfası: **açık iş**, alan adı gerekli.
