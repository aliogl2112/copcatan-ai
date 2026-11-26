# İlerleme
## Şu an
Faz: F2 Kimlik, yaş kapısı ve veri koruma TAMAMLANDI (PR #5 main'e merge, etiket v0.2.0) | Dal: main | Sonraki dal: feat/f3-ai-engine
Üzerinde çalışılan: yok; F3 yeni oturumda başlar
## Sıradaki (öncelik sırasıyla)
1. F3 AI motoru (yeni oturum, main'den dal `feat/f3-ai-engine`): `Suggestions` uçlarına `RequirePlayIntegrity()` + `RequireRateLimit(user/device)` + entitlement kontrolü; `context_token` için `IFieldEncryptor` yerine ayrı imzalı/şifreli token servisi
2. Altyapı (infra/F8): Key Vault anahtarları (KEK RSA, JWT ES256 sırları, wrapped DEK'ler, Play Integrity servis hesabı), Azure Managed Redis, `GoogleAuth:ClientIds` (Web client ID; boşken Google girişi her token'ı reddeder), `Network:TrustForwardedHeaders=true`
3. Sonra: kalıcı hesap silme job'ı (30 gün, F9), "beyanı yanlış çıkan hesap kapatılır" yönetici akışı, Play Age Signals; abonelikte Outbox + Service Bus (ADR-008), purchase token şifreli saklama
## Yapıldı (en yeni üstte)
- 2026-11-27 F2 kapandı: PR #5 main'e merge commit ile birleştirildi (9a00c7a), `v0.2.0` etiketi merge commit'ine atıldı
- 2026-11-27 F2: PR #5 açıldı (feat/f2-identity → main), CI + Güvenlik 16/16 yeşil
- 2026-11-26 F2: Google girişi (`/v1/auth/nonce|google|refresh|logout|age-gate/deny`, `/v1/me`, `/v1/me/devices`), ES256 access JWT + dönen refresh (aile iptali), 18+ kaydı + koşul sürümü + yaş kilidi (cihaz/Google hesabı blind index), Play Integrity (standard, istek özeti, replay), varsayılan-reddet + sahiplik, kolon şifreleme (AES-256-GCM, DEK/KEK, blind index), Redis rate limit, Platform modülü (AuditLogs, AppConfig), migration'lar; ADR-013..016; 151 test (unit + Testcontainers MSSQL/Redis) geçti (df09722)
- 2026-11-26 F1 kapandı: 16 kontrol yeşil, PR #2 main'e merge commit ile birleştirildi (e99055c), `v0.1.0` etiketi merge commit'ine atıldı
- 2026-11-26 F1: Dockerfile (sdk 10.0.404 + aspnet 10.0.15-noble-chiseled-extra, digest sabit), CI `dotnet test --solution` + `docker build`, Dependabot docker, pre-commit güncellendi; konteyner gerçek SQL 2025 ile denendi: migrate 5 modül, live/ready 200 (72d9b5b)
- 2026-11-26 F1: backend iskeleti: Api + BuildingBlocks + 5 modül × Domain/Application/Infrastructure, modül başına şema + Initial migration, `migrate` komutu, health live/ready, Serilog JSON + SensitiveDataRedactor (exception metni dahil), OpenTelemetry (OTLP opsiyonel), güvenlik başlıkları; 61 test (48 birim + 13 Testcontainers MSSQL 2025) geçti (c4c87a4)
- 2026-11-26 F1: ADR-008 (ticari lisanslı kütüphaneler yok), ADR-009 (modül başına DbContext/şema), ADR-010 (log politikası), ADR-011 (konteyner), ADR-012 (test stratejisi); versions.md backend paketleri ve lisans tablosu (a1d4a8f)
- 2026-11-26 F0 kapandı: 16 kontrol yeşil, PR #1 main'e merge commit ile birleştirildi, `v0.0.0` etiketi merge commit'ine atıldı
- 2026-11-26 F0: cooldown düzeltmesi (7ff5914) sonrası CI ve Güvenlik yeşil; PR #1 açıldı (feat/f0-foundation → main)
- 2026-11-26 F0: ilk CI koşusu: CI yeşil; Güvenlik'te Semgrep Dependabot cooldown eksikliği buldu, 4 ekosisteme 7 gün cooldown eklendi
- 2026-11-26 F0: CLAUDE.md §5 komutları doğrulanmış hâliyle güncellendi; F0 kapanışı
- 2026-11-26 F0: .github ci.yml (repo, mobil, backend), security.yml (gitleaks, Semgrep CE, Trivy+SBOM, npm audit, NuGet vulnerable), dependabot.yml; tüm action'lar SHA pinli; ADR-007
- 2026-11-26 F0: kök husky (pre-commit: gitleaks, yasak desen, alan bazlı lint/typecheck/test; commit-msg regex), scripts/check-forbidden.mjs + 5 test, .gitleaks.toml, ADR-006
- 2026-11-26 F0: backend global.json (10.0.100, latestMajor), Directory.Build.props, Directory.Packages.props (CPM), Copcatan.slnx, .editorconfig analizörleri; ADR-004, ADR-005
- 2026-11-26 F0: mobile/ Expo SDK 58 blank-typescript, strict TS, ESLint+Prettier, spinner yasağı + jest testi (7/7), ADR-002, ADR-003
- 2026-11-26 F0: docs/versions.md (Expo 58, RN 0.88, .NET 10 LTS, EF Core 10, SQL Server 2025, targetSdk 36, Billing 9.1, action SHA pinleri)
- 2026-11-26 F0: gitleaks 8.30.1 ve gh 2.106.0 winget ile kuruldu; monorepo iskeleti, .claude/settings.json, ADR-001
## Açık sorular / kullanıcıdan beklenenler
- gh girişi yapıldı (aliogl2112, keyring).
- Repo private, GHAS yok: CodeQL yerine Semgrep CE (ADR-007'de)
## Tuzaklar (tekrar düşülmesin)
- Backend testleri Microsoft Testing Platform ile: `dotnet test --solution Copcatan.slnx` (pozisyonel `dotnet test Copcatan.slnx` MTP modunda çalışmaz). Entegrasyon testleri ve pre-commit Docker ister.
- xunit.v3 global `using Xunit` eklemiyor: test csproj içinde `<Using Include="Xunit" />`.
- Chiseled .NET imajı globalization-invariant; Microsoft.Data.SqlClient bağlantı açmaz. `-chiseled-extra` (ICU) kullan.
- SQL Server hata metni satır değerini içerir ("duplicate key value is (...)"); EF Core bunu Error logunda ve exception metninde basar. Redaksiyon `SensitiveDataRedactor` + `RedactingFormatter`; yeni SQL hata kalıbı görürsen oraya ekle.
- EF migration dosyaları `backend/.editorconfig` içinde `generated_code = true` (yoksa analizörler build kırar). `UseModuleSqlServer` generic: `DbContextOptionsBuilder<T>` tipini korur.
- `dotnet sln add` iç içe çözüm klasörlerinde takılıyor; `Copcatan.slnx` elle düzenlenir.
- Hook çıktısı uzun (EF beklenen hata logları); commit çıktısını dosyaya alıp `grep` ile özetle.
- winget kurulumundan sonra PATH bu oturumda güncel değil: gitleaks yolu `%LOCALAPPDATA%\Microsoft\WinGet\Packages\Gitleaks.Gitleaks_Microsoft.Winget.Source_8wekyb3d8bbwe\gitleaks.exe`, gh yolu `C:\Program Files\GitHub CLI\gh.exe`. Yeni kabukta PATH'te.
- `mobile/android` ve `mobile/ios` gitignore'da (Expo CNG); native kod Expo modülü/config plugin ile yazılır.
- Mobil bağımlılık yalnızca `npx expo install <pkt>` (dev için `-- --save-dev`); expo install dev araçlarını `dependencies`'e koyabilir, kontrol et.
- Jest içinde `new ESLint()` config dosyasını dinamik import ile yükleyemez: `overrideConfigFile: true` + `overrideConfig: require('../eslint.config.js')`.
- `npm audit`: Expo zincirinde 3 orta (minimatch, GHSA-g3hv-75wg-m249); `--audit-level=high` geçer, `audit fix --force` yapma.
- `.claude/settings.json` node_modules okumayı yasaklar; Bash'te de node_modules içine bakma.
- Boş slnx'te `dotnet build` "Geri yüklenecek proje bulunamadı" uyarısı verir, hata değil. `LangVersion` sabitleme: SDK 10 ve 11 farklı C# seçer.
- `npm i <paket>` kökte `prepare` çalıştırmaz; hook kurulumu için `npm install` (argümansız) veya `npm run prepare`.
- Yasak desen tarayıcısı YAML/kod içindeki adı da yakalar (adım adına `AccessibilityService` yazınca commit reddedildi); yalnızca `.md` ve `docs/` muaf.
- Semgrep `p/default` Dependabot `cooldown` ister; yeni ekosistem eklerken `cooldown.default-days: 7` koy.
- `gh run list --commit` tam SHA ister; kısa SHA ile boş döner.
- Fallback yetki politikası her uca uygulanır: yeni anonim uç `AllowAnonymous()` ister ve `SecurityTests.AnonymousEndpoints` listesine eklenmelidir; bilinmeyen yol anonimde 401 döner (404 değil).
- Middleware sırası: Routing → Authentication → RateLimit → PlayIntegrity → Authorization. Play Integrity gövdeyi bellekte tamponlar (diske değil); istek özeti istemciyle aynı formülle hesaplanmalı (ADR-016).
- Testing ortamında JWT ve kolon anahtarları süreç ömürlü; `ApiFactory` başına farklı. Bir factory'nin token'ı diğerinde geçmez.
- Test çıktısını `grep failed` ile süzme: EF beklenen hata logları da eşleşir; yalnızca `toplam:` / `başarısız oldu:` satırlarına bak.
