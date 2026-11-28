type ReleaseConfigPlugin = ((config: object) => object) & {
  releaseConfigErrors: (env: Record<string, string | undefined>) => string[];
};

// eslint-disable-next-line @typescript-eslint/no-require-imports
const plugin = require('../plugins/releaseConfig') as ReleaseConfigPlugin;

const COMPLETE = {
  EXPO_PUBLIC_API_BASE_URL: 'https://api.copcatan.example',
  EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID: '123-abc.apps.googleusercontent.com',
  EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER: '123456789012',
  EXPO_PUBLIC_ENVELOPE_SIGNING_KEY: 'M'.repeat(120),
  COPCATAN_API_PINS: `${'A'.repeat(43)}=,${'B'.repeat(43)}=`,
  COPCATAN_PIN_EXPIRATION: '2027-06-01',
};

describe('yayın yapılandırma kapısı (ADR-059)', () => {
  it('tüm yayın ayarları varsa hata yok', () => {
    expect(plugin.releaseConfigErrors(COMPLETE)).toEqual([]);
  });

  it('boş ortamda her eksik ayarı adıyla bildirir', () => {
    const errors = plugin.releaseConfigErrors({}).join('\n');
    for (const key of [
      'EXPO_PUBLIC_API_BASE_URL',
      'EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID',
      'EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER',
      'EXPO_PUBLIC_ENVELOPE_SIGNING_KEY',
      'COPCATAN_API_PINS',
    ]) {
      expect(errors).toContain(key);
    }
  });

  it('yerel API ve kapalı Play Integrity yayında reddedilir', () => {
    const errors = plugin.releaseConfigErrors({
      ...COMPLETE,
      EXPO_PUBLIC_API_BASE_URL: 'http://10.0.2.2:5000',
      EXPO_PUBLIC_PLAY_INTEGRITY: 'disabled',
    });
    expect(errors.join('\n')).toContain('EXPO_PUBLIC_PLAY_INTEGRITY');
    expect(errors.join('\n')).toContain('EXPO_PUBLIC_API_BASE_URL');
  });

  it('COPCATAN_RELEASE yoksa derlemeye dokunmaz, varsa eksikte durur', () => {
    const previous = process.env.COPCATAN_RELEASE;
    try {
      delete process.env.COPCATAN_RELEASE;
      const config = { name: 'x' };
      expect(plugin(config)).toBe(config);
      process.env.COPCATAN_RELEASE = '1';
      expect(() => plugin(config)).toThrow('COPCATAN_RELEASE=1');
    } finally {
      if (previous === undefined) delete process.env.COPCATAN_RELEASE;
      else process.env.COPCATAN_RELEASE = previous;
    }
  });
});
