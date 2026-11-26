# ADR-006: Git hook'ları ile commit öncesi kalite kapısı
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** Kural: lint, typecheck, test ve gitleaks temiz olmadan commit yok; mesajlar Conventional Commits.
**Karar:** Kök `package.json` yalnızca husky (9.1.7, sabit) içerir; `npm install` kökte `prepare` ile `core.hooksPath=.husky/_` ayarlar. `pre-commit`: `gitleaks git --staged` (yoksa commit reddedilir), `scripts/check-forbidden.mjs`, değişen alana göre `scripts` testleri, mobilde lint+typecheck+jest, backend'de build+test. `commit-msg`: bağımlılıksız regex (`feat|fix|chore|test|docs|refactor`, isteğe bağlı kapsam). CI aynı kontrolleri tekrarlar; hook atlanırsa (`--no-verify`) CI yakalar. Yapılandırma `.gitleaks.toml` (varsayılan kurallar, allowlist boş).
**Alternatif:** pre-commit (Python) çerçevesi (ek çalışma zamanı); commitlint (iki ek bağımlılık, aynı sonuç); lint-staged (şimdilik tam lint hızlı, gerekirse eklenir).
