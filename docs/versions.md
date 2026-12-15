# Sürümler

Kontrol tarihi: **2026-11-27** (F3 ve F4 satırları; diğerleri 2026-11-26). Sürüm numarası hafızadan yazılmaz; her satır resmi kaynak veya paket kayıt defteri (npm, NuGet, PyPI, GitHub) sorgusuyla doğrulandı. Güncellerken tarihi ve kaynağı da güncelle.

## Mobil

| Bileşen | Sürüm | Not | Kaynak |
| --- | --- | --- | --- |
| Expo SDK | 58 (`expo@58.1.0`) | npm `latest`. Legacy Architecture SDK 55'ten beri yok; New Architecture tek seçenek | [Expo SDK 58](https://expo.dev/changelog/sdk-58), `npm view expo dist-tags` |
| React Native | **0.88.1** | SDK 58 şablonu ile; yükseltme yalnızca `npx expo install --fix` | [Expo SDK 58](https://expo.dev/changelog/sdk-58) |
| React | **19.3.0** | SDK 58 şablonunun sabitlediği sürüm | `mobile/package.json` |
| Hermes | v1 (varsayılan) | SDK 56'dan beri varsayılan | [Expo SDK 56](https://expo.dev/changelog/sdk-56) |
| TypeScript | **~6.0.3** | npm `latest` 7.0.2; Expo SDK 58 6.0 sabitler, şablon sürümü kullanılır | `mobile/package.json` |
| Node.js | 24.x (yerel ve CI, `.nvmrc`) | Aktif LTS 26.x (Lithium); 24 bakım LTS. F4 sonrası 26'ya geçiş değerlendirilir | [nodejs.org/dist/index.json](https://nodejs.org/dist/index.json) |
| ESLint / Jest / Prettier | eslint ^9.39.5, jest ~30.5.2 (jest-expo ~58.0.16), prettier ^3.10.1 | `npx expo install` ile SDK uyumlu sürümler; `expo install` eslint 9 seçiyor (npm latest 10.15.0) | `mobile/package.json` |
| expo-router (+ react-native-screens ~4.30.1, react-native-safe-area-context ~5.11.1, expo-linking ~58.0.17, expo-constants ~58.0.16) | ~58.0.33 | Kök `src/app`, giriş `expo-router/entry` (ADR-023) | `npx expo install`, `npm view <pkt> time`, [Expo Router kurulum](https://docs.expo.dev/router/installation/) |
| react-native-reanimated / react-native-worklets | 4.7.1 / 0.13.0 | Skeleton parıltısı; worklets yalnızca New Arch | [Expo SDK 58 reanimated](https://docs.expo.dev/versions/v58.0.0/sdk/reanimated/), React Native Directory |
| react-native-mmkv / react-native-nitro-modules | ^4.3.2 / ^0.37.2 | Tercihler (dil, tema), ADR-024 | npm, React Native Directory `newArchitecture=true` |
| expo-secure-store | ~58.0.3 | Keystore destekli token/kurulum kimliği/yaş kilidi deposu (ADR-024) | [Expo SDK 58 SecureStore](https://docs.expo.dev/versions/v58.0.0/sdk/securestore/) |
| @expo/app-integrity | ^58.0.2 | Play Integrity standard request (ADR-025) | [Expo SDK 58 AppIntegrity](https://docs.expo.dev/versions/v58.0.0/sdk/app-integrity/) |
| expo-crypto / expo-localization / expo-font / expo-splash-screen / expo-system-ui | ~58.0.9 / ~58.0.5 / ~58.0.12 / ~58.0.15 / ~58.0.7 | SHA-256 istek özeti, cihaz dili, yazı tipi, statik splash, Android'de sistem koyu tema + kök zemin | `npx expo install`, npm |
| i18next / react-i18next | ^27.2.9 / ^18.0.3 | Paketli JSON, yeniden başlatmasız dil (ADR-026) | npm |
| @tanstack/react-query / zustand | ^5.108.4 / ^5.1.0 | Sunucu verisi / oturum durumu | npm |
| react-hook-form / zod / @hookform/resolvers | ^7.92.0 / ^4.6.7 / ^7.0.9 | Doğum tarihi formu | npm |
| @expo-google-fonts/plus-jakarta-sans | ^0.4.2 | Plus Jakarta Sans 400–800 (OFL-1.1) | npm |
| @testing-library/react-native / test-renderer | ^14.1.0 / ^1.3.1 | RNTL 14: `render`, `fireEvent`, `act` asenkron | [RNTL v14 geçiş](https://oss.callstack.com/react-native-testing-library/docs/start/migration-v14) |
| react-dom (dev) | 19.3.0 | Yalnızca expo-router web bağımlılıklarının peer çözümü; paketlenmez | `npx expo install` |

## Android / Google Play

| Bileşen | Sürüm | Not | Kaynak |
| --- | --- | --- | --- |
| targetSdk | **36** (Android 16) | 31.08.2026'dan beri yeni uygulama ve güncellemeler için zorunlu. Ağustos 2027'de 37 bekleniyor | [Play Console: hedef API seviyesi](https://support.google.com/googleplay/android-developer/answer/11926878?hl=en), [Android Developers Blog](https://developer.android.com/blog/posts/google-play-adaptive-quality-standards) |
| Play Billing Library (`com.android.billingclient:billing`) | **9.1.0** (en az 8 zorunlu) | 9.0.0'da Play Store engelliyken yanıt kodu `BILLING_UNAVAILABLE` oldu. `mobile/modules/billing` yerel modülü (ADR-036); Google Maven metadata ile 2026-11-27 yeniden doğrulandı (son sürüm 9.1.0) | [Billing sürüm notları](https://developer.android.com/google/play/billing/release-notes), [PBL 9 geçiş](https://developer.android.com/google/play/billing/migrate-gpblv9) |
| AGP / Gradle / Kotlin | Expo SDK 58 prebuild şablonu | Expo'nun sabitlediği sürümler kullanılır, elle yükseltilmez | `npx expo prebuild` çıktısı (F5) |
| androidx.credentials (credentials, credentials-play-services-auth) / googleid | 1.6.0 / **1.2.0** | Google girişi yerel modülü (ADR-025); credentials 1.7.0 alfa, kullanılmaz; googleid 1.2.1 Kotlin 2.4 metadata'lı, Expo SDK 58 Kotlin 2.2 ile derlenmiyor (`compileDebugKotlin` hatası) | [Google Maven metadata](https://dl.google.com/android/maven2/androidx/credentials/credentials/maven-metadata.xml), 2026-11-27 |
| Kotlin (Expo SDK 58 prebuild) / compose-compiler-gradle-plugin | **2.2.10** / Kotlin ile aynı | Overlay modülü Compose derleyici eklentisini kök sınıf yolundaki kotlin-gradle-plugin sürümünden çözer (ADR-028); `./gradlew buildEnvironment` | Gradle çıktısı, 2026-11-27 |
| androidx.compose:compose-bom | **2026.09.00** (Compose 1.12.1) | Overlay paneli (ui, foundation, animation; material3 kullanılmaz) (ADR-028). 2026.11.01 (Compose 1.13) compileSdk 37.1 ister, Expo SDK 58 37.0 ile derler (`checkDebugAarMetadata` hatası) | [Google Maven metadata](https://dl.google.com/android/maven2/androidx/compose/compose-bom/maven-metadata.xml), 2026-11-27 |
| ML Kit metin tanıma (`com.google.mlkit:text-recognition`, gömülü Latin v2) | **16.0.1** | Üretimden önce boş ekran kontrolü (release, ADR-062) ve debug önizleme (ADR-061): ekran cihazda okunur, ağ yok. En az API 23 | [ML Kit sürüm notları](https://developers.google.com/ml-kit/release-notes), [Android kılavuzu](https://developers.google.com/ml-kit/vision/text-recognition/v2/android), 2026-12-13 |
| ML Kit görsel etiketleme (`com.google.mlkit:image-labeling`, gömülü temel model) | **17.0.9** | Görsel modunda boş ekran kontrolü (release, ADR-062) ve debug önizleme. En az API 23 | [ML Kit sürüm notları](https://developers.google.com/ml-kit/release-notes), [Android kılavuzu](https://developers.google.com/ml-kit/vision/image-labeling/android), 2026-12-13 |
| cross-spawn (mobil, geçişli) | **7.1.2** | Expo CLI/jest zinciri; 7.0.6 CVE-2026-137197/137198/137199 (critical, Windows komut enjeksiyonu). `npm audit fix` (semver uyumlu, --force yok), 2026-12-13 | npm registry (`npm view cross-spawn@7.1.2 time`: 2026-11-29), GHSA-ghv9-86vm-4v8m |
| androidx.lifecycle (lifecycle-service, lifecycle-runtime-ktx) / androidx.savedstate (savedstate-ktx) / androidx.core (core-ktx) | **2.11.1** / **1.5.0** / **1.19.1** | Overlay servisinde ComposeView sahipleri, bildirim (ADR-028) | [lifecycle](https://dl.google.com/android/maven2/androidx/lifecycle/lifecycle-service/maven-metadata.xml), [savedstate](https://dl.google.com/android/maven2/androidx/savedstate/savedstate/maven-metadata.xml), [core](https://dl.google.com/android/maven2/androidx/core/core-ktx/maven-metadata.xml), 2026-11-27 |
| junit (Kotlin birim testleri) | **4.13.2** | Yalnızca test | [Maven Central metadata](https://repo1.maven.org/maven2/junit/junit/maven-metadata.xml), 2026-11-27 |

## Backend

| Bileşen | Sürüm | Not | Kaynak |
| --- | --- | --- | --- |
| .NET | **10 (LTS)**, `net10.0` | .NET 11 STS (2 yıl). Destek sonu 14.11.2028. Yerelde SDK 11.0.100 var; `global.json` `rollForward: latestMajor` ile net10.0 derler | [.NET destek politikası](https://dotnet.microsoft.com/en-us/platform/support/policy), [Releases and support](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support), [.NET 11 duyurusu](https://devblogs.microsoft.com/dotnet/announcing-dotnet-11/) |
| EF Core | **10.0.x** (son: 10.0.16, 2026-12-13 güvenlik yükseltmesi) | Runtime ile aynı ana sürüm. 11.0.0 net11 içindir | [NuGet: Microsoft.EntityFrameworkCore](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore) |
| SQL Server | **2025 (17.x)**, konteyner `2025-CU11-ubuntu-24.04` | GA 18.11.2025. Testcontainers ve yerel deneme bu etiketi kullanır. Bulutta Azure SQL | [SQL Server 2025 GA](https://techcommunity.microsoft.com/blog/sqlserver/sql-server-2025-is-now-generally-available/4470570), [Sürüm notları](https://learn.microsoft.com/en-us/sql/sql-server/sql-server-2025-release-notes) |
| ASP.NET Core paketleri | **10.0.16** (`Microsoft.AspNetCore.OpenApi`, `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Design`) | MIT. .NET 10 hattında kalınır; 11.0.0 net11 içindir | NuGet flat container, 2026-11-26 |
| Serilog.AspNetCore | **10.0.0** (Serilog 4.3.0) | Apache-2.0. 11.0.0 Microsoft.Extensions 11 hattına bağlı, .NET 10 için 10.x seçildi | NuGet |
| OpenTelemetry (.Extensions.Hosting, .Instrumentation.AspNetCore/Http/Runtime, .Exporter.OpenTelemetryProtocol) | **1.21.0** | Apache-2.0 | NuGet |
| xunit.v3 | **4.0.3** (Microsoft Testing Platform v2) | Apache-2.0. `dotnet test --solution`; `global.json` `test.runner` | NuGet |
| Testcontainers.MsSql | **4.17.0** | MIT | NuGet |
| Microsoft.AspNetCore.Authentication.JwtBearer | **10.0.16** (Microsoft.IdentityModel 8.19.2 geçişli) | MIT. Access JWT doğrulama + Google OIDC/JWKS (ADR-014) | NuGet flat container + nuspec, 2026-11-26 |
| StackExchange.Redis | **3.4.35** (RESPite 3.4.35 geçişli) | MIT. Yayın 12.11.2026. Rate limit, nonce, replay (ADR-016) | NuGet flat container + nuspec, registration `published` |
| Azure.Identity | **1.21.0** | MIT. Key Vault'a managed identity (ADR-013) | NuGet flat container + nuspec |
| Azure.Security.KeyVault.Keys | **4.10.2** | MIT. KEK wrap/unwrap RSA-OAEP-256 (ADR-013) | NuGet flat container + nuspec |
| Azure.Messaging.ServiceBus | **7.21.0** (Azure.Core 1.62.0, Azure.Core.Amqp 1.3.1, Microsoft.Azure.Amqp 2.7.0 geçişli) | MIT. Yayın 24.09.2026. Outbox taşıyıcısı, yalnızca `Outbox:AzureServiceBus:FullyQualifiedNamespace` veya `ConnectionStrings:ServiceBus` varsa (ADR-057) | [NuGet flat container](https://api.nuget.org/v3-flatcontainer/azure.messaging.servicebus/index.json) + nuspec, registration `published`, 2026-11-28 |
| Google.Apis.PlayIntegrity.v1 | **1.78.0.4270** (Google.Apis/.Auth 1.78.0) | Apache-2.0. `decodeIntegrityToken` (ADR-016) | NuGet flat container + nuspec |
| Google.Apis.AndroidPublisher.v3 | **1.78.0.4333** (Google.Apis/.Auth 1.78.0, Play Integrity ile aynı) | Apache-2.0. `purchases.subscriptionsv2.get`, `purchases.subscriptions.acknowledge` (ADR-037) | [NuGet flat container](https://api.nuget.org/v3-flatcontainer/google.apis.androidpublisher.v3/index.json) + nuspec, 2026-11-27 |
| Testcontainers.Redis | **4.17.0** | MIT | NuGet |
| Anthropic (resmi C# SDK) | **13.14.0** (Microsoft.Extensions.AI.Abstractions 10.5.1, System.Net.ServerSentEvents 10.0.1 geçişli) | Apache-2.0. Yayın 24.11.2026. LLM istemcisi, yapılandırılmış çıktı, prompt caching (ADR-017) | NuGet flat container + nuspec + registration `published`, 2026-11-27 |
| Polly.Core | **8.9.1** | BSD-3-Clause. Yayın 07.11.2026. Timeout, jitter'lı retry, circuit breaker (ADR-017) | NuGet flat container + nuspec + registration `published`, 2026-11-27 |
| LLM modelleri | birincil `claude-opus-5-5`, yedek `claude-sonnet-5-5` | Varsayılanlar; AppConfig `ai.model.primary` / `ai.model.fallback` ile değişir. Kimlikler tarihsiz, son eki yok | claude-api skill model tablosu (önbellek 2026-11-03), 2026-11-27 |
| Profil not modeli | `claude-haiku-5-5` | `Profile:NotesModel` (ADR-039); profil ekranı başına not çıkarımı. Kimlik tarihsiz | Claude Code ortam bilgisi model kimlikleri (Haiku 5.5), 2026-11-27 |
| Azure kaynak API sürümleri (Bicep) | Container Apps ve ortam `2026-07-01`; SQL sunucu/veritabanı `2025-01-01`; Key Vault `2026-05-15`; Managed Redis (+databases) `2026-09-01`; Log Analytics `2026-03-01`; yönetilen kimlik `2024-11-30`; rol ataması `2022-04-01`; VNet, özel uç nokta, DNS grubu `2026-03-01`; özel DNS bölgesi ve bağlantısı `2024-06-01` | Kararlı (preview olmayan) son sürüm. Yerleşik rol kimlikleri: Key Vault Secrets User `4633458b-17de-408a-b874-0445c86b69e6`, Key Vault Crypto User `12338af0-0e69-4776-bea7-57ae8d297424` | Microsoft Learn Bicep şablon başvurusu ve built-in roles sayfaları, 2026-11-27 |
| ZAP API taraması action | `zaproxy/action-api-scan` v0.10.0 (`5158fe4d9d8fcc75ea204db81317cce7f9e5453d`) | ZAP imajı action içinde `ghcr.io/zaproxy/zaproxy:stable` | GitHub releases, 2026-11-27 |
| k6 | `grafana/k6:2.4.0@sha256:d41bb79cd8de5a7ad619b53570e3712633e8bff0937010a5c6c57a4747e7a276` | CI duman testi | GitHub releases + Docker Hub, 2026-11-27 |
| Test konteyneri: Redis | `redis:8.12.0-alpine` | Yalnızca test (dağıtılmaz; Redis 8 lisansı AGPLv3/RSALv2/SSPLv1, test kullanımı etkilenmez). Bulutta Azure Managed Redis | Docker Hub tag listesi, 2026-11-26 |
| dotnet-ef (yerel araç) | **10.0.16** | MIT. `backend/.config/dotnet-tools.json` | NuGet |
| Konteyner: SDK | `mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd` | Derleme aşaması | MCR tag list + manifest digest |
| Konteyner: çalışma | `mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra@sha256:ec3eec864c197dc642d95cb0c5439cf4c8b8b2d12a1de3d93438580f3dace63e` | `-extra`: ICU gerekli (SqlClient invariant modda çalışmaz) | MCR tag list + manifest digest |

## Araçlar ve CI

| Bileşen | Sürüm | Sabitleme | Kaynak |
| --- | --- | --- | --- |
| gitleaks | 8.30.1 | yerel winget; CI `ghcr.io/gitleaks/gitleaks:v8.30.1@sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f` | [GitHub releases](https://github.com/gitleaks/gitleaks/releases) |
| Semgrep CE | 1.187.0 | `semgrep/semgrep:1.187.0@sha256:0c8dfa7aa1ca8c50233ec9110e8cd88d139dedd603d56507493f74c6f4b3e062` | [PyPI semgrep](https://pypi.org/project/semgrep/) |
| aquasecurity/trivy-action | v0.36.0 | `ed142fd0673e97e23eac54620cfb913e5ce36c25` (immutable release, 22.04.2026) | [Release](https://github.com/aquasecurity/trivy-action/releases/tag/v0.36.0), [CVE-2026-33634 / GHSA-69fq-xp46-6x23](https://github.com/aquasecurity/trivy/security/advisories/GHSA-69fq-xp46-6x23) |
| actions/checkout | v7.0.1 | `3d3c42e5aac5ba805825da76410c181273ba90b1` | `git ls-remote` |
| actions/setup-node | v7.1.0 | `949feb2413d6458794dcd2491c4babbbce0c15c1` | `git ls-remote` |
| actions/setup-dotnet | v6.1.0 | `0f4a354dd5547a28c70b7853dbd95d5b67886e73` | `git ls-remote` |
| actions/upload-artifact | v7.0.2 | `cf430e030ddbb5b0abf93d22962f4752f3646cd9` | `git ls-remote` |
| husky | 9.1.7 | kök `package.json` | `npm view husky version` |
| GitHub CLI | 2.106.0 | yerel winget | [cli/cli releases](https://github.com/cli/cli/releases) |

## Uyarılar

- **Trivy tedarik zinciri saldırısı (Mart 2026):** trivy-action 0.0.1–0.34.2 etiketleri ve Trivy 0.69.4–0.69.6 kötü amaçlıydı. Action yalnızca commit SHA ile kullanılır; Trivy ikili sürümü action'ın kendi sabitlediği sürümdür.
- Tüm GitHub Actions commit SHA ile sabitlenir; Dependabot `github-actions` güncellemelerini PR olarak açar.

## Lisans denetimi (backend, 2026-11-26, ADR-008)

Kaynak: NuGet paket içi lisans dosyası / `nuspec` lisans ifadesi.

| Paket | Sürüm | Lisans | Karar |
| --- | --- | --- | --- |
| MediatR | 15.0.0 | RPL-1.5 veya ücretli ticari (Lucky Penny Software) | Kullanılmaz |
| AutoMapper | 17.0.0 | RPL-1.5 veya ücretli ticari (Lucky Penny Software) | Kullanılmaz |
| MassTransit | 9.3.0 | Ticari lisans sözleşmesi (massient.com/license) | Kullanılmaz |
| FluentAssertions | 8.11.0 | Xceed Community License (yalnızca ticari olmayan) | Kullanılmaz |
| FluentValidation | 12.2.0 | Apache-2.0 | Uygun (ihtiyaç doğunca eklenir) |
| Kullanılan tüm paketler | yukarıdaki tablo | MIT / Apache-2.0 | Uygun |
| F2 geçişlileri: RESPite, Google.Apis, Google.Apis.Auth, Microsoft.Identity.Client, Newtonsoft.Json | 3.4.35 / 1.78.0 / 1.78.0 / MSAL 4.x / 13.x | MIT / Apache-2.0 / Apache-2.0 / MIT / MIT | Uygun (2026-11-26, nuspec) |

## Lisans denetimi (F3, 2026-11-27)

| Paket | Sürüm | Lisans | Karar |
| --- | --- | --- | --- |
| Anthropic | 13.14.0 | Apache-2.0 | Uygun |
| Polly.Core | 8.9.1 | BSD-3-Clause | Uygun |
| Microsoft.Extensions.AI.Abstractions (geçişli) | 10.5.1 | MIT | Uygun |
| System.Net.ServerSentEvents (geçişli) | 10.0.1 | MIT | Uygun |
| SixLabors.ImageSharp | 4.1.4 | Six Labors Split License 1.0 (paket içi LICENSE, 2026-11-27; Apache/MIT değil, ADR-008 kapsamında ticari koşul riski) | Kullanılmaz (ADR-008, ADR-021: sunucuda görsel çözülmez) |

## Lisans denetimi (F4 mobil, 2026-11-27)

Kaynak: `npm view <paket>@<sürüm> license`, Google Maven POM.

| Paket | Lisans | Karar |
| --- | --- | --- |
| F4'te eklenen tüm npm paketleri (yukarıdaki Mobil tablosu) | MIT | Uygun |
| @expo-google-fonts/plus-jakarta-sans | MIT AND OFL-1.1 (yazı tipi) | Uygun; OFL yazı tipinin uygulamayla paketlenmesine izin verir |
| androidx.credentials 1.6.0 | Apache-2.0 (AOSP) | Uygun |
| com.google.android.libraries.identity.googleid 1.2.0 | Android Software Development Kit License | Uygun (Google Play Services ile aynı SDK lisansı) |
| F5: androidx.compose (BOM 2026.09.00), lifecycle 2.11.1, savedstate 1.5.0, core 1.19.1 | Apache-2.0 (AOSP) | Uygun |
| F5: junit 4.13.2 (yalnızca test) | EPL-1.0 | Uygun (pakete girmez) |

npm audit (F4 sonrası): 22 orta (minimatch GHSA-g3hv-75wg-m249, glob GHSA-3g3m-2fjr-6pw4; jest ve Expo CLI zinciri, çalışma zamanına girmez), yüksek/kritik yok; CI `--audit-level=high` geçer.
