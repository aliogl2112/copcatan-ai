# ADR-007: GitHub Actions CI ve güvenlik tarayıcıları
Tarih: 2026-11-26 | Durum: Kabul

**Bağlam:** Prompt §8 tedarik zinciri: lockfile, Dependabot, npm audit, dotnet vulnerable, CodeQL, gitleaks, Trivy, SBOM. Repo private ve GitHub Advanced Security (GHAS) yok; private repoda CodeQL kod taraması GHAS ister.
**Karar:** `ci.yml`: repo kontrolleri (yasak desen + betik testleri), mobil (lint, typecheck, jest), backend (proje varsa locked restore, build, test). `security.yml` (push, PR, haftalık): gitleaks tüm geçmiş (Docker imajı, lisans gerektirmez), **Semgrep CE `p/default` CodeQL yerine SAST**, Trivy fs (vuln+secret+misconfig, HIGH/CRITICAL) + CycloneDX SBOM artefaktı, `npm audit --audit-level=high`, `dotnet list package --vulnerable`. Dependabot: actions, npm (kök, mobil; Expo SDK paketleri yalnızca yama), nuget. Tüm action'lar commit SHA, imajlar digest ile sabit; `permissions: contents: read`, `persist-credentials: false`. Path filtresi yok: işler kısa, ek action gerektirmez.
**Alternatif:** CodeQL (GHAS lisansı veya public repo gerekir; alınırsa Semgrep'in yanına eklenir); gitleaks-action (organizasyonlarda lisans ister).
