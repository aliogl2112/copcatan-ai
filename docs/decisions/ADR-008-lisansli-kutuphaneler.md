# ADR-008: Ticari lisansa geçen kütüphaneler kullanılmaz
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** PRODUCT_PROMPT §6 lisans doğrulaması istiyor. NuGet paket içi lisans dosyaları 2026-11-26'da okundu: MediatR 15.0.0 ve AutoMapper 17.0.0 (Lucky Penny Software) RPL-1.5 veya ücretli ticari lisans; MassTransit 9.3.0 "Commercial Software License Agreement" (massient.com/license); FluentAssertions 8.11.0 Xceed "Community License (Non-Commercial Use)". RPL-1.5 kapalı kaynak ticari ürün için kaynak açmayı şart koşar.
**Karar:** Dördü de kullanılmaz. Yerine: (1) mediator yok, uç noktalar Application katmanındaki açık handler/servis sınıflarını DI ile çağırır; (2) eşleme elle (statik `ToDto` metotları); (3) kuyruk/Outbox ihtiyacı doğduğunda (abonelik RTDN fazı) Azure Service Bus SDK (MIT) + EF Core Outbox tablosu ile yazılır, ayrı ADR; (4) testlerde xUnit `Assert`.
**Alternatif:** Ticari lisans satın almak (maliyet + kilit); MassTransit 8.x (Apache-2.0, ama bakım sonu yaklaşıyor); Wolverine (MIT, ama büyük çerçeve bağımlılığı).
