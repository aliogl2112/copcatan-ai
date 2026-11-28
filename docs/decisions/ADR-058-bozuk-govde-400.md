# ADR-058: Bozuk istek gövdesi 500 değil 400

**Tarih:** 2026-11-28 | **Durum:** Kabul

**Bağlam:** Kimlikli ZAP taraması (ADR-056) `/v1/me/preferences`, `/v1/me/consents`, `/v1/suggestions/feedback`, `/v1/suggestions/reports` uçlarında 111 kez 500 buldu. Neden: Development'ta minimal API `ThrowOnBadRequest=true`; bozuk/yanlış tipte JSON `BadHttpRequestException` fırlatır, `UseExceptionHandler` bunu 500'e çevirir. Production'da 400 dönüyordu ama `code` alanı yoktu; ortamlar farklı davranıyordu.

**Karar:** `AddCopcatanBadRequestHandling` (BuildingBlocks/Http): `ThrowOnBadRequest` her ortamda true, tek `IExceptionHandler` `BadHttpRequestException`'ı kendi 4xx koduyla problem+json `invalid_request` olarak yazar (istisna metni yanıta girmez). İstek logu exception handler'ın dışına alındı; bu istekler 500/Error değil son durum koduyla loglanır.

**Alternatif:** `ThrowOnBadRequest=false` (StatusCodePages genel problem döner, `code` yok); her uçta gövdeyi elle `JsonDocument` ile okumak (tekrar, dağınık).
