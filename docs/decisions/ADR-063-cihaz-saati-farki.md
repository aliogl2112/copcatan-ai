# ADR-063: Cihaz saati farkı düzeltmesi

**Bağlam:** Zarf zaman damgası sunucuda ±5 dk kayma ile denetlenir (yeniden oynatma koruması). Saatini elle kaydıran cihaz (ör. KKTC'de saat dilimi İstanbul bırakılıp saat 1 saat geri alınmış) her üretimde `envelope_stale` 400 alıyordu.
**Karar:** `GET /v1/suggestions/envelope-key` yanıtına imzasız `server_time` (Unix ms) eklendi. İstemci anahtarı alırken farkı (sunucu saati - istek ortası cihaz saati) hesaplar, zarf `ts` ve anahtar süresi denetiminde düzeltilmiş saati kullanır. `envelope_stale` alınca anahtar ve fark tazelenip bir kez yeniden denenir (mevcut akış). Sunucudaki kayma denetimi değişmedi; değer TLS ve sertifika pini arkasında gelir, imzasız olması güvenliği azaltmaz (saldırgan yalnızca kendi isteğini reddettirebilir).
**Alternatif:** Kullanıcıya "otomatik saati aç" uyarısı (kullanıcıyı uğraştırır); kayma süresini büyütmek (yeniden oynatma penceresini açar); HTTP `Date` başlığı (taşıma katmanı başlıkları dönmüyor).
