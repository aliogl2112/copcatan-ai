# ADR-039: Profil analizi (çoklu ekran) ve maliyet
Tarih: 2026-11-27 | Durum: Kabul (uygulama F6.3)

**Bağlam:** Nadiren hikâye atan birine ilk DM için profil (biyografi, gönderiler, repostlar, öne çıkarılanlar) okunmalı. Erişilebilirlik/kazıma yasak; tek ekran profili kapsamaz.
**Karar:** Kullanıcı "Ekran ekle" ile en fazla `Profile:MaxScreens` (6) kare toplar; kareler yalnızca native bellekte, Üret'te tek zarf isteğinde (görsel başına ≤ 400 KB) gider. Tahmini maliyet (görsel ≈ 1.000 token/kare, sistem+örnek ≈ 7,5 bin token önbellekte, çıktı ≈ 1.200 token, 1 $ ≈ 43 TL varsayımı): 6 kare Opus 5.5 ≈ 0,05 $ (≈ 2,1 TL), Sonnet 5.5 ≈ 0,025 $ (≈ 1,1 TL), Haiku 5.5 ≈ 0,0013 $ (≈ 0,06 TL); tek ekranlı analizin ≈ 1,5–2 katı. Varsayılan 2 hak (config). Gerçek token ölçümü F6.3'te eval ile yapılır.
**Alternatif:** Uygulamanın kendisi kaydırıp toplaması (erişilebilirlik gerekir, yasak); tek ekran (bağlam yetersiz); her ekran için ayrı model çağrısı (pahalı, bağlam bölünür).
