#!/usr/bin/env bash
# DAST (ZAP) ve yük testi (k6) için yerel/CI API ortamı (F8, ADR-045): geçici SQL Server + Redis + API imajı.
# Kullanım: infra/dast/start-api.sh [imaj] [port]   Durdurma: infra/dast/stop-api.sh
# Kimlikli tarama (ADR-056): DAST_TOKEN_FILE verilirse koşuya özel JWT anahtarı üretilir (yalnızca bellekte),
# test kullanıcısı doğrudan veritabanına eklenir ve onun access token'ı bu dosyaya yazılır.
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
  if MSYS_NO_PATHCONV=1 docker exec dast-sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$PW" -Q "SELECT 1" >/dev/null 2>&1; then break; fi
  sleep 2
done

env_args=(-e ASPNETCORE_ENVIRONMENT=Development -e "ConnectionStrings__Copcatan=${CS}" -e "ConnectionStrings__Redis=dast-redis:6379"
  -e Serilog__MinimumLevel__Default=Warning)
if [[ -n "${DAST_TOKEN_FILE:-}" ]]; then
  # Koşuya özel P-256 anahtarı yalnızca bellekte (değişken) tutulur, diske yazılmaz.
  JWT_PRIVATE_KEY_PEM="$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256)"
  export JWT_PRIVATE_KEY_PEM
  env_args+=(-e Jwt__ActiveKid=dast -e Jwt__SigningKeys__0__Kid=dast -e "Jwt__SigningKeys__0__PrivateKeyPem=${JWT_PRIVATE_KEY_PEM}")
fi
docker run --rm --network dast "${env_args[@]}" "$IMAGE" migrate >/dev/null

if [[ -n "${DAST_TOKEN_FILE:-}" ]]; then
  USER_ID="$(node -e "process.stdout.write(crypto.randomUUID())")"
  DEVICE_ID="$(node -e "process.stdout.write(crypto.randomUUID())")"
  # Değerler betikte üretilen GUID'ler (dış girdi yok); 18+ ve koşul onayı verilmiş test kullanıcısı.
  MSYS_NO_PATHCONV=1 docker exec dast-sql /opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -P "$PW" -d copcatan -Q \
    "INSERT INTO [identity].[Users](Id, CreatedAt, AdultConfirmedAt, TermsAcceptedAt, TermsVersion, DetectMessageLanguage, GoogleSubject) VALUES ('${USER_ID}', SYSUTCDATETIME(), SYSUTCDATETIME(), SYSUTCDATETIME(), 'dast-1', 1, 'dast-${USER_ID}')" >/dev/null
fi
docker run -d --rm --name dast-api --network dast -p "127.0.0.1:${PORT}:8080" "${env_args[@]}" "$IMAGE" >/dev/null

for _ in $(seq 1 60); do
  if curl -fs "http://127.0.0.1:${PORT}/health/ready" >/dev/null; then
    echo "API hazır: http://127.0.0.1:${PORT}"
    if [[ -n "${DAST_TOKEN_FILE:-}" ]]; then
      TOKEN="$(node "$(dirname "$0")/mint-token.mjs" dast "$USER_ID" "$DEVICE_ID" 3600)"
      code="$(curl -s -o /dev/null -w '%{http_code}' -H "Authorization: Bearer ${TOKEN}" "http://127.0.0.1:${PORT}/v1/me")"
      if [[ "$code" != "200" ]]; then echo "Test token'ı reddedildi (/v1/me: ${code})" >&2; exit 1; fi
      (umask 077; printf '%s' "$TOKEN" > "$DAST_TOKEN_FILE")
      echo "Kimlikli tarama token'ı hazır (/v1/me: 200)"
    fi
    exit 0
  fi
  sleep 1
done
echo "API hazır olmadı" >&2
docker logs dast-api | tail -n 30 >&2
exit 1
