#!/usr/bin/env bash
# DAST (ZAP) ve yük testi (k6) için yerel/CI API ortamı (F8, ADR-045): geçici SQL Server + Redis + API imajı.
# Kullanım: infra/dast/start-api.sh [imaj] [port]   Durdurma: infra/dast/stop-api.sh
# Development ortamı: geçici anahtarlar, Play Integrity kapalı, OpenAPI açık. Gerçek sır yok; SA parolası her koşuda rastgele.
set -euo pipefail
IMAGE="${1:-copcatan-api:ci}"
PORT="${2:-8080}"
SQL_IMAGE="mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04"
REDIS_IMAGE="redis:8.12.0-alpine"
PW="Dast-$(openssl rand -hex 12)Aa1"
CS="Server=dast-sql;Database=copcatan;User Id=sa;Password=${PW};TrustServerCertificate=True;Encrypt=True"

docker network create dast >/dev/null 2>&1 || true
docker run -d --rm --name dast-sql --network dast -e ACCEPT_EULA=Y -e "MSSQL_SA_PASSWORD=${PW}" "$SQL_IMAGE" >/dev/null
docker run -d --rm --name dast-redis --network dast "$REDIS_IMAGE" >/dev/null

for _ in $(seq 1 60); do
  if docker exec dast-sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$PW" -Q "SELECT 1" >/dev/null 2>&1; then break; fi
  sleep 2
done

env_args=(-e ASPNETCORE_ENVIRONMENT=Development -e "ConnectionStrings__Copcatan=${CS}" -e "ConnectionStrings__Redis=dast-redis:6379"
  -e Serilog__MinimumLevel__Default=Warning)
docker run --rm --network dast "${env_args[@]}" "$IMAGE" migrate >/dev/null
docker run -d --rm --name dast-api --network dast -p "127.0.0.1:${PORT}:8080" "${env_args[@]}" "$IMAGE" >/dev/null

for _ in $(seq 1 60); do
  if curl -fs "http://127.0.0.1:${PORT}/health/ready" >/dev/null; then echo "API hazır: http://127.0.0.1:${PORT}"; exit 0; fi
  sleep 1
done
echo "API hazır olmadı" >&2
docker logs dast-api | tail -n 30 >&2
exit 1
