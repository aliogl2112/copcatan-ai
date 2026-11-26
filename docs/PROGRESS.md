# İlerleme
## Şu an
Faz: F0 Temel | Dal: feat/f0-foundation | Son commit: (bu commit) chore: Expo iskeleti ve lint kuralları
Üzerinde çalışılan: F0 adım 4, backend derleme ayarları
## Sıradaki (öncelik sırasıyla)
1. backend: global.json, Directory.Build.props, Directory.Packages.props, boş slnx
2. Kök husky: pre-commit (gitleaks, yasak desen, lint), commit-msg regex; scripts/check-forbidden.mjs
3. CI (ci.yml) + güvenlik (security.yml: gitleaks, Semgrep CE, Trivy+SBOM, npm audit, dotnet vulnerable) + dependabot
4. F0 kapanış: CLAUDE.md komutları, PROGRESS, PR, v0.0.0 etiketi (merge sonrası)
## Yapıldı (en yeni üstte)
- 2026-11-26 F0: mobile/ Expo SDK 58 blank-typescript, strict TS, ESLint+Prettier, spinner yasağı + jest testi (7/7), ADR-002, ADR-003
- 2026-11-26 F0: docs/versions.md (Expo 58, RN 0.88, .NET 10 LTS, EF Core 10, SQL Server 2025, targetSdk 36, Billing 9.1, action SHA pinleri)
- 2026-11-26 F0: gitleaks 8.30.1 ve gh 2.106.0 winget ile kuruldu; monorepo iskeleti, .claude/settings.json, ADR-001
## Açık sorular / kullanıcıdan beklenenler
- `gh auth login` (PR açmak ve CI durumunu okumak için)
- Repo private, GHAS yok: CodeQL yerine Semgrep CE (ADR-007'de)
## Tuzaklar (tekrar düşülmesin)
- winget kurulumundan sonra PATH bu oturumda güncel değil: gitleaks yolu `%LOCALAPPDATA%\Microsoft\WinGet\Packages\Gitleaks.Gitleaks_Microsoft.Winget.Source_8wekyb3d8bbwe\gitleaks.exe`, gh yolu `C:\Program Files\GitHub CLI\gh.exe`. Yeni kabukta PATH'te.
- `mobile/android` ve `mobile/ios` gitignore'da (Expo CNG); native kod Expo modülü/config plugin ile yazılır.
- Mobil bağımlılık yalnızca `npx expo install <pkt>` (dev için `-- --save-dev`); expo install dev araçlarını `dependencies`'e koyabilir, kontrol et.
- Jest içinde `new ESLint()` config dosyasını dinamik import ile yükleyemez: `overrideConfigFile: true` + `overrideConfig: require('../eslint.config.js')`.
- `npm audit`: Expo zincirinde 3 orta (minimatch, GHSA-g3hv-75wg-m249); `--audit-level=high` geçer, `audit fix --force` yapma.
- `.claude/settings.json` node_modules okumayı yasaklar; Bash'te de node_modules içine bakma.
