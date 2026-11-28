# ADR-051: Uygulama içi hesap silme
Tarih: 2026-11-28 | Durum: Kabul (F9)

**Bağlam:** Play hesap silme politikası uygulama içi yol ister; `DELETE /v1/me` (ADR-047) vardı, mobil arayüz yoktu.
**Karar:** Gizlilik ve verilerim ekranında, dışa aktarmanın altında "Hesabımı sil". İki adımlı onay: önce 30 günlük kalıcı silme ve önce verini indir bilgisi, sonra kalan hakların kullanılamayacağı, silme bitene kadar aynı Google hesabıyla girilemeyeceği (`account_deletion_pending`) ve satın alma kayıtlarının kimliksiz saklanacağı uyarısı. Yerel çıkış yalnızca sunucu `202` dönünce yapılır; hata olursa oturum açık kalır, mesaj gösterilir. Başarıda baloncuk durur, token'lar ve Google kimlik durumu, rıza ve tercih senkron bayrakları silinir, sorgu önbelleği temizlenir. Yaş onayı, dil ve tema cihaza ait olduğu için kalır. `http.ts` gövdesiz başarılı yanıtları (202) artık JSON diye ayrıştırmaz.
**Alternatif:** Ağ hatasında da yerelde çıkış (kullanıcı silindi sanır, talep sunucuya ulaşmamış olur); silme talebini geri alma (sunucuda yol yok, girişler talep süresince reddedilir; gerekirse destek üzerinden).
