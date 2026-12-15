# çöpçatan.ai: Claude çalışma kılavuzu

Android'e özel AI sohbet/fotoğraf/profil cevap asistanı. Kullanıcı yüzen baloncuğa dokunur, seçenekleri belirleyip Üret'e basar; uygulama ekranı okur, 3 cevap önerir (Arkadaşça, Flörtöz, Cüretkar) ve ton düzeltme sunar. Kullanıcı mesaj hakkı (kredi paketi) satın alır, abonelik yok. Mesajı kullanıcı gönderir, uygulama göndermez.

Ürünün tek doğruluk kaynağı: `docs/PRODUCT_PROMPT.md`. Tamamını okuma. Gereken bölümü bul: `grep -n "^## " docs/PRODUCT_PROMPT.md`, sonra yalnızca o bölümü `offset/limit` ile oku.

## 1. Oturum protokolü (hafıza, en önemli bölüm)

Kullanıcıya geçmişi tekrar anlattırma. Bilgi eksikse sırayla şuraya bak: `docs/PROGRESS.md`, `docs/decisions/`, `git log`.

**Oturum başında (bu sırayla, başka bir şey okumadan):**
1. `docs/PROGRESS.md` içindeki "Şu an" ve "Sıradaki" bölümleri.
2. `git status` ve `git log --oneline -15`.
3. Görev hangi fazdaysa yalnızca ilgili `PRODUCT_PROMPT.md` bölümü.

**Çalışırken:** Her mimari karar için `docs/decisions/ADR-NNN-kisa-ad.md` yaz (en fazla 10 satır: bağlam, karar, alternatif).

**Her adım sonunda ve oturum bitmeden:** `docs/PROGRESS.md` dosyasını güncelle, sonra commit + push. Oturum ani kesilebilir, bu yüzden "sonra yazarım" deme.

`docs/PROGRESS.md` biçimi (150 satırı geçmesin; eski "Yapıldı" kayıtlarını `docs/progress-archive/YYYY-MM.md` dosyasına taşı):

```
# İlerleme
## Şu an
Faz: F3 AI motoru | Dal: feat/f3-ai-engine | Son commit: <hash> <mesaj>
Üzerinde çalışılan: <tek satır>
## Sıradaki (öncelik sırasıyla)
1. ...
## Yapıldı (en yeni üstte)
- 2026-11-26 F3: refine endpoint + context_token, testleri geçti (abc1234)
## Açık sorular / kullanıcıdan beklenenler
- ...
## Tuzaklar (tekrar düşülmesin)
- ...
```

## 2. Token tasarrufu

- Büyük dosyayı baştan sona okuma: `Grep`, `Glob`, `offset/limit` kullan.
- Aynı dosyayı tekrar okuma. Yazdığın dosyayı doğrulamak için yeniden okuma, derleme ve test çıktısına güven.
- Komut çıktısını kırp: `| tail -n 30`, `--quiet`, testte yalnızca başarısızları göster.
- `node_modules`, `bin`, `obj`, `android/build`, `.expo`, `dist`, `coverage`, `*.lock` içeriğini okuma ve listeleme. F0'da `.claude/settings.json` içinde `permissions.deny` ile `Read` yasağı olarak tanımla.
- Alt ajan (`Agent`) yalnızca kullanıcı isterse veya gerçekten geniş bir tarama gerekiyorsa; dönen sonucu kısa özetle.
- Önce kısa plan, sonra hedefli `Edit`. Dosyayı baştan yazma, uzun kodu sohbete yapıştırma.
- Bağlam dolmaya başlayınca (yaklaşık %60) `docs/PROGRESS.md` güncelle ve kullanıcıya `/compact` veya yeni oturum öner. Faz bitince yeni oturum başlat.
- Yanıtların kısa olsun: ne yaptın, ne kaldı. Adım adım anlatma.

## 3. Değişmez kurallar (ZORUNLU, esnetme)

**Ürün**
- Yalnızca 18+. Yaş kapısı girişten önce. Reşit olmayan kullanıcıya veya karşı tarafa öneri üretilmez.
- Cinsel olarak açık metin üretme. "Flörtöz" imalı seviyede kalır (Google Play politikası).
- Karşı taraf rahatsızsa flörtöz/cüretkar öneri yok, yalnızca toparlama; kesin dille konuşmak istemiyorsa hiç öneri yok, kullanıcı uyarılır (PRODUCT_PROMPT §4.8, ADR-033). Karar sunucuda uygulanır.
- Uygulama kendiliğinden analiz etmez, cevap yazmaz, mesaj göndermez, mesaj hakkı harcamaz. Baloncuğa dokunmak yalnızca paneli açar; hak ve token tüketimi yalnızca kullanıcı Üret'e basınca olur. Sohbet ekranı Üret'te okunur; Görsel modunda kare, kullanıcı Görsel'i seçince (veya panel Görsel seçiliyken açılınca) alınır, yalnızca bellekte panelde gösterilir ve kırpılabilir, panel kapanınca silinir (ADR-064).
- Erişilebilirlik servisi (AccessibilityService) kullanma.
- Ekran görüntüsü JS köprüsüne girmez, diske yazılmaz, sunucuda saklanmaz, loglanmaz.
- Kart bilgisi hiçbir yerde alınmaz, saklanmaz, loglanmaz. Ödeme yalnızca Google Play.
- Mesaj hakkı bakiyesi yalnızca sunucu defterinde (değişmez hareket kayıtları); istemciye güvenilmez. Yalnızca başarılı üretim hak düşer, maliyetler ve paket hakları config'ten gelir, koda sabit yazılmaz.

**Arayüz**
- Spinner yasak (`ActivityIndicator`, `CircularProgressIndicator`, `ProgressBar`). API beklerken her zaman `Skeleton`.
- Sabit metinler istemcide JSON'da (`src/i18n/locales/{tr,en}.json`). Apiden çeviri çekme. Dil değişince uygulama yeniden başlamaz.
- Her ekran açık ve koyu temada çalışır. Token'lar tek yerde. Tüm metinler çeviri anahtarıyla.
- LLM çıktısı arayüzde yalnızca düz metin (HTML/Markdown/WebView yok).

**Teknik**
- React Native New Architecture zorunlu. Uyumsuz paket kullanma. Yeni bağımlılık için ADR yaz.
- SQL yalnızca parametreli (EF Core/Dapper parametreleri). Zamanlar UTC (`datetimeoffset`).
- Sır, anahtar, token, `.env` commit edilmez.
- Sürüm numarasını hafızadan yazma, `docs/versions.md` dosyasına kaynakla işle.

## 4. Git

- Conventional Commits, açıklama Türkçe: `feat: refine endpoint eklendi`. Tür: `feat fix chore test docs refactor`.
- Her başarılı adım = bir commit + push. Derlenmeyen veya testi kırık kod commit edilmez.
- Faz başına dal: `feat/f3-ai-engine`. Faz bitince PR ve `v0.<faz>.0` etiketi.
- Commit öncesi kalite kapısı: lint, typecheck, test, gitleaks. Hepsi temiz olmadan commit yok.

## 5. Yapı ve komutlar

Monorepo: `/mobile` (Expo + RN), `/backend` (.NET, modüler monolit), `/infra`, `/docs`, `/design`, `/prompts` (`tr/`, `en/`).

Komutlar (F0, F1 ve F3.te doğrulandı, 2026-11-27):
```
kök:     npm install (husky hook'ları) | npm test (betik testleri) | npm run check:forbidden
mobile:  cd mobile && npm run android | npm run lint | npm run typecheck | npm test | npx expo install <pkt>
         npm run generate:native (overlay strings.xml + OverlayTokens.kt, ADR-029) | npm run check:manifest (önce gradlew :app:processReleaseMainManifest)
native:  cd mobile/android && ./gradlew :overlay:testDebugUnitTest :overlay:verifyNoSpinner (prebuild sonrası; worktree yolunda Kotlin derlemesi çalışır)
e2e:     cd mobile && maestro test .maestro (README: girişli akışlar --include-tags requires-auth)
backend: cd backend && dotnet build Copcatan.slnx | dotnet test --solution Copcatan.slnx (Docker açık olmalı) | dotnet run --project src/Api
db:      cd backend && dotnet tool restore && dotnet ef migrations add <Ad> -p src/Modules/<M>/Copcatan.<M>.Infrastructure -s src/Api -c <M>DbContext -o Persistence/Migrations
         uygula: dotnet run --project src/Api -- migrate (ADR-009; açılışta otomatik uygulanmaz)
docker:  docker build --build-context prompts=prompts -t copcatan-api backend   (prompt paketi adlandırılmış bağlamdan, ADR-018)
eval:    cd backend && dotnet run --project tools/Copcatan.Eval   (kuru koşu; gerçek model için `-- --run`, ücretli, ANTHROPIC_API_KEY ister)
güvenlik: gitleaks git --staged | gitleaks detect --source .
```
Pre-commit hook (`.husky/pre-commit`) gitleaks, yasak desen, değişen alanın lint/typecheck/test'ini çalıştırır; commit-msg Conventional Commits'i zorlar. CI: `.github/workflows/ci.yml`, `security.yml`.

## 6. Kod tarzı

- TypeScript strict, `any` yok. C# `nullable` açık, async uçtan uca.
- Her özellik testiyle birlikte gelir. Çalışan kodu gerekçesiz yeniden yazma.
- Yıkıcı veritabanı işlemleri (drop, truncate, geri alınamaz migration) için önce kullanıcıya sor.
- Belirsizlikte makul varsayım yap, ADR'ye yaz, devam et. Yalnızca ürünü bloke eden durumda dur ve sor.
