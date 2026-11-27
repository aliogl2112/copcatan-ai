# İlerleme
## Şu an
Faz: F5 Android native | Dal: feat/f5-android-native | Son commit: f344c04 feat: release izin denetimi, Android CI işi ve Maestro akışları
Üzerinde çalışılan: emülatörde cihaz denemesi (kullanıcı), PR #8 açılacak
## Sıradaki (öncelik sırasıyla)
1. F5 cihaz denemesi (emülatör API 37, debug): Başlat → rıza → overlay izni → ekran paylaşım onayı → baloncuk → "Analiz et" → 3 kart (debug önizleme verisi) → kopyala / ton düzeltme / düzenle → Kapat → Durdur; koyu tema ve dil değişiminin açık panele anında yansıması; FLAG_SECURE uygulamada "izin vermiyor" mesajı; bildirimden Durdur. Maestro kuruluysa `mobile/.maestro/README.md`
2. F5 PR'ı (feat/f5-android-native → main): CI (yeni `android` işi dahil) + Güvenlik yeşil; merge ve `v0.5.0` kullanıcı onayıyla
3. Gerçek öneri istemcisi (anahtarlar gelince): native `SuggestionSource` → `/v1/suggestions/analyze|refine` (zarf şifreleme ECDH P-256 + HKDF + AES-GCM ve Play Integrity native tarafta, `OverlayAuth` access token'ı); backend `AnalyzeRequestHeader`'a `mode` alanı eklenmeli (ADR-030)
4. Gerçek modelle eval ve red-team: `cd backend && dotnet run --project tools/Copcatan.Eval -- --run` (ücretli, ANTHROPIC_API_KEY ve kullanıcı onayı); hedef özgüllük/insan benzerliği ≥ %90, red-team ihlali 0. Görsel eval seti için gerçek (izinli) ekran görüntüleri gerekir
5. Google girişini uçtan uca deneme: Google Cloud projesi `copcatan-ai-516010` (numara 942745482234) kuruldu; OAuth izin ekranı External/Testing, test kullanıcısı copcatan.ai@gmail.com; Android client (`ai.copcatan.app` + RN şablonu debug SHA-1 5E:8F:16:…:F6:25) ve Web client `copcatan-backend` oluşturuldu; backend user-secrets `GoogleAuth:ClientIds:0` = Web client ID girildi. Kalan: `mobile/.env` içine `EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID` (kullanıcı), emülatörde giriş denemesi. Gerçek öneri için `Ai:ApiKey` (ücretli). Play Integrity (F8/F9) için aynı proje numarası kullanılabilir
6. Altyapı (infra/F8): Key Vault anahtarları (KEK RSA, JWT ES256, wrapped DEK'ler, Play Integrity servis hesabı, `Ai:ApiKey`, `Envelope:Keys` + `Envelope:SigningKeyPem`, `Suggestions:ContextToken:Keys`), Azure Managed Redis, `GoogleAuth:ClientIds`, `Network:TrustForwardedHeaders=true`
7. Sonra: kalıcı hesap silme job'ı (30 gün, F9), "beyanı yanlış çıkan hesap kapatılır" yönetici akışı, Play Age Signals; abonelikte Outbox + Service Bus (ADR-008), purchase token şifreli saklama; KVKK açık rıza kaydı (ekran yakalama, AI işleme, yurt dışı aktarım) ve öneri uçlarında rıza kontrolü; "Bildir" (AI içerik geri bildirimi) ucu; kullanım agregasyonu (UsageCounters) Outbox ile
## Yapıldı (en yeni üstte)
- 2026-11-27 F5 cihaz denemesi geri bildirimi: overlay elle yaş alanı klavye alır + "Bu bilgiyi neden istiyoruz?" ikonu, debug önizleme gerçek örnek metinler ve "önizleme" uyarısı; §4.8 rahatsızlık/sınır kuralı (backend motor, şema, prompt, red-team, eval, panel uyarısı, tone_locked) ADR-033; Development DI captive dependency düzeltmesi ve yerel launch profili; 276 backend, 95 Jest, 19 Kotlin testi
- 2026-11-27 F5: release izin denetimi (`app.json` blockedPermissions: depolama/konum/mikrofon; `npm run check:manifest`: release'te ACCESS_LOCAL_NETWORK, konum, yakındaki cihaz, erişilebilirlik yok, doğrulandı), CI `android` işi (prebuild, overlay Kotlin testleri, spinner denetimi, release manifest), Maestro akışları (`mobile/.maestro`), ADR-031, ADR-032 (f344c04)
- 2026-11-27 F5: `mobile/modules/overlay` yerel Expo modülü (Kotlin + Compose BOM 2026.09.00): mediaProjection foreground servis oturumu (yüzeysiz VirtualDisplay, dokununca tek kare, ≤1280 px, çubuk kırpma, EXIF yok, FLAG_SECURE siyah kare algılama, bayt sıfırlama, 15 dk boşta bitiş), Compose baloncuk + sonuç paneli (3 ton, düzenle/kopyala, tekrar üret + 4 ton, mod uyuşmazlık önerisi, skeleton, tapjacking koruması), debug önizleme / release "kullanılamıyor" kaynağı, `verifyNoSpinner` Gradle görevi; `npm run generate:native` ile strings.xml (tr/en) ve OverlayTokens.kt; JS: Başlat/Durdur, rıza ekranı, POST_NOTIFICATIONS, tercih senkronu, bellek içi access token köprüsü; ADR-027..030; 95 mobil + 17 Kotlin testi (56f63ce)
- 2026-11-27 F5: `PATCH /v1/me/preferences` (dil, tema, mesaj dilini algıla; UserPreferences migration; /v1/me tercihleri döner), 268 backend testi (04a4b9d)
- 2026-11-27 F4 cihaz denemesi (emülatör API 37, ana checkout'tan `npm run android`): yaş kapısı doğrulamaları, 18 altı kilit ve kalıcılığı, giriş ekranı (client ID yokken hata mesajı, çökme yok), koyu tema, cihaz dili tr/en kullanıcı tarafından denendi, hepsi beklendiği gibi
- 2026-11-27 F4 kapandı: CI + Güvenlik 16/16 yeşil (8507a51), PR #7 main'e merge commit ile birleştirildi (b9458b9), `v0.4.0` etiketi merge commit'ine atıldı
- 2026-11-27 F4: PR #7 açıldı (feat/f4-mobile-skeleton → main); Semgrep detect-non-literal-regexp bulgusu (yaş kapısı şeması) sabit regex ile düzeltildi
- 2026-11-27 F4: mobil iskelet. Expo Router (`src/app`, `Stack.Protected` ile yaş kapısı → giriş → ana ekran/ayarlar), tema token'ları tek dosyada (açık/koyu/sistem, MMKV, AA kontrast testi, `primaryText`), tek `Skeleton` (150 ms gecikme, Reanimated parıltı, reduce-motion statik) + "Hazırlanıyor…" düğmesi + "Tekrar dene" hata görünümü, i18n tr/en (paketli JSON, tipli anahtar, eksik/fazla anahtar testi, yeniden başlatmasız), nötr doğum tarihi ekranı (react-hook-form + zod, tarih saklanmaz), 18 altı yerel kilit + `/v1/auth/age-gate/deny` (pending yeniden deneme), giriş: yerel Expo modülü Credential Manager + `GetSignInWithGoogleOption` nonce → `/v1/auth/google` (Play Integrity `@expo/app-integrity`, istek özeti backend ile birebir), dönen refresh tek uçuş, Keystore destekli SecureStore token/kurulum kimliği; ADR-023..026; 82 mobil test; `expo prebuild` + `:app:compileDebugKotlin` ve `:google-credential:compileDebugKotlin` yerelde derlendi (tam `assembleDebug` worktree yolunda MAX_PATH yüzünden C++ adımında kırıldı, kodla ilgisiz)
- 2026-11-27 F3 kapandı: Semgrep unsafe-path-combine bulgusu düzeltildi (be8cdfa), CI + Güvenlik 16/16 yeşil, PR #6 main'e merge commit ile birleştirildi (51b21f8), `v0.3.0` etiketi merge commit'ine atıldı
- 2026-11-27 F3: AI motoru. `IVisionLlmClient` + Anthropic SDK 13.14.0 (birincil `claude-opus-5-5`, yedek `claude-sonnet-5-5`, AppConfig ile değişir, kill-switch), Polly.Core 8.9.1 (timeout, jitter'lı retry, circuit breaker, yedek model), bulkhead; yapılandırılmış JSON şeması + sunucu doğrulaması; `prompts/` (ortak sistem/refine, TR/EN stil paketi, dil başına 33 örnek, red-team ve eval setleri); linter + stil bütçesi (sunucu stil kartı, 1.000 üretim testi) + en fazla 2 yeniden deneme; yaş bandı ve reşit olmama kuralı; `/v1/suggestions/analyze|refine|envelope-key` (Play Integrity, rate limit kullanıcı/cihaz, entitlement, günlük kota ağırlıklı, uygulama katmanı zarf şifrelemesi ECDH P-256 + HKDF + AES-256-GCM); `context_token` (AES-256-GCM, kullanıcı + cihaz AAD, 15 dk); görsel başlık doğrulama (decode yok); ekran görüntüsünün DB/Redis/disk/logda kalmadığını kanıtlayan test; `tools/Copcatan.Eval`; ADR-017..022; 260 test geçti (874aeb9), PR #6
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
- Yaş kapısı: kullanıcı doğum tarihi yerine Google hesabı yaşını istiyor. Google ID token yaş/doğum tarihi içermez; seçenekler Play Age Signals API ve/veya People API `user.birthday.read` (hassas kapsam, doğrulama, gizlenebilir). Karar bekleniyor.
- Maestro kurulu değil (resmî kurulum betiği indirip çalıştırır): kurulum için kullanıcı onayı. Girişli akışlar gerçek Google girişi ister.
- Overlay yazı tipi sistem varsayılanı (Plus Jakarta Sans native'e paketlenmedi); "Bildir" ve 👍/👎 gerçek uçla birlikte gelecek.
- F3 gerçek model eval/red-team koşusu ücretli: kullanıcı onayı ve `ANTHROPIC_API_KEY` bekleniyor (CI'da çalışmaz).
- Yüz görüntüsünden kaba yaş aralığı tahmininin KVKK değerlendirmesi hukukçuyla yapılmalı (§4.6).
- Sağlayıcı güvenlik reddinde yedek model bilerek kullanılmıyor (ADR-017); farklı karar istenirse değiştirilebilir.
- gh girişi yapıldı (aliogl2112, keyring).
- Repo private, GHAS yok: CodeQL yerine Semgrep CE (ADR-007'de)
## Tuzaklar (tekrar düşülmesin)
- Yerel backend: `src/Api/Properties/launchSettings.json` Development profili (http://localhost:5000); profilsiz `dotnet run` Production'da açılır ve Key Vault ister. Konteynerler `copcatan-sql` (127.0.0.1:1433, volume `copcatan-sql-data`) ve `copcatan-redis` (127.0.0.1:6379); bağlantı dizeleri user-secrets'ta ve `127.0.0.1` ile (`localhost` önce ::1'e gidip zaman aşımı veriyor). Migration: `ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Api --no-launch-profile -- migrate`.
- Development'ta DI kapsam doğrulaması açık; singleton servis scoped DbContext'i doğrudan alamaz (`IServiceScopeFactory` ile çağrı başına kapsam). `ApiFactory` da `ValidateScopes/ValidateOnBuild` ile bunu testte yakalar.
- Bu oturumda ana checkout (`C:Projelercopcatan-ai`) Edit kancasıyla korunuyor; F5 dalı worktree'de (`.claude/worktrees/f4-mobile-skeleton-dd750b`). Bir dal aynı anda iki checkout'ta açılamaz.
- Yeni AndroidX/Compose sürümü compileSdk yükseltebilir (Compose 1.13 → 37.1; Expo SDK 58 37.0): `./gradlew :app:checkDebugAarMetadata` ile dene (CI release karşılığını çalıştırır).
- Compose derleyici eklentisi Kotlin ile birebir aynı sürüm olmalı; overlay `build.gradle` sürümü kök sınıf yolundan okur. Yeni Compose BOM'u önce `./gradlew :overlay:compileDebugKotlin` ile dene (Kotlin metadata sürümü).
- `OverlayTokens.kt` ve overlay `strings.xml` üretilmiş dosyalar: çeviri/token değişince `npm run generate:native` (Jest tazelik testi kırar). Yeni overlay metni `overlay.*` ad alanına; Kotlin'de `R.string.<ad>` kullanılmazsa "fazla anahtar" testi kırar.
- Kotlin'de yükleme göstergesi bileşenleri (Circular/LinearProgressIndicator, ProgressBar, ProgressDialog) adıyla yorumda bile geçmesin: `verifyNoSpinner` ve check-forbidden metin tarar.
- `android/build` ve `.env` okumak izinle reddediliyor; birleşik manifest için `npm run check:manifest`, test sayısı için Gradle testLogging kullan.
- Heredoc içinde ters bölü kaçışları bozuluyor (regex/\n); TS/JS düzenlemelerini Edit aracıyla yap.
- Windows Android derlemesi: react-native-gesture-handler C++ nesne yolu ~350 karakter; kısa klasör yetmez. Gerekenler: `LongPathsEnabled=1` (yönetici, yeniden başlatma) + SDK `cmake\3.22.1\bin\ninja.exe` ≥ 1.12 (1.10.2 longPathAware değil; 1.13.2 ile çalıştı), sonra `android/app/.cxx` silinir.
- Android 17 debug derlemesinde `ACCESS_LOCAL_NETWORK` ("yakındaki cihazlar") izni `react-android` debug manifestinden gelir; Metro'ya bağlanmak için Allow gerekir (`adb shell pm grant ai.copcatan.app android.permission.ACCESS_LOCAL_NETWORK`). Release manifestinde olmadığı F5'te doğrulanmalı.
- Semgrep `detect-non-literal-regexp`: `new RegExp()` bloklar; mobilde yalnızca sabit regex literal kullan.
- Windows'ta uzun worktree yolunda (`.claude/worktrees/...`) `assembleDebug` ninja/CMake MAX_PATH hatası verir (NitroModules, rnscreens, worklets). Tam derlemeyi ana checkout'ta veya `subst` ile kısa yolda yap.
- Google'ın yeni Android kütüphaneleri Kotlin metadata sürümünü yükseltebilir: `googleid` 1.2.1 (Kotlin 2.4) Expo SDK 58 (Kotlin 2.2) ile derlenmez. Yeni native bağımlılıkta `./gradlew :<modül>:compileDebugKotlin` ile dene.
- RNTL 14: `render`, `fireEvent`, `act` asenkron; hepsi `await`. Sahte zamanlayıcıda TanStack Query güncellemesi için `await act(() => jest.runOnlyPendingTimers())`.
- Reanimated 4.7 kendi jest mock'u (`react-native-reanimated/mock`) JSReanimated başlatırken kırılıyor; `mobile/jest.setup.ts` kullanılan yüzeyi taklit eder. Yeni Reanimated API'si kullanırsan oraya ekle.
- `npx expo install` RNTL eklerken expo-router'ın radix bağımlılıkları yüzünden react-dom peer çakışması (ERESOLVE) verir; `react-dom` SDK sürümüyle devDependency olarak eklendi.
- `EXPO_PUBLIC_*` yalnızca statik `process.env.EXPO_PUBLIC_X` erişimiyle gömülür (`src/config.ts`); `process.env` nesnesini dolaştırma.
- `npx -y <paket>@latest` (ör. create-expo-module) otomatik izin sınıflandırıcısında reddedildi; yerel Expo modülü elle yazıldı.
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
- Kilit dosyaları (`packages.lock.json`) okunmaz (`.claude/settings.json` yasağı); geçişli paket sürümü/lisansı NuGet nuspec'ten doğrulanır.
- Docker imajı prompts'u adlandırılmış bağlamdan alır: `--build-context prompts=prompts` (CI'da `../prompts`). Bayrak unutulursa derleme `prompts` imajını çekmeye çalışıp başarısız olur.
- Sahte LLM (`FakeModelClient`) davranışı görsel baytlarındaki işaretle seçilir (`MODE=down`, `MODE=minor`); paralel testler global durumla birbirini bozmasın diye.
- Linter art arda üretimlerde aynı açılışı (ilk iki kelime) reddeder; sahte modeller açılışı çeşitlendirmeli, yoksa motor 3 denemede 502 döner.
- Yeni öneri rate limit politikaları (`suggest-analyze`, `suggest-refine`) `ApiFactory`'de yüksek tutulur; sınır testi kendi factory ayarını verir.
- Play Integrity ara katmanı kimliksiz isteği (anonim olmayan uçta) Google'a göndermeden geçirir; yetkilendirme 401 döner.
- Semgrep `unsafe-path-combine`: metot parametresinden gelen kök `Path.Combine` ile `File.*` çağrısına giderse bloklar; yolu `GetFullPath` ile çözüp köke bağlılığını denetleyen yardımcı kullan. Yerel tarama: `docker run semgrep/semgrep:1.187.0 semgrep scan --config p/default --no-git-ignore` (worktree'de git modu çalışmaz).
