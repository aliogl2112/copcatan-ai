# ADR-065: Kısa ve doğal öneriler

**Bağlam:** Cihaz denemesinde (2026-12-15) hikaye fotoğrafına üretilen öneriler uzun, arka plan eşyalarına (sandalye, şemsiye, karo) takılan, "X mı yoksa Y mi" kalıplı ve ☀️/haha eklentili çıktı; karşı taraf yapay zekâ yazdığını anlar, cevap gelmez.
**Karar:** Prompt v3 "Quality": ilk bakıştaki ana, mekanın bütününe veya öne çıkan tek şeye tepki; arka plan eşyası sayılmaz; çoğu öneri 2-10 kelime, tek düşünce, ya-ya da sorusu yok. Stil kartı uzunlukları 70/115/140 → 40/65/90 karakter; linter kart sınırını 20 karakter aşanı yeniden yazdırır, sert sınır 110. Emoji isteme olasılığı 0.75 → 0.25, gülme 0.5 → 0.25. TR/EN tüm görsel örnekleri kısaltıldı, uzun sohbet örnekleri kesildi, teras örneği (tr-img-22, en-img-18) ve eval tr-ev-39 eklendi.
**Alternatif:** Yalnızca prompta "kısa yaz" eklemek (örnekler uzun kaldıkça model taklit ediyor); modeli değiştirmek (sorun prompt ve örneklerde).
