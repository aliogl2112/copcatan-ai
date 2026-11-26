# Sürümler

Kontrol tarihi: **2026-11-26**. Sürüm numarası hafızadan yazılmaz; her satır resmi kaynak veya paket kayıt defteri (npm, NuGet, PyPI, GitHub) sorgusuyla doğrulandı. Güncellerken tarihi ve kaynağı da güncelle.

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

## Android / Google Play

| Bileşen | Sürüm | Not | Kaynak |
| --- | --- | --- | --- |
| targetSdk | **36** (Android 16) | 31.08.2026'dan beri yeni uygulama ve güncellemeler için zorunlu. Ağustos 2027'de 37 bekleniyor | [Play Console: hedef API seviyesi](https://support.google.com/googleplay/android-developer/answer/11926878?hl=en), [Android Developers Blog](https://developer.android.com/blog/posts/google-play-adaptive-quality-standards) |
| Play Billing Library | **9.1.0** (en az 8 zorunlu) | 9.0.0'da Play Store engelliyken yanıt kodu `BILLING_UNAVAILABLE` oldu | [Billing sürüm notları](https://developer.android.com/google/play/billing/release-notes), [PBL 9 geçiş](https://developer.android.com/google/play/billing/migrate-gpblv9) |
| AGP / Gradle / Kotlin | Expo SDK 58 prebuild şablonu | Expo'nun sabitlediği sürümler kullanılır, elle yükseltilmez | `npx expo prebuild` çıktısı (F5) |

## Backend

| Bileşen | Sürüm | Not | Kaynak |
| --- | --- | --- | --- |
| .NET | **10 (LTS)**, `net10.0` | .NET 11 STS (2 yıl). Destek sonu 14.11.2028. Yerelde SDK 11.0.100 var; `global.json` `rollForward: latestMajor` ile net10.0 derler | [.NET destek politikası](https://dotnet.microsoft.com/en-us/platform/support/policy), [Releases and support](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support), [.NET 11 duyurusu](https://devblogs.microsoft.com/dotnet/announcing-dotnet-11/) |
| EF Core | **10.0.x** (son: 10.0.15) | Runtime ile aynı ana sürüm. 11.0.0 net11 içindir | [NuGet: Microsoft.EntityFrameworkCore](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore) |
| SQL Server | **2025 (17.x)** | GA 18.11.2025; Linux CU 7 (17.0.4065.4). Bulutta Azure SQL | [SQL Server 2025 GA](https://techcommunity.microsoft.com/blog/sqlserver/sql-server-2025-is-now-generally-available/4470570), [Sürüm notları](https://learn.microsoft.com/en-us/sql/sql-server/sql-server-2025-release-notes) |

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
