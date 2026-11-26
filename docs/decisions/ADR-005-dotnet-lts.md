# ADR-005: .NET 10 LTS hedefi
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** Prompt "güncel LTS" istiyor. 2026-11-26 itibarıyla .NET 10 LTS, .NET 11 STS (bkz. docs/versions.md). Geliştirici makinesinde yalnızca SDK 11.0.100 kurulu.
**Karar:** `TargetFramework=net10.0`, EF Core 10.0.x. `backend/global.json` `10.0.100` + `rollForward: latestMajor`: CI SDK 10 ile, yerel makine SDK 11 ile aynı hedefi derler. `LangVersion` sabitlenmez (TFM varsayılanı), böylece iki SDK aynı C# sürümünü kullanır. Uyarılar hata, NuGet audit açık, CI'da kilit dosyalı geri yükleme (`RestoreLockedMode`).
**Alternatif:** net11.0 (STS, destek süresi kısa ve LTS şartına aykırı); global.json'u tam 10.x'e kilitlemek (yerelde SDK 10 kurulumu gerekirdi).
