// k6 yük testi: API'nin LLM dışı yolu (§5 hedef: p95 < 300 ms, hata < %1; F8, ADR-045).
// Kullanım:
//   duman (CI, yerel):  k6 run -e BASE_URL=http://127.0.0.1:8080 infra/k6/api.js
//   pik (staging):      k6 run -e PROFILE=peak -e BASE_URL=https://staging... -e ACCESS_TOKENS=tok1,tok2 infra/k6/api.js
// ACCESS_TOKENS verilirse kimlikli uçlar (/v1/me, /v1/credits/me, zarf anahtarı) da ölçülür; token'lar yalnızca
// test hesaplarına ait olmalı. LLM içeren öneri uçları burada ölçülmez (sağlayıcı maliyeti ve zarf şifrelemesi);
// onlar için bulkhead/429 davranışı entegrasyon testlerinde doğrulanır.
import http from 'k6/http';
import { check } from 'k6';

const BASE_URL = (__ENV.BASE_URL || 'http://127.0.0.1:8080').replace(/\/$/, '');
const TOKENS = (__ENV.ACCESS_TOKENS || '').split(',').map((t) => t.trim()).filter(Boolean);
const PROFILE = __ENV.PROFILE || 'smoke';

const profiles = {
  // CI: kısa, düşük hız; betiğin ve eşiklerin çalıştığını gösterir.
  smoke: {
    executor: 'constant-arrival-rate',
    rate: 20,
    timeUnit: '1s',
    duration: '30s',
    preAllocatedVUs: 10,
    maxVUs: 40,
  },
  // §5 pik varsayımı: ~150 analiz/sn; her analiz akışı yaklaşık 3 LLM dışı istek üretir → 450 istek/sn.
  peak: {
    executor: 'ramping-arrival-rate',
    startRate: 50,
    timeUnit: '1s',
    preAllocatedVUs: 200,
    maxVUs: 1000,
    stages: [
      { target: 450, duration: '2m' },
      { target: 450, duration: '10m' },
      { target: 0, duration: '1m' },
    ],
  },
};

export const options = {
  scenarios: { api: profiles[PROFILE] },
  // Dakikalık hız sınırı tek test hesabında 429 üretir; 429 hata sayılmaz, ayrıca izlenir.
  thresholds: {
    'http_req_duration{expected_response:true}': ['p(95)<300'],
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
  },
};

http.setResponseCallback(http.expectedStatuses({ min: 200, max: 299 }, 401, 429));

export default function () {
  const anonymous = http.post(`${BASE_URL}/v1/auth/nonce`, '{}', {
    headers: { 'Content-Type': 'application/json' },
    tags: { name: 'auth_nonce' },
  });
  check(anonymous, { 'nonce 200/429': (r) => r.status === 200 || r.status === 429 });

  const live = http.get(`${BASE_URL}/health/live`, { tags: { name: 'health_live' } });
  check(live, { 'live 200': (r) => r.status === 200 });

  if (TOKENS.length === 0) {
    const unauthorized = http.get(`${BASE_URL}/v1/me`, { tags: { name: 'me_unauthorized' } });
    check(unauthorized, { 'kimliksiz 401': (r) => r.status === 401 });
    return;
  }

  const token = TOKENS[(__VU + __ITER) % TOKENS.length];
  const headers = { Authorization: `Bearer ${token}` };
  for (const [name, path] of [
    ['me', '/v1/me'],
    ['credits_me', '/v1/credits/me'],
    ['envelope_key', '/v1/suggestions/envelope-key'],
  ]) {
    const res = http.get(`${BASE_URL}${path}`, { headers, tags: { name } });
    check(res, { [`${name} 200/429`]: (r) => r.status === 200 || r.status === 429 });
  }
}
