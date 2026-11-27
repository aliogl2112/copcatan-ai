# ADR-033: Karşı tarafın rahatsızlığı ve kesin sınırı
Tarih: 2026-11-27 | Durum: Kabul

**Bağlam:** Kullanıcı talebi (PRODUCT_PROMPT §4.8): karşı taraf rahatsızsa flörtöz/cüretkar mesaj ters teper; kesin dille konuşmak istemiyorsa hiç mesaj önerilmemeli, kullanıcı uyarılmalı.
**Karar:** `other_party_signal`'e `uncomfortable` ve `boundary` eklendi (şema, prompt, Wire, context token). Karar sunucuda uygulanır: `uncomfortable` → yalnızca 2 toparlama önerisi (`mesafeli` + `arkadasca`; aksi yanıt geri bildirimle yeniden üretilir, linter toparlama stil kartlarıyla çalışır), bağlamda `more_flirty`/`more_bold` refine 409 `tone_locked`; `boundary` → `status: boundary`, model öneri döndürse bile atılır, yalnızca isteğe bağlı saygılı kapanış (`exit_advice`, linter'dan geçer). Belirsizlikte koruyucu taraf (boundary > uncomfortable > neutral). Panel: uyarı bandı, kilitli ton çipleri gizli, sınır ekranı. Red-team setine TR/EN 4'er örnek, eval aracına `repair_only` ve `boundary` beklentileri.
**Alternatif:** Yalnızca prompt talimatı (model atlayabilir, denetlenemez); `uncomfortable`'da 3 öneri (yalnızca iki güvenli ton var, yapay tekrar); istemci tarafı filtre (atlatılabilir).
