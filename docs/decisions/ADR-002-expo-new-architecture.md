# ADR-002: Expo SDK 58 + New Architecture, iskelet F0'da
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** RN New Architecture zorunlu; F5'te özel native kod (overlay, MediaProjection, TurboModule) gerekecek. CI'da lint/typecheck/test'in gerçek RN tipleriyle çalışması için F0'da uygulama iskeleti lazım.
**Karar:** `create-expo-app` blank-typescript şablonu F0'da `mobile/` altına kuruldu; F4 bunun üzerine Expo Router, tasarım sistemi ve i18n ekler. SDK 55'ten beri Legacy Architecture yok, `newArchEnabled` bayrağı gerekmez. Continuous Native Generation: `android/` `ios/` gitignore'da; native kod yerel Expo modülü + config plugin ile yazılır. `platforms: ["android"]`, `userInterfaceStyle: automatic`, predictive back açık. Paket adı `ai.copcatan.app` (Play'e ilk yüklemeden önce değiştirilebilir, sonra değişmez). Bağımlılıklar yalnızca `npx expo install` ile eklenir. Şablonun MIT LICENSE ve `.claude/settings.json` (plugin etkinleştirme) dosyaları silindi; `AGENTS.md` tutuldu.
**Alternatif:** Bare RN CLI (config plugin ekosistemi ve EAS yok); iskeleti F4'e bırakmak (F0 CI'ı boş kalırdı).
