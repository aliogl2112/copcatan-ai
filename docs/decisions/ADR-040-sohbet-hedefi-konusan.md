# ADR-040: Sohbet hedefi, konuşan ayrımı ve yönlendirme
Tarih: 2026-11-27 | Durum: Kabul (uygulama F6.2)

**Bağlam:** Kullanıcı bazen genel sohbete, bazen belirli bir mesaja cevap ister; karşı taraf peş peşe mesaj atabilir; arkadaşça sohbeti flörtöze çevirmek isteyebilir. Uygulama mesajları kimin attığını doğru ayırmalı.
**Karar:** Panel önce seçenekleri açar, ekran yalnızca Üret'te okunur (hak da o zaman). Hedef: `last_other_turn` (karşı tarafın son kesintisiz mesaj grubu) veya `selected_message` (donmuş kare overlay'de native gösterilir, yalnızca normalize dokunma konumu gönderilir). Model `turns[].speaker` ve `speaker_confidence` döndürür (sağ/renkli balon = kullanıcı, sol/avatarlı = karşı taraf); düşük güvende panel kullanıcıya sorar, düzeltme `context_token` ile yeniden üretilir. Amaç `goal`: reply | steer_flirty | steer_bold | revive; kademeli, §4.6 tavanı ve §4.8 sinyali önce gelir, karar sunucuda.
**Alternatif:** Erişilebilirlik ile mesaj ağacını okumak (yasak); kullanıcıdan mesaj metnini yapıştırmasını istemek (sürtünme); her mesaj için otomatik üretim (kullanıcı istemiyor, hak tüketir).
