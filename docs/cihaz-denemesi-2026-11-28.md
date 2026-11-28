# Cihaz denemesi 2026-11-28 (emülatör, debug, ücretsiz önizleme kaynağı)
AVD `Medium_Phone_API_37.0` (Android 17), `npm run android`, backend kapalı. Önceki kurulumdan kalan oturumla ana ekrana girildi; yaş kapısı için uygulama verisi sonra temizlendi (`pm clear`).

| Madde | Sonuç | Not |
|---|---|---|
| Yaş kapısı ekranı (gün/ay/yıl) | Geçti | 2010 doğumlu → "Bu uygulama kullanılamıyor", tekrar deneme kapalı; 1995 → giriş ekranı |
| Google girişi | Denenemedi | `EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID` yok; hesap/koşul onayı girilmedi |
| Overlay izni + ekran paylaşımı + baloncuk | Geçti | İzin önceki kurulumdan vardı; MediaProjection diyaloğu ve baloncuk çıktı |
| Panel: mod (Sohbet/Görsel/Profil), hedef (Genel/Belirli), amaç çipleri + ipucu | Geçti | Son mod hatırlanıyor |
| Elle yaş alanı + bilgi ikonu, 18 altı reddi | Geçti | 16 → "18 ile 99 arasında bir yaş gir." |
| Donmuş karede mesaj seçimi | Geçti | Kare baloncuk/panel olmadan; dokunulan mesajla öneri geldi |
| "Son mesaj karşı taraftan mı?" | Geçti | Evet → soru kapanıyor (önizlemede her 2. analizde). "Hayır" yalnızca birim testiyle |
| Önizleme uyarısı, 3 ton, ton düğmeleri (Daha flörtöz) | Geçti | Kart metni değişti |
| Profil: Ekran ekle (1→2) + Üret | Geçti | "Profilde az kişisel içerik" uyarısı geldi |
| Spinner yok, beklerken Skeleton | Geçti | Profil Üret'te iskelet kartlar |
| Bildirimden Durdur | Geçti | Baloncuk ve kayıt göstergesi kalktı, durum "Baloncuk kapalı" |
| Açık/koyu tema (uygulama + panel) | Geçti | Ayarlar > Açık; panel de açık temaya geçti |
| FLAG_SECURE mesajı | Denenemedi | Güvenli pencere için Chrome gizli sekme gerekiyor; Chrome ilk açılışı Hizmet Şartları onayı istiyor |
| 402 → mağaza | Denenemedi | Bakiye köprüsü backend'den gelir, backend kapalı |

## Bulgular
- **Düzeltildi:** `Button` (`mobile/src/components/Button.tsx`) `pending` true→false sonrası Android içerik açıklaması "meşgul" olarak takılı kalıyordu (Başlat/Durdur TalkBack'te "meşgul" okunur). `accessibilityLabel` açıkça verildi; lint/typecheck/test geçti. Cihazda yeniden doğrulanmadı (oturum gerekir).
- Debug derlemede açılışta "Yakındaki cihazlar" izni soruluyor: RN dev support'un `ACCESS_LOCAL_NETWORK` izni (yalnızca debug manifest, Android 17). Reddedilirse Metro paketi yüklenmez. Release'i etkilemez.
- Not: panel sonuç gelince yeniden boyutlanıyor; otomasyonda (Maestro) koordinat yerine metinle dokunulmalı.
- Önizlemede "Daha flörtöz" sonrası kart etiketi "Mesafeli" kalıyor ve metin flörtöz havuzundan geliyor; gerçek uçta etiketin nasıl davrandığı kontrol edilmedi.
