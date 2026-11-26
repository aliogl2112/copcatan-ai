# İlerleme
## Şu an
Faz: F0 Temel | Dal: feat/f0-foundation | Son commit: (bu commit) chore: monorepo iskeleti
Üzerinde çalışılan: F0 adım 2, docs/versions.md (resmi kaynaklardan sürüm araştırması)
## Sıradaki (öncelik sırasıyla)
1. docs/versions.md: Expo/RN, Node, TS, .NET LTS, EF Core, SQL Server, Play Billing, targetSdk, action SHA'ları
2. mobile: create-expo-app blank-typescript, strict TS, ESLint (spinner yasağı) + testi
3. backend: global.json, Directory.Build.props, Directory.Packages.props, boş slnx
4. Kök husky: pre-commit (gitleaks, yasak desen, lint), commit-msg regex; scripts/check-forbidden.mjs
5. CI (ci.yml) + güvenlik (security.yml: gitleaks, Semgrep CE, Trivy+SBOM, npm audit, dotnet vulnerable) + dependabot
6. F0 kapanış: CLAUDE.md komutları, PROGRESS, PR, v0.0.0 etiketi (merge sonrası)
## Yapıldı (en yeni üstte)
- 2026-11-26 F0: gitleaks 8.30.1 ve gh 2.106.0 winget ile kuruldu; monorepo iskeleti, .claude/settings.json, ADR-001
## Açık sorular / kullanıcıdan beklenenler
- `gh auth login` (PR açmak ve CI durumunu okumak için)
- Repo private, GHAS yok: CodeQL yerine Semgrep CE (ADR-007'de)
## Tuzaklar (tekrar düşülmesin)
- winget kurulumundan sonra PATH bu oturumda güncel değil: gitleaks yolu `%LOCALAPPDATA%\Microsoft\WinGet\Packages\Gitleaks.Gitleaks_Microsoft.Winget.Source_8wekyb3d8bbwe\gitleaks.exe`, gh yolu `C:\Program Files\GitHub CLI\gh.exe`. Yeni kabukta PATH'te.
- `mobile/android` ve `mobile/ios` gitignore'da (Expo CNG); native kod Expo modülü/config plugin ile yazılır.
