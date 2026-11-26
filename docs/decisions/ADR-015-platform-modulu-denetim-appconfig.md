# ADR-015: Platform modülü (AuditLogs, AppConfig)
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** F1'de ertelenen `AuditLogs` (§8: PII'siz giriş, abonelik, silme, yetki hatası kaydı) ve `AppConfig` (§5: kill-switch, model/kota ayarı) tüm modüllerin kullandığı tablolar; ADR-009 gereği her tablo bir modülün şemasında olmalı.
**Karar:** Altıncı modül `Platform` (şema `platform`, Domain/Application/Infrastructure). Sözleşmeler BuildingBlocks'ta (`IAuditLog`, `IAppConfig`), uygulama Platform'da; diğer modüller Platform'a referans vermez. Denetim satırı: zaman, olay türü, sonuç, iç `UserId`/`DeviceId`, sabit neden kodu (`[a-z0-9._]`, domain zorlar), trace id. E-posta, IP, token, cihaz tanımlayıcısı yazılmaz. Denetim yazılamazsa istek düşmez, Error loglanır. AppConfig okumaları 30 sn bellek önbelleği. Tarih bazlı partition F8'de.
**Alternatif:** Identity modülüne koymak (abonelik olayları modül sınırını deler); BuildingBlocks'ta DbContext (ADR-009 ile çelişir).
