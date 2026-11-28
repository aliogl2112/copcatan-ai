#!/usr/bin/env bash
# start-api.sh ile açılan geçici konteynerleri kaldırır (veri kalıcı değil).
docker rm -f dast-api dast-sql dast-redis >/dev/null 2>&1 || true
docker network rm dast >/dev/null 2>&1 || true
