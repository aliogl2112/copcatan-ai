# infra

IaC (Bicep veya Terraform), Docker ve dağıtım tanımları. Bulut varsayılanı Azure, AB bölgesi. İçerik F1 ve F8 fazlarında eklenir.

| Yol | İçerik |
| --- | --- |
| `dast/start-api.sh`, `dast/stop-api.sh` | Geçici SQL + Redis + API (Development) ortamı; ZAP ve k6 için (ADR-045) |
| `dast/zap-rules.tsv` | ZAP kural istisnaları (gerekçeli) |
| `k6/api.js` | LLM dışı uçların yük testi; `PROFILE=smoke` (CI) veya `peak` (staging, onayla) |

Yerel: `bash infra/dast/start-api.sh copcatan-api:local 8080`, sonra `k6 run -e BASE_URL=http://127.0.0.1:8080 infra/k6/api.js`, bitince `bash infra/dast/stop-api.sh`.
