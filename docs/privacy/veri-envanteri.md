# Veri envanteri ve saklama süreleri

**Durum: TASLAK.** Hukukçu onayı gerekir (KVKK/GDPR, vergi ve tüketici mevzuatı). Kaynak: kod ve ADR'ler, 2026-11-27. Kod değişince bu tablo da güncellenir.

## İşlenen ama saklanmayan veriler

| Veri | Nerede işlenir | Not |
| --- | --- | --- |
| Ekran görüntüsü (sohbet, fotoğraf, profil ekranı) | Cihaz belleği → zarf şifreli API → yapay zekâ sağlayıcısı | Diske yazılmaz, sunucuda saklanmaz, loglanmaz; istek bitince bellekten silinir (ADR-021, ADR-027). Görsel modunda kare Üret'ten önce alınıp yalnızca cihaz belleğinde panelde gösterilir; kullanıcı kırpar, yalnızca kırpılan alan gönderilir; panel kapanınca veya başarılı üretimden sonra silinir (ADR-064) |
| Karşı tarafın mesajları, fotoğrafları, profil içeriği | Yalnızca ekran görüntüsü içinde | Ayrıca çıkarılıp saklanmaz |
| Tahmini yaş aralığı | Model çıktısı | Yalnızca üslup için; saklanmaz |
| Kullanıcının ve karşı tarafın cinsiyeti (kadın/erkek, elle seçilir) | Cihazda overlay tercihleri (SharedPreferences) → zarf şifreli API → yapay zekâ sağlayıcısı | Yalnızca üslup için (ADR-062); sunucuda saklanmaz, yalnızca 15 dk'lık şifreli bağlam token'ında; loglanmaz. **Hukukçu: aydınlatma metninde belirtilmeli** |
| Ekrandan cihazda okunan metin ve görsel etiketleri (ML Kit) | Yalnızca cihaz belleği | Boş ekran kontrolü için (ADR-062); ağ yok, saklanmaz, gönderilmez |
| Sohbet özeti, konuşan sıraları, profil notları | Şifreli `context_token` / `profile_token` (15 dk) | Yalnızca istemci belleğinde; sunucuda saklanmaz (ADR-020, ADR-042) |
| Öneri metinleri | API yanıtı | Saklanmaz (bildirilen öneri hariç, aşağıda) |
| Doğum tarihi | Cihazda yaş kapısı | Saklanmaz; yalnızca 18+ onayı zamanı tutulur |

## Saklanan veriler

| Veri | Amaç | Hukuki dayanak (taslak) | Saklama | Silme |
| --- | --- | --- | --- | --- |
| Google hesap kimliği (`sub`) | Giriş, hesap eşleme | Sözleşmenin ifası | Hesap süresince | Kalıcı silmede (ADR-047) |
| E-posta (şifreli + blind index) | Hesap kurtarma, destek | Sözleşmenin ifası | Hesap süresince | Kalıcı silmede |
| 18+ onay zamanı, kullanım koşulları sürümü | Yaş ve koşul ispatı | Hukuki yükümlülük | Hesap süresince | Kalıcı silmede |
| Cihaz kaydı, refresh token özeti | Oturum güvenliği | Meşru menfaat | Hesap süresince | Kalıcı silmede |
| Dil, tema tercihleri | Uygulama ayarı | Sözleşmenin ifası | Hesap süresince | Kalıcı silmede |
| Açık rıza kayıtları (tür, metin sürümü, zaman) | Rıza ispatı | Hukuki yükümlülük | **Hukukçu belirleyecek** (zamanaşımı) | Silinmez, kalıcı silmede geri çekilmiş + kimliksiz |
| Mesaj hakkı defteri, satın alma kaydı (token özeti + şifreli token) | Bakiye, iade, mali kayıt | Sözleşme, hukuki yükümlülük | **Hukukçu belirleyecek** (vergi/tüketici) | Kalıcı silmede kimliksiz kalır |
| Hoş geldin hakkı, iade kara listesi, borç (Google hesabı ve Android ID blind index) | Kötüye kullanım önleme | Meşru menfaat | **Hukukçu belirleyecek** | Yönetici komutuyla; kalıcı silmede kalır |
| Yaş kilidi (cihaz ve Google hesabı blind index) | Reşit olmayanın tekrar denemesini engelleme | Hukuki yükümlülük / meşru menfaat | **Hukukçu belirleyecek** | Kalıcı silmede kalır |
| Kullanım sayaçları | Adil kullanım, hız sınırı | Meşru menfaat | Hesap süresince | Kalıcı silmede |
| 👍/👎 (yalnızca ton + oy) | Kalite | Meşru menfaat | Hesap süresince | Kalıcı silmede |
| Bildirilen öneri metni (şifreli) + neden | AI içerik şikâyeti incelemesi (Play politikası) | Meşru menfaat / hukuki yükümlülük | 90 gün (`Suggestions:Reports:Retention`) | Otomatik; kalıcı silmede |
| Denetim kayıtları (PII'siz: olay türü, kullanıcı GUID, zaman) | Güvenlik | Meşru menfaat | **Hukukçu belirleyecek** | Silme işi açık |

## Üçüncü taraflar ve aktarım

| Alıcı | Veri | Yer | Not |
| --- | --- | --- | --- |
| Yapay zekâ sağlayıcısı (Anthropic, Claude API) | Ekran görüntüsü, öneri isteği | Yurt dışı (ABD olabilir) | Açık rıza: `cross_border_transfer`; sağlayıcının veri saklama koşulları sözleşmeyle doğrulanmalı |
| Google (Play Billing, Play Integrity, Google ile giriş) | Satın alma, cihaz bütünlük sinyali, kimlik | Yurt dışı | Play hizmet koşulları |
| Microsoft Azure (barındırma) | Tüm sunucu verisi | AB (İsveç Orta) | ADR-046 |

## Kullanıcı hakları

KVKK md. 11 ve GDPR md. 15–21 hakları. Başvuru kanalı ve yanıt süresi (KVKK'da 30 gün) aydınlatma metninde yer alacak (veri sorumlusu bilgisi bekleniyor).

| Hak | Nasıl kullanılır | Durum |
| --- | --- | --- |
| Erişim ve taşınabilirlik (veri dışa aktarma) | Ayarlar → Gizlilik ve verilerim → Verilerimi indir. `GET /v1/me/export` tek JSON belge döner: profil, çözülmüş e-posta, tercihler, cihaz kayıtları, hak defteri ve bakiye, paket satın almaları, verilen ve geri çekilen rızalar, oylar, çözülmüş bildirim metinleri, günlük kullanım sayaçları. Belge paylaşım sayfasıyla verilir, cihazda diske yazılmaz. Kullanıcı başına saatte 3 istek, her dışa aktarma denetim kaydına yazılır (ADR-050) | Var |
| Dışa aktarılmayanlar | Token'lar ve özetleri, blind index'ler, şifreli ham bayt, ham cihaz tanımlayıcısı, yaş kilidi ve kara liste kayıtları (özetle tutulur, kötüye kullanım önleme). Ekran görüntüsü, sohbet içeriği ve öneriler saklanmadığı için dosyada da yoktur | **Hukukçu onaylamalı** |
| Rızayı geri çekme | Ayarlar → Gizlilik ve verilerim: ekran yakalama, yapay zekâ işleme ve yurt dışı aktarım rızaları ayrı ayrı geri çekilir (`DELETE /v1/me/consents/{tür}`). Geri çekince öneri uçları `403 consent_required` döner, açık baloncuk kapanır. Rıza aynı ekrandan, açıklama metni yeniden gösterilerek verilir. Geçmiş kayıtlar ispat için kalır (ADR-048) | Var |
| Düzeltme | Profilde düzenlenebilir alan yalnızca tercihlerdir (dil, tema, mesaj dili), Ayarlar'dan değişir. E-posta Google hesabından gelir; Google hesabında değişince bir sonraki girişte güncellenir | Var |
| Silme | `DELETE /v1/me` ile talep; kalıcı silme talepten en geç 30 gün içinde (varsayılan 7 gün, ADR-047). Web hesap silme sayfası: alan adı bekleniyor | Uç ve uygulama içi "Hesabımı sil" (Gizlilik ve verilerim, ADR-051) var; **web sayfası açık iş** |
| İtiraz, kısıtlama, şikâyet | Başvuru kanalı (e-posta/form) ve KVKK Kurulu'na şikâyet hakkı aydınlatma metninde | **Açık iş** (veri sorumlusu bilgisi) |
