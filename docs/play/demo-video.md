# Demo video senaryosu (ön plan hizmeti beyanı)

**Durum: TASLAK.** Çekim, cihaz denemesi ve gerçek öneri istemcisi bittikten sonra yapılır (`docs/play/izin-beyanlari.md`). Video YouTube'a liste dışı yüklenir, bağlantısı Console'daki ön plan hizmeti beyanına girilir.

## Çekim kuralları

- Gerçek cihaz veya emülatör, sürüm adayı (release AAB'den kurulmuş) uygulama. Ekran kaydı sistem kaydedicisiyle, ses yok, gerekirse altyazı.
- Uzunluk 60–90 saniye. Kesintisiz tek akış tercih edilir; kesme varsa altyazıyla belirtilir.
- **Gerçek kişi verisi yok.** Sohbet ve profil için kendi kurduğumuz test hesapları veya izinli, uydurma içerik kullanılır. Gerçek sosyal uygulama markası, logosu veya başka kullanıcının adı ve fotoğrafı görünmez. Gerekirse test amaçlı, markasız bir sohbet uygulaması ya da aynı cihazda iki test hesabı kullanılır.
- Yaş kapısında 18+ doğum tarihi girilir. Google girişi inceleme test hesabıyla yapılır. Bildirim çubuğu ve sistem ekran paylaşım göstergesi kadrajda görünür kalır.
- Dil: Türkçe çekim + İngilizce altyazı (veya iki ayrı video, doğrula).

## Sahneler

| # | Süre | Ekranda | Altyazı (TR / EN) |
| --- | --- | --- | --- |
| 1 | 0:00–0:08 | Uygulama açılır, ana ekran: durum kapalı, kalan mesaj hakkı, Başlat | Kullanıcı ekran okumayı kendisi başlatır. / The user starts screen reading themselves. |
| 2 | 0:08–0:20 | Başlat → tam ekran "Ekran okuma hakkında" açıklaması (ne okunur, nereye gider, saklanmaz) → "Anladım, kabul ediyorum" | Yakalamadan önce açık bilgilendirme ve rıza. / Prominent disclosure and consent before any capture. |
| 3 | 0:20–0:30 | Overlay izni ve bildirim izni (ilk kez ise), sonra sistemin ekran paylaşım onayı → kabul | Android'in ekran paylaşım onayı. / Android's system screen-sharing consent. |
| 4 | 0:30–0:36 | Bildirim çubuğu aşağı çekilir: kalıcı oturum bildirimi ve Durdur; durum çubuğunda paylaşım göstergesi | Oturum boyunca bildirim ve gösterge görünür. / A notification and indicator are visible for the whole session. |
| 5 | 0:36–0:46 | Test sohbet uygulamasına geçilir, yüzen baloncuk görünür. Baloncuğa dokunulur, seçenek paneli açılır (mod Sohbet, hedef Genel, amaç Cevap ver) | Baloncuğa dokunmak yalnızca paneli açar; henüz ekran okunmaz. / Tapping the bubble only opens the panel; nothing is captured yet. |
| 6 | 0:46–0:58 | Üret'e basılır: panel ve baloncuk bir an gizlenir, Skeleton, ardından 3 kart (Mesafeli, Cüretkar, Flörtöz) | Tek görüntü yalnızca Üret'e basınca alınır, saklanmaz. / A single image is captured only when Generate is pressed and is not stored. |
| 7 | 0:58–1:08 | Bir kart Kopyala ile kopyalanır, panel kapatılır, kullanıcı mesajı sohbet uygulamasına kendisi yapıştırıp gönderir | Uygulama mesaj göndermez; kullanıcı gönderir. / The app never sends messages; the user does. |
| 8 | 1:08–1:18 | Bildirimden Durdur'a basılır: baloncuk kaybolur, bildirim ve paylaşım göstergesi kalkar; ana ekranda durum kapalı | Kullanıcı oturumu istediği an bitirir; boşta 15 dk sonra kendiliğinden biter. / The user can stop at any time; idle sessions end after 15 minutes. |

## Çekim öncesi kontrol listesi

- [ ] Release AAB, `check:manifest` temiz (erişilebilirlik servisi ve yasak izin yok).
- [ ] Gerçek öneri istemcisi ve zarf şifreleme devrede (PROGRESS Sıradaki 5).
- [ ] Test hesabının yeterli mesaj hakkı var; çekimde mağaza ekranı çıkmaz.
- [ ] Ekranda gerçek kişi, marka veya kişisel bildirim yok (Rahatsız Etmeyin açık).
- [ ] Açık ve koyu temadan biri seçildi; altyazı okunur.
