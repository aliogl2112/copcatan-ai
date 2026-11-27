# ADR-021: Görsel doğrulama ve bellek politikası
Tarih: 2026-11-27 | Durum: Kabul

**Bağlam:** §8: görsel ≤ 2 MB, magic bytes, yeniden kodlama, decompression bomb kontrolü; §3/§13: ekran görüntüsü diske, DB'ye, loga yazılmaz ve bu otomatik testle kanıtlanır.
**Karar:** Sunucu görseli çözmez (decode yok); PNG/JPEG/WebP başlığından tür ve boyut okunur, kenar ≤ 4096 px ve ≤ 16 MP, aksi 415. Çözme yapılmadığı için sunucuda decoder açığı yüzeyi yok; yeniden kodlama ve küçültme istemcide (F5) yapılır, sunucuda ImageSharp (ticari lisans, ADR-008) veya SkiaSharp (native bağımlılık) eklenmez. Gövde yalnızca bellekte (Kestrel + Play Integrity bellek tamponu), işlem bitince baytlar sıfırlanır; loglarda içerik yok. Entegrasyon testi görsele benzersiz işaret gömer ve DB'nin tüm metin/ikili kolonlarında, Redis'te, geçici dizinde ve logda arar.
**Alternatif:** Sunucuda yeniden kodlama (lisans/native yük, decoder saldırı yüzeyi); görseli kuyruğa/blob'a koymak (saklamama kuralına aykırı).
