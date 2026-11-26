# İlerleme
## Şu an
Faz: F0 Temel | Dal: feat/f0-foundation | Son commit: (bu commit) docs: versions.md eklendi
Üzerinde çalışılan: F0 adım 3, mobil Expo iskeleti ve spinner lint kuralı
## Sıradaki (öncelik sırasıyla)
1. mobile: create-expo-app blank-typescript, strict TS, ESLint (spinner yasağı) + testi
2. backend: global.json, Directory.Build.props, Directory.Packages.props, boş slnx
3. Kök husky: pre-commit (gitleaks, yasak desen, lint), commit-msg regex; scripts/check-forbidden.mjs
4. CI (ci.yml) + güvenlik (security.yml: gitleaks, Semgrep CE, Trivy+SBOM, npm audit, dotnet vulnerable) + dependabot
5. F0 kapanış: CLAUDE.md komutları, PROGRESS, PR, v0.0.0 etiketi (merge sonrası)
## Yapıldı (en yeni üstte)
- 2026-11-26 F0: docs/versions.md (Expo 58, RN 0.88, .NET 10 LTS, EF Core 10, SQL Server 2025, targetSdk 36, Billing 9.1, action SHA pinleri)
- 2026-11-26 F0: gitleaks 8.30.1 ve gh 2.106.0 winget ile kuruldu; monorepo iskeleti, .claude/settings.json, ADR-001
## Açık sorular / kullanıcıdan beklenenler
- `gh auth login` (PR açmak ve CI durumunu okumak için)
- Repo private, GHAS yok: CodeQL yerine Semgrep CE (ADR-007'de)
## Tuzaklar (tekrar düşülmesin)
- winget kurulumundan sonra PATH bu oturumda güncel değil: gitleaks yolu `%LOCALAPPDATA%\Microsoft\WinGet\Packages\Gitleaks.Gitleaks_Microsoft.Winget.Source_8wekyb3d8bbwe\gitleaks.exe`, gh yolu `C:\Program Files\GitHub CLI\gh.exe`. Yeni kabukta PATH'te.
- `mobile/android` ve `mobile/ios` gitignore'da (Expo CNG); native kod Expo modülü/config plugin ile yazılır.
