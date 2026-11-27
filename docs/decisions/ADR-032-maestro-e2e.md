# ADR-032: Maestro ile E2E
Tarih: 2026-11-27 | Durum: Kabul

**Bağlam:** F5 Maestro E2E ister; overlay ve MediaProjection onayı sistem arayüzüdür (RN test araçları göremez). Giriş için dev bypass yok (gerçek Google girişi).
**Karar:** `mobile/.maestro/` YAML akışları; seçici olarak RN `testID` (Android resource-id) ve overlay için TalkBack etiketleri/metinler (tr|en). Girişsiz akışlar (yaş kapısı yetişkin/18 altı kilit kalıcılığı) varsayılan; `requires-auth` etiketli akışlar (baloncuk oturumu, ayarlar dili) elle girişten sonra çalıştırılır. Overlay ve bildirim izinleri `adb` ile önceden verilir (README). CI'da emülatör işi yok (süre/maliyet); F8'de değerlendirilir.
**Alternatif:** Detox (overlay/sistem penceresi desteği zayıf, native derleme kurulumu ağır); Appium (daha fazla altyapı); UiAutomator Kotlin testleri (yalnızca native kısım).
