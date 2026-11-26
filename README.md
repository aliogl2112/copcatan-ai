# çöpçatan.ai

Android'e özel AI sohbet/fotoğraf cevap asistanı. Kullanıcı yüzen baloncuğa dokunur, uygulama ekranı okur, 3 cevap önerir (Mesafeli, Cüretkar, Flörtöz) ve ton düzeltme sunar. Mesajı kullanıcı gönderir.

## Yapı

| Klasör | İçerik |
| --- | --- |
| `mobile/` | Expo + React Native (New Architecture) uygulaması |
| `backend/` | .NET modüler monolit (Clean Architecture) |
| `infra/` | IaC (Azure), Docker, dağıtım |
| `design/` | Tasarım kaynakları, token'lar, görseller |
| `prompts/` | LLM prompt ve stil paketleri (`tr/`, `en/`) |
| `docs/` | Ürün tanımı, ADR'ler, sürümler, ilerleme |
| `scripts/` | Repo geneli kontrol betikleri |

## Başlarken

Gerekli araçlar ve sürümleri: [docs/versions.md](docs/versions.md).

```
npm install                 # kökte: git hook'ları (husky)
cd mobile && npm install    # mobil bağımlılıklar
```

Komutlar ve çalışma kuralları: [CLAUDE.md](CLAUDE.md). Ürün tanımı: [docs/PRODUCT_PROMPT.md](docs/PRODUCT_PROMPT.md). Kararlar: [docs/decisions/](docs/decisions/).
