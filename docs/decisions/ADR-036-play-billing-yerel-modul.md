# ADR-036: Play Billing istemcisi yerel Expo modülü (Billing Library 9.1.0)
Tarih: 2026-11-27 | Durum: Kabul

**Bağlam:** §7 `react-native-iap` veya özel TurboModule diyor; New Architecture zorunlu, yalnızca Android, tek ürün (`cop_premium`) ve 3 base plan.
**Karar:** `mobile/modules/billing` yerel Expo modülü (Expo Modules API, New Architecture'da TurboModule olarak çalışır), `com.android.billingclient:billing:9.1.0` (docs/versions.md). Yüzey küçük: `getPlans` (ProductDetails'ten base plan + deneme offer'ı + biçimlenmiş fiyat), `purchase` (offerToken + `obfuscatedAccountId`), `queryActivePurchases` (geri yükleme), satın alma sonuçları olay olarak. Acknowledge istemcide değil sunucuda (Play Developer API) yapılır; fiyat ve kart bilgisi uygulamada üretilmez/saklanmaz. Mevcut F4/F5 yerel modül düzeniyle aynı (ADR-025, ADR-027).
**Alternatif:** `react-native-iap` 14+ (Nitro + OpenIAP katmanı, iOS/çok mağaza soyutlaması gereksiz, ek bağımlılık zinciri ve sürüm takibi); `expo-iap` (aynı OpenIAP zinciri).
