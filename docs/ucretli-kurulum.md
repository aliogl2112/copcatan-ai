# Ücretli kurulum kontrol listesi

Tüm ücretli/dış hizmet ayarları tek yerde. Değer yazılmaz; sırlar yalnızca Key Vault / user-secrets / CI gizlisinde.
Üretimde zorunlu ayar eksikse API açılışta adıyla hata verir; `COPCATAN_RELEASE=1` ile mobil derleme eksikte durur (ADR-059).

**Ad kuralı:** yapılandırma `A:B:C` → ortam değişkeni `A__B__C` → Key Vault sırrı `A--B--C`. Key Vault sırrı Container App'e
`infra/bicep/main.bicep` `additionalSecrets` parametresiyle bağlanır (`{ name, env, secret }`; `Ai--ApiKey` ve
`ConnectionStrings--Redis` zaten bağlı). Dizi öğeleri `:0:`, `:1:` (ör. `Jwt__SigningKeys__0__Kid`).

## 1. Google Cloud ve Play Console

| # | Ayar / sır | Nerede | Nereden | ADR |
|---|---|---|---|---|
| 1.1 | `GoogleAuth:ClientIds:0` | KV `GoogleAuth--ClientIds--0` (sır değil, env de olur) | Google Cloud > Kimlik bilgileri > Web client ID (`copcatan-backend`) | 014, 025 |
| 1.2 | `EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID` | mobil derleme ortamı | 1.1 ile aynı Web client ID | 014, 025 |
| 1.3 | Android OAuth client (release SHA-1) | Google Cloud | Play Console > Uygulama imzalama anahtarı SHA-1; debug client'tan ayrı eklenir | 014, 025 |
| 1.4 | `EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER` | mobil derleme ortamı | Google Cloud proje numarası (Play Console > Uygulama bütünlüğü'ne bağlanan proje) | 016 |
| 1.5 | `PlayIntegrity:ServiceAccountJson` | KV `PlayIntegrity--ServiceAccountJson` (isteğe bağlı; boşsa ADC/workload identity) | Google Cloud servis hesabı anahtarı, Play Integrity API etkin | 016 |
| 1.6 | `PlayIntegrity:PackageName`, `Mode=Enforce` | appsettings.json (hazır) | Değişmez; Production'da `Enforce` zorunlu | 016 |
| 1.7 | Play ürünleri `credits_50/150/500/1000` | Play Console | Tüketilebilir ürün kimlikleri `Credits:Packages` ile birebir; fiyat yalnızca Play'de | 038 |
| 1.8 | `Credits:ServiceAccountJson` | KV `Credits--ServiceAccountJson` (isteğe bağlı; boşsa ADC) | Play Console > API erişimi'nde yetkilendirilen servis hesabının JSON'u (Play Developer API) | 037, 038 |
| 1.9 | `Credits:Rtdn:Audience` | env / KV `Credits--Rtdn--Audience` (Production'da zorunlu) | Pub/Sub push aboneliğinde OIDC audience (genelde RTDN uç adresi) | 037 |
| 1.10 | `Credits:Rtdn:ServiceAccountEmail` | env / KV `Credits--Rtdn--ServiceAccountEmail` (Production'da zorunlu) | Push aboneliğinin imzaladığı servis hesabı e-postası | 037 |
| 1.11 | RTDN konusu + push aboneliği | Google Cloud Pub/Sub, Play Console > Para kazanma kurulumu | Konu oluştur, `google-play-developer-notifications@system.gserviceaccount.com`'a yayın izni, dead-letter önerilir | 037 |
| 1.12 | Lisans test kullanıcısı | Play Console > Ayarlar > Lisans testi | Gerçek ödeme olmadan satın alma denemesi | 038 |

Not: PROGRESS'teki `Subscriptions:ServiceAccountJson` / `Subscriptions:Rtdn:*` adları eskidir; doğru bölüm `Credits:`.

## 2. Azure (infra/bicep, ADR-046)

| # | Ayar / sır | Nerede | Nereden | ADR |
|---|---|---|---|---|
| 2.1 | `COPCATAN_API_IMAGE`, `COPCATAN_SQL_ADMIN_GROUP_NAME`, `COPCATAN_SQL_ADMIN_GROUP_ID` | dağıtım kabuğu env (bicepparam `readEnvironmentVariable`) | ACR imaj etiketi; Entra ID SQL yönetici grubu adı ve object ID | 046 |
| 2.2 | SKU / replika | `main.staging.bicepparam`, `main.prod.bicepparam` | **İlk yayında staging boyutuyla başlanabilir** (prod: SQL GP_Gen5_8, Redis B5, minReplicas 3; yük görünce büyüt) | 046 |
| 2.3 | `ConnectionStrings:Copcatan` | Bicep üretir (managed identity, sır yok) | Otomatik | 046 |
| 2.4 | `ConnectionStrings:Redis` | KV `ConnectionStrings--Redis` (bağlı) | Azure Managed Redis bağlantı dizgesi | 016, 046 |
| 2.5 | `ConnectionStrings:ServiceBus` | KV `ConnectionStrings--ServiceBus` (isteğe bağlı; yoksa süreç içi outbox) | Service Bus ad alanı | 057 |
| 2.6 | `FieldEncryption:KeyVaultKeyId` | bicepparam `fieldEncryptionKekId` | KV'de RSA anahtarı (KEK) oluştur, anahtar kimliği URI'si | 013 |
| 2.7 | `FieldEncryption:DataKeys:0:Version`, `:WrappedKey`, `FieldEncryption:WrappedBlindIndexKey`, `ActiveKeyVersion` | KV `FieldEncryption--DataKeys--0--WrappedKey` vb. + `additionalSecrets` | `dotnet Copcatan.Api.dll generate-data-key` (KEK ile sarılmış çıktı) | 013 |
| 2.8 | `Jwt:SigningKeys:0:Kid`, `:PrivateKeyPem`, `Jwt:ActiveKid` | KV `Jwt--SigningKeys--0--PrivateKeyPem` vb. | ES256 (P-256) özel anahtar PEM, yerelde üret | 014 |
| 2.9 | `Jwt:Issuer` | appsettings.json (`https://api.copcatan.ai`) | Alan adı `copcatanai.com` ise env ile güncelle (yalnızca kimlik dizgesi) | 014 |
| 2.10 | `Envelope:Keys:0:Kid`, `:PrivateKeyPem`, `Envelope:ActiveKid` | KV `Envelope--Keys--0--PrivateKeyPem` vb. | ECDH P-256 özel anahtar, PKCS#8 PEM | 019, 053 |
| 2.11 | `Envelope:SigningKeyPem` | KV `Envelope--SigningKeyPem` | ES256 imza özel anahtarı (PKCS#8 PEM); genel yarısı 5.3 | 019, 053 |
| 2.12 | `Suggestions:ContextToken:Keys:0:Kid`, `:Key`, `ActiveKid` | KV `Suggestions--ContextToken--Keys--0--Key` vb. | Rastgele 32 bayt AES-256 anahtarı (base64) | 020 |
| 2.13 | `Network:TrustForwardedHeaders=true` | Bicep (hazır) | Otomatik | 046 |

## 3. Alan adı (copcatanai.com)

| # | Ayar | Nerede | Nereden | ADR |
|---|---|---|---|---|
| 3.1 | API özel alanı (ör. `api.copcatanai.com`) + yönetilen sertifika | Container App > Özel alanlar, DNS CNAME/TXT | Alan adı kayıt firması DNS paneli | 046 |
| 3.2 | `COPCATAN_API_PINS` (en az 2: birincil + yedek) | mobil derleme ortamı | `openssl` ile sertifika genel anahtarının SPKI SHA-256'sı (base64); yedek farklı anahtar | 044 |
| 3.3 | `COPCATAN_PIN_EXPIRATION` (YYYY-MM-DD) | mobil derleme ortamı | Sertifika yenileme planına göre tarih | 044 |
| 3.4 | Gizlilik politikası / hesap silme URL'leri | Play Console > Uygulama içeriği | Alan adındaki yayınlanmış sayfalar | 047, 051 |

## 4. Anthropic

| # | Ayar / sır | Nerede | Nereden | ADR |
|---|---|---|---|---|
| 4.1 | `Ai:ApiKey` | KV `Ai--ApiKey` (bağlı) | Anthropic Console > API Keys | 017 |
| 4.2 | `ANTHROPIC_API_KEY` | yerel kabuk (yalnızca eval, ücretli, onayla) | Aynı ya da ayrı kısıtlı anahtar | 018 |
| 4.3 | `Ai:PrimaryModel`, `FallbackModel`, `Profile:NotesModel` | appsettings.json (hazır) | `docs/versions.md` | 017 |

## 5. Mobil yayın derlemesi

| # | Ayar | Nerede | Nereden | ADR |
|---|---|---|---|---|
| 5.1 | `COPCATAN_RELEASE=1` | yayın derleme ortamı | Eksik ayarda derlemeyi durdurur (`plugins/releaseConfig.js`) | 059 |
| 5.2 | `EXPO_PUBLIC_API_BASE_URL` (https) | mobil derleme ortamı | 3.1'deki API adresi | 044 |
| 5.3 | `EXPO_PUBLIC_ENVELOPE_SIGNING_KEY` | mobil derleme ortamı | 2.11 özel anahtarının genel anahtarı, SPKI DER → base64url | 053 |
| 5.4 | `EXPO_PUBLIC_PLAY_INTEGRITY`, `EXPO_PUBLIC_SUGGESTION_SOURCE` | tanımlama | Yayında boş bırak (yalnızca yerel geliştirme) | 053 |
| 5.5 | Yükleme anahtarı (upload keystore) | yerel güvenli depo, Play App Signing | `keytool`; commit edilmez | — |

## 6. Doğrulama sırası

1. Staging: `az deployment group create ... main.staging.bicepparam`; açılış logunda `OptionsValidationException` yoksa ayarlar tam.
2. `dotnet Copcatan.Api.dll migrate` (ADR-009), sonra API; `/health/ready` yeşil.
3. Mobil: `COPCATAN_RELEASE=1` ile prebuild/derleme, `npm run check:manifest`.
4. Lisans test kullanıcısıyla satın alma + RTDN iade denemesi; sonra Production.
