# Maestro E2E akışları (ADR-032)

Maestro kurulu olmalı (https://maestro.mobile.dev, Java 17+). Debug derleme emülatörde açık olmalı (`npm run android`).

```
maestro test .maestro                          # girişsiz akışlar (yaş kapısı)
maestro test --include-tags requires-auth .maestro   # girişli akışlar
```

Girişli akışlar (`requires-auth`) gerçek Google girişi gerektirir; dev bypass yoktur. Önce uygulamada elle giriş yap.
Overlay izni akış içinde verilemez (sistem ayarı); bir kez:

```
adb shell appops set ai.copcatan.app SYSTEM_ALERT_WINDOW allow
adb shell pm grant ai.copcatan.app android.permission.POST_NOTIFICATIONS
```

`overlay-session.yaml` debug önizleme kaynağını kullanır (ADR-030); gerçek öneri ucu bağlanınca metin kontrolleri aynı kalır.
