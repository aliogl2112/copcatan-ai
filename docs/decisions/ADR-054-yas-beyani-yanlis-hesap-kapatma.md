# ADR-054: Yaş beyanı yanlış çıkan hesabın kapatılması
Tarih: 2026-11-28 | Durum: Kabul (§4.6)

**Bağlam:** §4.6 "beyanı yanlış çıkan hesap kapatılır" diyor; elle kapatma yolu yoktu. Silme talebi tek başına yeni hesapla geri dönüşü engellemez.
**Karar:** Yalnızca sunucu yöneticisinde komut: `dotnet Copcatan.Api.dll account-close-underage <userId>` (`UnderageAccountClosure`). Google hesabının ve kullanıcının tüm cihazlarının blind index'i `AgeGateLocks` tablosuna yazılır, silme talebi işaretlenir, refresh token'lar iptal edilir, PII'siz `identity.account.closed_underage` denetim kaydı düşülür. Kalıcı silme normal işle (ADR-047) yapılır; yaş kilitleri kimliksiz kalır (reşit olmayanı koruma). Sonrasında aynı Google hesabı veya cihazla giriş `403 age_restricted` alır.
**Alternatif:** API'de yönetici ucu (yönetici kimliği ve yetki yüzeyi yok, saldırı yüzeyi büyür); yalnızca silme (yeni hesapla geri dönülür). Karar kim, hangi kanıtla verir: destek süreci ve hukukçu (açık iş).
