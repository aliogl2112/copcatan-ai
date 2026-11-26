# İlerleme
## Şu an
Faz: F0 Temel | Dal: feat/f0-foundation | Son commit: (bu commit) chore: CI ve güvenlik iş akışları
Üzerinde çalışılan: F0 kapanış (CLAUDE.md komutları, PR)
## Sıradaki (öncelik sırasıyla)
1. F0 kapanış: CLAUDE.md komutları, PROGRESS, PR, v0.0.0 etiketi (merge sonrası)
## Yapıldı (en yeni üstte)
- 2026-11-26 F0: .github ci.yml (repo, mobil, backend), security.yml (gitleaks, Semgrep CE, Trivy+SBOM, npm audit, NuGet vulnerable), dependabot.yml; tüm action'lar SHA pinli; ADR-007
- 2026-11-26 F0: kök husky (pre-commit: gitleaks, yasak desen, alan bazlı lint/typecheck/test; commit-msg regex), scripts/check-forbidden.mjs + 5 test, .gitleaks.toml, ADR-006
- 2026-11-26 F0: backend global.json (10.0.100, latestMajor), Directory.Build.props, Directory.Packages.props (CPM), Copcatan.slnx, .editorconfig analizörleri; ADR-004, ADR-005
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
- Boş slnx'te `dotnet build` "Geri yüklenecek proje bulunamadı" uyarısı verir, hata değil. `LangVersion` sabitleme: SDK 10 ve 11 farklı C# seçer.
- `npm i <paket>` kökte `prepare` çalıştırmaz; hook kurulumu için `npm install` (argümansız) veya `npm run prepare`.
