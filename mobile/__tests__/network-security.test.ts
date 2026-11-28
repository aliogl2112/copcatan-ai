type Pinning = { host: string | null; pins: string[]; expiration: string | null };
type NetworkSecurityPlugin = {
  resolvePinning: (env: Record<string, string | undefined>) => Pinning;
  mainXml: (pinning: Pinning) => string;
  debugXml: () => string;
};

// eslint-disable-next-line @typescript-eslint/no-require-imports
const plugin = require('../plugins/networkSecurity') as NetworkSecurityPlugin;

const PIN_A = 'A'.repeat(43) + '=';
const PIN_B = 'B'.repeat(43) + '=';

describe('ağ güvenliği yapılandırması (§8 Mobil, ADR-044)', () => {
  it('yerel veya http adreste pin yok, cleartext her yerde kapalı', () => {
    const local = plugin.resolvePinning({ EXPO_PUBLIC_API_BASE_URL: 'http://localhost:5000' });
    expect(local.pins).toEqual([]);
    const xml = plugin.mainXml(local);
    expect(xml).toContain('<base-config cleartextTrafficPermitted="false">');
    expect(xml).not.toContain('pin-set');
    expect(xml).not.toContain('localhost');
  });

  it('API alanına birincil + yedek pin ve son kullanma tarihi yazar', () => {
    const pinning = plugin.resolvePinning({
      EXPO_PUBLIC_API_BASE_URL: 'https://api.copcatan.example/v1',
      COPCATAN_API_PINS: `${PIN_A}, ${PIN_B}`,
      COPCATAN_PIN_EXPIRATION: '2027-06-01',
    });
    const xml = plugin.mainXml(pinning);
    expect(xml).toContain('<domain includeSubdomains="false">api.copcatan.example</domain>');
    expect(xml).toContain('<pin-set expiration="2027-06-01">');
    expect(xml).toContain(`<pin digest="SHA-256">${PIN_A}</pin>`);
    expect(xml).toContain(`<pin digest="SHA-256">${PIN_B}</pin>`);
  });

  it.each([
    [{ COPCATAN_API_PINS: PIN_A, COPCATAN_PIN_EXPIRATION: '2027-06-01' }, 'en az 2 pin'],
    [
      { COPCATAN_API_PINS: `${PIN_A},kisa`, COPCATAN_PIN_EXPIRATION: '2027-06-01' },
      'geçersiz SPKI',
    ],
    [{ COPCATAN_API_PINS: `${PIN_A},${PIN_B}` }, 'son kullanma tarihi'],
  ])('yanlış pin ayarı derlemeyi durdurur (%#)', (env, message) => {
    expect(() =>
      plugin.resolvePinning({ EXPO_PUBLIC_API_BASE_URL: 'https://api.copcatan.example', ...env }),
    ).toThrow(message);
  });

  it('debug yapılandırması yalnızca yerel adreslere cleartext izni verir', () => {
    const xml = plugin.debugXml();
    expect(xml).toContain('<domain-config cleartextTrafficPermitted="true">');
    expect(xml).toContain('10.0.2.2');
    expect(xml).toContain('<base-config cleartextTrafficPermitted="false">');
  });
});
