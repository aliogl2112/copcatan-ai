// Kimlikli DAST için access JWT üretir (F8, ADR-056). Yalnızca CI/yerel geçici API içindir:
// anahtar start-api.sh içinde her koşuda üretilir ve konteyner kapanınca yok olur; gerçek sır yok.
// Kullanım: JWT_PRIVATE_KEY_PEM=<pkcs8 pem> node infra/dast/mint-token.mjs <kid> <userId> <deviceId> [ömürSn]
// Biçim API ile aynı (ADR-014): ES256, typ at+jwt, iss/aud appsettings varsayılanı, sub + did.
import { createPrivateKey, randomUUID, sign } from 'node:crypto';

const pem = process.env.JWT_PRIVATE_KEY_PEM;
const [kid, sub, did, ttlArg] = process.argv.slice(2);
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
if (!pem || !kid || !uuid.test(sub ?? '') || !uuid.test(did ?? '')) {
  process.stderr.write('Kullanım: JWT_PRIVATE_KEY_PEM=... mint-token.mjs <kid> <userId-guid> <deviceId-guid> [ömürSn]\n');
  process.exit(2);
}

const ttl = Number.parseInt(ttlArg ?? '3600', 10);
const issuer = process.env.JWT_ISSUER ?? 'https://api.copcatan.ai';
const audience = process.env.JWT_AUDIENCE ?? 'copcatan-mobile';
const now = Math.floor(Date.now() / 1000);
const b64 = (value) => Buffer.from(JSON.stringify(value)).toString('base64url');

const header = b64({ alg: 'ES256', kid, typ: 'at+jwt' });
const payload = b64({ iss: issuer, aud: audience, sub, did, jti: randomUUID().replaceAll('-', ''), iat: now, nbf: now, exp: now + ttl });
const key = createPrivateKey(pem);
const signature = sign('sha256', Buffer.from(`${header}.${payload}`), { key, dsaEncoding: 'ieee-p1363' }).toString('base64url');
process.stdout.write(`${header}.${payload}.${signature}\n`);
