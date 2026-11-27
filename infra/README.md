# infra

IaC (Bicep veya Terraform), Docker ve dağıtım tanımları. Bulut varsayılanı Azure, AB bölgesi. İçerik F1 ve F8 fazlarında eklenir.

| Yol | İçerik |
| --- | --- |
| `dast/start-api.sh`, `dast/stop-api.sh` | Geçici SQL + Redis + API (Development) ortamı; ZAP ve k6 için (ADR-045) |
| `dast/zap-rules.tsv` | ZAP kural istisnaları (gerekçeli) |
| `bicep/main.bicep`, `bicep/main.{staging,prod}.bicepparam` | Azure altyapısı (ADR-046): VNet, Container Apps + ölçek kuralları, SQL, Key Vault, Managed Redis, özel uç noktalar. Dağıtım: `az deployment group create -g <rg> -f infra/bicep/main.bicep -p infra/bicep/main.staging.bicepparam` (ücretli, onayla) |
| `k6/api.js` | LLM dışı uçların yük testi; `PROFILE=smoke` (CI) veya `peak` (staging, onayla) |

Yerel: `bash infra/dast/start-api.sh copcatan-api:local 8080`, sonra `k6 run -e BASE_URL=http://127.0.0.1:8080 infra/k6/api.js`, bitince `bash infra/dast/stop-api.sh`.
