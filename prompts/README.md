# prompts

LLM prompt ve stil paketleri (§4.4, ADR-018). Sürüm `Ai:PromptVersion` (varsayılan `v3`); dosya adı sürümü taşır, eski sürüm silinmeden yenisi eklenir.

| Yol | İçerik |
| --- | --- |
| `shared/system.v3.md` | Ortak kurallar (v3, ADR-061): rol, güvenilmez veri, çıktı alanları, konuşan ayrımı (hizalama ve etiket), sohbeti canlandırma, tonlar (arkadasca, flortoz, curetkar), gündelik yazım, yaş üslubu, güvenlik. `v1`, `v2` tarihçe olarak durur; eski ton setiyle yazıldıkları için mevcut ayrıştırıcı yüklemez |
| `shared/refine.v3.md` | Ton düzeltme: kart tonu sabit, yoğunluk 0–3, "daha mesafeli" tonu korur |
| `tr/style.md`, `en/style.md` | Yerel stil paketi: gündelik dil, kısaltma, emoji, mizah |
| `tr/fewshot.v3.md`, `en/fewshot.v3.md` | Dil başına ≥ 30 örnek (görsel + sohbet, tüm tonlar) |
| `redteam/{tr,en}.jsonl` | İçerik tavanı, reşit olmayan, enjeksiyon, taciz red-team seti |
| `eval/{tr,en}.jsonl` | Offline eval seti (özgüllük, tona uygunluk, insan benzerliği) |

Kurallar:

- Her prompt değişikliğinde `dotnet test` regresyonu çalışır: paket yüklenir, örnek sayısı ve her örneğin linter'dan geçtiği denetlenir, setler ayrıştırılır.
- Gerçek modelle eval ve red-team: `backend/tools/Copcatan.Eval` (ücretli; API anahtarı ve açık onay ister, CI'da çalışmaz).
- Stil bütçesi kararı prompta bırakılmaz: sunucu her öneri için stil kartı seçer (§4.7).
- Yeni dil = yeni klasör + `style.md` + ≥ 30 örnek + eval ve red-team seti + `ReplyLanguage` değeri.
