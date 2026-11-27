# ADR-020: context_token
Tarih: 2026-11-27 | Durum: Kabul

**Bağlam:** §4.7, §8: ton düzeltme durumsuz; bağlam 15 dk ömürlü, şifreli ve imzalı, kullanıcı + cihaza bağlı token ile taşınır; başka hesapta veya süre dolunca reddedilir; sunucu saklamaz. F2 devir notu: `IFieldEncryptor`'dan ayrı servis.
**Karar:** `ContextTokenService`: `ct1.` + base64url(kid | iv | AES-256-GCM şifreli metin | etiket). GCM etiketi doğrulanmış şifrelemenin simetrik imzasıdır; ayrı HMAC gereksiz. AAD = etiket + kid + kullanıcı + cihaz kimliği: başka hesap/cihazda açılmaz. Ömür içeride şifreli; ton düzeltme ömrü uzatmaz (yeni token aynı bitiş). İçerik: dil, mod, platform, yaş aralığı, aşama, sinyal, ≤ 600 karakter özet, kart kademeleri (metin yok), stil izi. Anahtarlar `Suggestions:ContextToken:Keys` (32 bayt, kid ile rotasyon), kolon anahtarlarından ayrı.
**Alternatif:** JWT/JWE (gereksiz başlık yükü, algoritma karmaşası); sunucu tarafı oturum (durumsuzluk ve "saklamaz" kuralına aykırı); `IFieldEncryptor` (amaç ve rotasyon farklı).
