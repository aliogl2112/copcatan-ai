# ADR-055: Analiz isteğinde seçilen mod
Tarih: 2026-11-28 | Durum: Kabul (ADR-053'ü tamamlar)

**Bağlam:** Overlay analyze başlığında panelde seçilen modu (`mode`: image | chat | profile) gönderiyor, sunucu bu alanı yok sayıyordu. §2: seçilen mod ekranla uyuşmazsa model bunu `detected_mode` ile bildirir, arayüz moda geçmeyi önerir.
**Karar:** `AnalyzeRequestHeader.Mode`, `Wire.ParseRequestedMode` allowlist'iyle (`image|chat|profile`, büyük/küçük harf duyarlı) `AnalyzeInput.RequestedMode`'a çevrilir. Prompt'a yalnızca moda özgü sabit bir ipucu satırı girer, istemcinin ham değeri girmez. Seçim yalnızca ipucudur: `detected_mode` yine ekrandan belirlenir ve tüm kurallar (unsupported, rahatsızlık, yaş) algılanan moda göre uygulanır.
**Geriye uyum:** Eksik, boş veya bilinmeyen mod hata değildir (400 yok), seçim yok sayılır ve prompt eskisiyle aynıdır. Hak maliyeti değişmez (`ICreditPricing.AnalyzeCost`, config).
**Alternatif:** Bilinmeyen modda 400 (eski veya yeni istemciyi kırar); seçilen modu modelin üstünde zorlamak (yanlış seçimde anlamsız öneri, §2 uyuşmazlık bildirimi kaybolur).
