// Ağ güvenliği yapılandırması (§8 Mobil, MASVS-NETWORK, ADR-044). Expo config plugin: prebuild sırasında
//  - main: network_security_config.xml (cleartext yasak, yalnızca sistem CA'ları, API alanı için SPKI pin-set +
//    son kullanma tarihi), AndroidManifest'e networkSecurityConfig + usesCleartextTraffic=false
//  - debug: aynı adla, yalnızca localhost / emülatör için cleartext (Metro ve yerel API); release'e girmez.
// Pinler sır değildir ama ortama bağlıdır: COPCATAN_API_PINS (virgülle, en az 2: birincil + yedek, base64 SHA-256),
// COPCATAN_PIN_EXPIRATION (YYYY-MM-DD). API alanı EXPO_PUBLIC_API_BASE_URL'den okunur.
const fs = require('node:fs');
const path = require('node:path');
const { withAndroidManifest, withDangerousMod } = require('expo/config-plugins');

const FILE = 'network_security_config';
const LOCAL_HOSTS = ['localhost', '127.0.0.1', '10.0.2.2'];
const PIN = /^[A-Za-z0-9+/]{43}=$/;
const DATE = /^\d{4}-\d{2}-\d{2}$/;

function escapeXml(value) {
  return value.replace(/[<>&"']/g, (c) => `&#${c.charCodeAt(0)};`);
}

/** Ortamdan pin ayarını çözer; geçersizse açıklamalı hata fırlatır (yanlış pin uygulamayı kilitler). */
function resolvePinning(env) {
  const raw = env.EXPO_PUBLIC_API_BASE_URL;
  let host = null;
  if (raw) {
    const url = new URL(raw);
    if (url.protocol === 'https:' && !LOCAL_HOSTS.includes(url.hostname)) host = url.hostname;
  }
  const pins = (env.COPCATAN_API_PINS ?? '')
    .split(',')
    .map((p) => p.trim())
    .filter(Boolean);
  const expiration = env.COPCATAN_PIN_EXPIRATION ?? '';
  if (!host || pins.length === 0) return { host, pins: [], expiration: null };
  if (pins.length < 2)
    throw new Error('COPCATAN_API_PINS: en az 2 pin (birincil + yedek) gerekli.');
  const bad = pins.find((p) => !PIN.test(p));
  if (bad) throw new Error(`COPCATAN_API_PINS: geçersiz SPKI SHA-256 (base64): ${bad}`);
  if (!DATE.test(expiration) || Number.isNaN(Date.parse(expiration))) {
    throw new Error('COPCATAN_PIN_EXPIRATION: YYYY-MM-DD biçiminde son kullanma tarihi gerekli.');
  }
  return { host, pins, expiration };
}

function mainXml({ host, pins, expiration }) {
  const domain =
    host && pins.length > 0
      ? `
  <domain-config cleartextTrafficPermitted="false">
    <domain includeSubdomains="false">${escapeXml(host)}</domain>
    <pin-set expiration="${expiration}">
${pins.map((p) => `      <pin digest="SHA-256">${p}</pin>`).join('\n')}
    </pin-set>
  </domain-config>`
      : '';
  return `<?xml version="1.0" encoding="utf-8"?>
<!-- Üretilmiş dosya (plugins/networkSecurity.js). Elle düzenleme. -->
<network-security-config>
  <base-config cleartextTrafficPermitted="false">
    <trust-anchors>
      <certificates src="system" />
    </trust-anchors>
  </base-config>${domain}
</network-security-config>
`;
}

function debugXml() {
  return `<?xml version="1.0" encoding="utf-8"?>
<!-- Yalnızca debug: Metro ve yerel API için cleartext. Release'e girmez. -->
<network-security-config>
  <base-config cleartextTrafficPermitted="false">
    <trust-anchors>
      <certificates src="system" />
    </trust-anchors>
  </base-config>
  <domain-config cleartextTrafficPermitted="true">
${LOCAL_HOSTS.map((h) => `    <domain includeSubdomains="false">${h}</domain>`).join('\n')}
  </domain-config>
</network-security-config>
`;
}

let warned = false;

function withNetworkSecurity(config) {
  const pinning = resolvePinning(process.env);
  // Yayın hattı COPCATAN_REQUIRE_PINS=1 ile çalışır: pinsiz yayın derlemesi üretilemez.
  if (process.env.COPCATAN_REQUIRE_PINS === '1' && pinning.pins.length === 0) {
    throw new Error('COPCATAN_REQUIRE_PINS=1 ama https API adresi veya COPCATAN_API_PINS yok.');
  }
  if ((!pinning.host || pinning.pins.length === 0) && !warned) {
    warned = true;
    console.warn(
      '[networkSecurity] Sertifika pini yok (yerel/geliştirme). Yayın derlemesi için COPCATAN_API_PINS ve COPCATAN_PIN_EXPIRATION tanımlayın.',
    );
  }
  config = withAndroidManifest(config, (c) => {
    const app = c.modResults.manifest.application[0];
    app.$['android:networkSecurityConfig'] = `@xml/${FILE}`;
    app.$['android:usesCleartextTraffic'] = 'false';
    return c;
  });
  return withDangerousMod(config, [
    'android',
    (c) => {
      const appDir = path.join(c.modRequest.platformProjectRoot, 'app', 'src');
      for (const [variant, xml] of [
        ['main', mainXml(pinning)],
        ['debug', debugXml()],
      ]) {
        const dir = path.join(appDir, variant, 'res', 'xml');
        fs.mkdirSync(dir, { recursive: true });
        fs.writeFileSync(path.join(dir, `${FILE}.xml`), xml);
      }
      return c;
    },
  ]);
}

module.exports = withNetworkSecurity;
module.exports.resolvePinning = resolvePinning;
module.exports.mainXml = mainXml;
module.exports.debugXml = debugXml;
