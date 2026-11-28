# Play Console beyan metinleri

**Durum: TASLAK.** Formların başlıkları, alan adları ve karakter sınırları Play Console'daki güncel formla karşılaştırılmalı. Bu belge, kurallar hafızadan değil koddan doğrulanarak yazıldı (2026-11-28). Kaynaklar: `mobile/modules/overlay/android/src/main/AndroidManifest.xml`, `mobile/scripts/check-release-manifest.mjs`, PRODUCT_PROMPT §3, §11.

**Dikkat:** Metinler yayın sürümünü anlatır. Native tarafta zarf şifrelemeli gerçek öneri istemcisi (PROGRESS Sıradaki 5) henüz yok; "cihazda şifrelenip gönderilir" cümlesi o iş bitmeden Console'a girilmez.

## İzin envanteri (sürüm manifesti)

| İzin | Neden | Beyan formu |
| --- | --- | --- |
| `FOREGROUND_SERVICE` + `FOREGROUND_SERVICE_MEDIA_PROJECTION` | Kullanıcının başlattığı ekran okuma oturumu (`CaptureSessionService`, `foregroundServiceType="mediaProjection"`) | Ön plan hizmeti izinleri beyanı |
| `SYSTEM_ALERT_WINDOW` | Diğer uygulamaların üzerinde yüzen baloncuk ve sonuç paneli | Kısıtlı izin beyanı değil (doğrula); uygulama içeriği ve video açıklamasında anlatılır |
| `POST_NOTIFICATIONS` | Oturum bildirimi (ön plan hizmeti için zorunlu) ve bildirimden Durdur | Beyan yok |

Yok (CI'da `check:manifest` kırmızıya düşer): erişilebilirlik servisi, `QUERY_ALL_PACKAGES`, `READ_MEDIA_*`, depolama, konum, kamera, mikrofon, Bluetooth.

## 1. Ön plan hizmeti: medya yansıtma (`mediaProjection`)

**Hangi görev için kullanılıyor (TR):**
Kullanıcı ana ekranda Başlat'a basınca sistemin ekran paylaşım onayını verir ve bir ekran okuma oturumu başlar. Oturum açıkken diğer uygulamaların üzerinde bir baloncuk görünür. Kullanıcı baloncuğa dokunup paneldeki Üret düğmesine bastığında uygulama o anki ekranın tek bir görüntüsünü alır, karşı tarafa gönderebileceği üç cevap önerisi üretir ve panelde gösterir. Görüntü yalnızca Üret'e basıldığı anda alınır; sürekli kayıt, ses kaydı veya arka planda kendiliğinden yakalama yoktur. Görüntü diske yazılmaz, cihazda küçültülüp şifrelenerek gönderilir ve sunucuda saklanmaz. Oturum boyunca kalıcı bir bildirim ve sistemin ekran paylaşım göstergesi görünür; kullanıcı bildirimden veya uygulamadan istediği an Durdur'a basabilir, 15 dakika boşta kalan oturum kendiliğinden kapanır.

**Which task (EN):**
When the user taps Start on the home screen, they grant the system screen-sharing consent and a screen-reading session begins. While the session is active, a bubble appears over other apps. When the user taps the bubble and then presses Generate in the panel, the app captures a single image of the current screen, creates three reply suggestions the user can send, and shows them in the panel. An image is captured only at the moment Generate is pressed; there is no continuous recording, no audio capture and no automatic background capture. The image is never written to disk; it is downsized and encrypted on the device before upload, and it is not stored on the server. A persistent notification and the system screen-sharing indicator are visible for the whole session; the user can press Stop from the notification or the app at any time, and an idle session ends automatically after 15 minutes.

**Görev ertelenir veya kesilirse kullanıcıya etkisi (TR):**
Yakalama kullanıcının o anda baktığı ekrana bağlıdır; ertelenirse ekran değişir ve öneri yanlış içeriğe göre üretilir. Android'in medya yansıtma oturumu ön plan hizmeti olmadan sürdürülemez; hizmet kesilirse kullanıcı her öneri için yeniden sistem onayı vermek zorunda kalır.

**Impact if deferred or interrupted (EN):**
The capture depends on the screen the user is looking at right now; if deferred, the screen changes and suggestions are created for the wrong content. Android cannot keep a media projection session without a foreground service; if the service is interrupted, the user must grant system consent again for every suggestion.

**Video bağlantısı:** `docs/play/demo-video.md` senaryosuyla çekilen video (YouTube, liste dışı). **Açık iş:** video çekimi cihaz denemesinden sonra.

## 2. Diğer uygulamaların üzerinde gösterme (`SYSTEM_ALERT_WINDOW`)

**Açıklama (TR):** Yüzen baloncuk ve sonuç paneli, kullanıcının sohbet ettiği uygulamadan çıkmadan öneri alabilmesi için diğer uygulamaların üzerinde gösterilir. Baloncuk yalnızca kullanıcı Başlat'a basınca görünür ve Durdur ile kaybolur. Panel dokunuşları gizlenmiş pencerelerde reddeder (tapjacking koruması). Uygulama hiçbir mesajı kendisi göndermez; kullanıcı öneriyi kopyalar ve kendisi gönderir.

**Description (EN):** The floating bubble and result panel are shown over other apps so the user can get suggestions without leaving the app they are chatting in. The bubble appears only after the user taps Start and disappears on Stop. The panel rejects touches when obscured (tapjacking protection). The app never sends messages itself; the user copies a suggestion and sends it.

## 3. Belirgin açıklama ve rıza (prominent disclosure)

- Ekran: `mobile/src/app/capture-consent.tsx`, metin `consent.*` (tr/en JSON). Yakalama başlamadan önce tam ekran gösterilir: ne okunur, nereye gider (yapay zekâ sağlayıcısı, yurt dışı olabilir), saklanmaz, sistem göstergesi ve Durdur.
- Onay sunucuya sürümüyle üç ayrı rıza olarak yazılır (ekran yakalama, yapay zekâ ile işleme, yurt dışı aktarım; ADR-048). Rıza yoksa Başlat yakalamayı başlatmaz, öneri uçları 403 döner.
- Geri çekme: Ayarlar → Gizlilik ve verilerim (ADR-048).

## 4. Diğer Console bölümleri (kısa notlar)

| Bölüm | Taslak yanıt |
| --- | --- |
| Hedef kitle | Yalnızca 18 yaş ve üzeri. Uygulama içi yaş kapısı girişten önce; 18 altı beyan cihazda ve sunucuda kilitlenir (§4.6). Çocuklara yönelik değil |
| İçerik derecelendirme | Anket dürüst doldurulur: kullanıcılar arası doğrudan etkileşim yok (mesajı kullanıcı kendi uygulamasında gönderir), yapay zekâ ile üretilen metin var, cinsel olarak açık içerik yok (sunucu moderasyonu). Kesin sorular formdan doğrulanmalı |
| Yapay zekâ ile üretilen içerik | Her önerinin altında uygulama içi Bildir (ADR-049); bildirilen metin şifreli saklanır, 90 gün sonra silinir. Açık cinsel içerik, nefret, taciz üretilmez; karşı taraf rahatsızsa flörtöz/cüretkar öneri yok (§4.8, ADR-033) |
| Uygulama içi satın alma | Yalnızca Google Play Faturalandırma, tüketilebilir mesaj hakkı paketleri; abonelik yok. Kart bilgisi uygulamada alınmaz |
| Hesap silme | Uygulama içi: Ayarlar → Gizlilik ve verilerim → Hesabımı sil (ADR-051). Web URL'si: **açık iş** (alan adı) |
| Gizlilik politikası URL'si | **Açık iş** (alan adı, veri sorumlusu bilgisi, hukukçu) |
| Data safety | `docs/play/data-safety.md` |
| Uygulama erişimi (inceleme için) | İnceleme ekibine Google girişi gerektiği bildirilir; test hesabı ve 18+ onay adımı talimatı verilir. **Açık iş:** inceleme test hesabı |
