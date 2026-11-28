# ADR-056: Kimlikli ZAP API taraması

**Tarih:** 2026-11-28 | **Durum:** Kabul

**Bağlam:** ADR-045'teki ZAP taraması yalnızca kimliksiz yüzeyi görüyordu. Gerçek giriş Google ID token'ı ister (gerçek hesap, dış servis); CI'da kullanılamaz.

**Karar:** Backend'e kod eklenmedi; mevcut `Jwt:SigningKeys` yapılandırması kullanıldı. `infra/dast/start-api.sh` `DAST_TOKEN_FILE` verilince koşuya özel P-256 anahtarı üretir (yalnızca bellekte, konteynere ortam değişkeniyle), 18+/koşul onaylı test kullanıcısını geçici SQL'e ekler, `infra/dast/mint-token.mjs` (Node crypto, bağımlılık yok) ile API biçiminde ES256 access token basar ve `/v1/me` 200 ile doğrular. ZAP'a `ZAP_AUTH_HEADER`/`ZAP_AUTH_HEADER_VALUE` (maskeli) ile verilir. Kimlikli taramada `DELETE /v1/me` OpenAPI'den çıkarılır (`auth-openapi.mjs`; kullanıcı silinince kapsam düşer). Production'da sahte anahtar yolu yok: anahtar yalnızca bu betikle, geçici konteynere verilir.

**Alternatif:** Development'ta sahte Google doğrulayıcı veya test token ucu (üretim koduna saldırı yüzeyi ekler); gerçek test hesabı (sır, dış bağımlılık).
