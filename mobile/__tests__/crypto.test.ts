import { createHash } from 'node:crypto';

import { DEVICE_ID_PATTERN, getDeviceId, resetDeviceIdCache } from '../src/auth/deviceId';
import { base64ToBase64Url, toBase64Url } from '../src/auth/encoding';
import { computeRequestHash } from '../src/auth/integrity';
import { secure, secureKeys } from '../src/storage/secure';

describe('base64url', () => {
  it.each([0, 1, 2, 3, 4, 5, 31, 32, 33])('%i bayt Node base64url ile aynı', (n) => {
    const bytes = new Uint8Array(Array.from({ length: n }, (_, i) => (i * 37 + 11) & 0xff));
    expect(toBase64Url(bytes)).toBe(Buffer.from(bytes).toString('base64url'));
  });

  it('dolgulu base64 dönüştürülür', () => {
    expect(base64ToBase64Url('+/+/ab==')).toBe('-_-_ab');
  });
});

describe('Play Integrity istek özeti (ADR-016)', () => {
  it('backend formülüyle birebir: base64url(SHA-256("METHOD\\npath\\ndeviceId\\n" + gövde))', async () => {
    const body = JSON.stringify({ idToken: 'x', adultConfirmed: true, termsVersion: '2026-11-27' });
    const expected = createHash('sha256')
      .update(`POST\n/v1/auth/google\ndevice_ABC-123456789\n${body}`, 'utf8')
      .digest('base64url');
    await expect(
      computeRequestHash('post', '/v1/auth/google', 'device_ABC-123456789', body),
    ).resolves.toBe(expected);
  });

  it('boş gövde ve Türkçe karakter UTF-8 olarak özetlenir', async () => {
    const expected = createHash('sha256').update('POST\n/p\nd\nçöğ', 'utf8').digest('base64url');
    await expect(computeRequestHash('POST', '/p', 'd', 'çöğ')).resolves.toBe(expected);
  });
});

describe('kurulum kimliği', () => {
  beforeEach(async () => {
    resetDeviceIdCache();
    await secure.remove(secureKeys.deviceId);
  });

  it('ilk açılışta üretilir, backend biçimine uyar ve kalıcıdır', async () => {
    const first = await getDeviceId();
    expect(first).toMatch(DEVICE_ID_PATTERN);
    resetDeviceIdCache();
    await expect(getDeviceId()).resolves.toBe(first);
    await expect(secure.get(secureKeys.deviceId)).resolves.toBe(first);
  });

  it('bozuk kayıtlı değer yeniden üretilir', async () => {
    await secure.set(secureKeys.deviceId, 'kısa');
    const id = await getDeviceId();
    expect(id).toMatch(DEVICE_ID_PATTERN);
  });
});
