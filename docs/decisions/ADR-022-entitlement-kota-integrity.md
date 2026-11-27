# ADR-022: Öneri uçlarında entitlement, kota ve Play Integrity sırası
Tarih: 2026-11-27 | Durum: Kabul

**Bağlam:** §7: entitlement `Suggestions` uçlarında sunucuda; §5: adil kullanım 150 analiz/gün, dakikada 6; §4.7: ton düzeltme kotada daha düşük ağırlık; §8: Integrity Suggestions uçlarında.
**Karar:** BuildingBlocks `IEntitlementService` (Subscriptions uygular: deneme/aktif/grace/süresi bitmemiş iptal) + `Entitlements:Mode` (Production'da Enforce zorunlu; yalnızca Development'ta AllowAll, F6'ya kadar). Kota: Usage modülü, Redis UTC gün sayacı, analiz = 4 birim, ton düzeltme = 1 birim; Lua ile atomik ayır, LLM hatasında iade; Redis yoksa açık (ADR-016 ile aynı). Dakikalık sınırlar rate limit politikası (`suggest-analyze` 6/dk, `suggest-refine` 30/dk; kullanıcı + cihaz). Sıra: gövde limiti → kimlik → rate limit → Integrity → yetki → kill-switch → entitlement → zarf → kota → bulkhead → motor. Kimliksiz istek, kullanıcı isteyen uçta Google'a gitmeden 401 alır.
**Alternatif:** Kotayı DB'de `UsageCounters` ile tutmak (her istekte yazma; kullanım agregasyonu Outbox ile sonra); entitlement'ı JWT claim'i yapmak (iptal/iadede gecikme).
