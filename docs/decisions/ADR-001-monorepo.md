# ADR-001: Tek repoda monorepo
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** Mobil, backend, IaC, prompt ve dokümanlar birlikte değişiyor; API sözleşmesi (OpenAPI → TS client) iki tarafı bağlıyor.
**Karar:** Tek git reposu: `/mobile`, `/backend`, `/infra`, `/design`, `/prompts/{tr,en}`, `/docs`, `/scripts`. npm workspace kullanılmaz; kök `package.json` yalnızca git hook'ları (husky) içindir, mobil bağımlılıklar `mobile/` altında izole kalır. CI işleri `paths` filtresiyle yalnızca değişen alanda çalışır. Satır sonu `.gitattributes` ile LF'ye sabitlenir (Windows geliştirme).
**Alternatif:** Ayrı repolar (sözleşme senkronu zor); npm/pnpm workspace (Expo Metro çözümleme karmaşası, şimdilik gereksiz).
