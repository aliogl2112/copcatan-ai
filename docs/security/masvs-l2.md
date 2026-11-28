# MASVS L2 ve API güvenliği kontrol listesi

Kapsam: Android uygulaması (`mobile/`) ve API (`backend/`). Standartlar: OWASP MASVS v2 (L2 profili), ASVS L2, API Security Top 10 (2023), LLM Top 10 (PRODUCT_PROMPT §8). Durum: **Var** (uygulandı ve test/CI ile kanıtlı), **Kısmen**, **Açık** (yapılacak). Son gözden geçirme: 2026-11-27 (F8).

## MASVS-STORAGE

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Hassas veri güvenli depoda | Var | Token ve kurulum kimliği Keystore destekli SecureStore (ADR-024); refresh token native'e geçmez, access token overlay'de yalnızca bellekte (ADR-030) |
| Ekran görüntüsü diske/loga yazılmaz | Var | Kare yalnızca bellekte, `CapturedImage.close()` baytları sıfırlar (ADR-027); sunucuda DB/Redis/disk/logda kalmadığını kanıtlayan entegrasyon testi (ADR-021) |
| Yedekten veri sızmaz | Var | `allowBackup=false`, release manifest denetimi (ADR-044) |
| Loglarda PII yok | Var | Mobil: `no-console` (yalnız warn/error); API: SensitiveDataRedactor (ADR-010) |

## MASVS-CRYPTO

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Standart, güncel algoritmalar | Var | AES-256-GCM, ECDH P-256 + HKDF, ES256, SHA-256 HMAC blind index (ADR-013, 014, 019, 020) |
| Anahtar yönetimi | Kısmen | Kod Key Vault + rotasyon (`kid`) destekli; Key Vault kurulumu infra'da açık (PROGRESS) |
| Rastgelelik | Var | `RandomNumberGenerator`; nonce/IV her işlemde yeni |

## MASVS-AUTH

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Sunucu tarafı kimlik ve yetki | Var | Google ID token sunucuda doğrulanır, varsayılan-reddet + sahiplik (ADR-014); IDOR testleri |
| Oturum ömrü ve iptal | Var | Kısa ömürlü access JWT, dönen refresh, yeniden kullanımda aile iptali |
| Kritik işlemde ek doğrulama | Var | Play Integrity standard request, istek özetine bağlı nonce (ADR-016) |

## MASVS-NETWORK

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Yalnızca TLS, cleartext yok | Var | Network security config, `usesCleartextTraffic=false`; debug'da yalnızca localhost (ADR-044) |
| Sertifika pinleme | Kısmen | API alanına SPKI pin-set + yedek + son kullanma (ADR-044); pinler API alanı kurulunca girilecek, uzaktan kill-switch açık iş |
| Hassas yükte uçtan uca şifreleme | Var | Ekran görüntüsü ve öneriler için uygulama katmanı zarf şifrelemesi (ADR-019) |

## MASVS-PLATFORM

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Dışa açık bileşen minimumu | Var | Allow-list CI'da (MainActivity + izinle korunan 2 kütüphane bileşeni) (ADR-044) |
| İzin minimumu | Var | Yasak izin denetimi (ADR-031); erişilebilirlik servisi yok |
| Tapjacking koruması | Var | Overlay pencerelerinde `filterTouchesWhenObscured` (ADR-027) |
| WebView / HTML çıktısı yok | Var | LLM çıktısı yalnızca düz metin (`BasicText`, RN `Text`) |
| Derin bağlantı doğrulama | Açık | `copcatan://` şeması var; App Links doğrulaması alan adıyla birlikte (F9) |

## MASVS-CODE

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Bağımlılık açıkları | Var | npm audit, NuGet vulnerable, Trivy + SBOM, Dependabot (cooldown) (ADR-007) |
| Girdi doğrulama | Var | Allow-list doğrulama, parametreli SQL, görsel başlık doğrulama, gövde limitleri |
| Release'te debug kapalı | Var | `debuggable` denetimi, R8 açık |

## MASVS-RESILIENCE

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Kök/emülatör/yeniden paketleme sinyali | Var | Play Integrity kararları sunucuda (ADR-016) |
| Kod karartma | Var | R8 (`android.enableMinifyInReleaseBuilds`), Hermes bytecode |
| Cihaz geri çağırma (fabrika ayarı) | Açık | Play Integrity device recall (F9) |

## MASVS-PRIVACY

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| Veri minimizasyonu | Var | Ekran, karşı tarafın mesajları, tahmini yaş, profil notları saklanmaz (§8, ADR-039/042) |
| Açık rıza | Kısmen | Ekran yakalama tam ekran açıklaması ve sürümlü onay; KVKK rıza kaydının sunucu kontrolü açık (PROGRESS) |
| Kullanıcı kontrolü ve silme | Kısmen | Hesap silme isteği var; 30 gün kalıcı silme job'ı F9 |

## API (ASVS L2, API Top 10, LLM Top 10)

| Kontrol | Durum | Kanıt / not |
| --- | --- | --- |
| API1 BOLA / API5 BFLA | Var | Sahiplik kontrolleri, token kullanıcı + cihaz AAD'li (context/profile token) |
| API4 kaynak tüketimi | Var | Rate limit (kullanıcı/cihaz), gövde limitleri, LLM bulkhead + 429/Retry-After, günlük sınır |
| API8 yanlış yapılandırma | Var | Güvenlik başlıkları (HSTS, CSP, nosniff, frame-ancestors), CORS kapalı, OpenAPI yalnızca Development |
| DAST | Var | ZAP API taraması CI'da, bulguda kırılır (ADR-045); kimlikli ZAP taraması security.yml'e eklendi (ADR-056), CI'da ilk koşusu bekleniyor |
| Yük ve p95 | Kısmen | k6 duman testi CI'da; pik profili ve otomatik ölçekleme staging'de (onay ve maliyet) |
| LLM01 prompt enjeksiyonu | Var | Ekran metni güvenilmez veri, etiket kaçışı, şema doğrulama, red-team seti |
| LLM02/06 hassas veri / aşırı yetki | Var | Modelin araç/ağ/sır erişimi yok; çıktı sunucuda doğrulanır |
| LLM04 hizmet reddi / maliyet | Var | Bulkhead, kill-switch, hak defteri, adil kullanım |
