// Kimlikli ZAP taraması için OpenAPI belgesi (F8, ADR-056). API'nin kendi belgesini alır, taramayı anlamsızlaştıran
// uçları çıkarır ve sunucuyu sabitler. Kullanım: node infra/dast/auth-openapi.mjs <taban-url> > çıktı.json
// Çıkarılan: DELETE /v1/me (hesap silme talebi; test kullanıcısı silinince kalan tüm uçlar 404 döner, kapsam düşer).
const base = (process.argv[2] ?? 'http://localhost:8080').replace(/\/$/, '');
const excluded = [['/v1/me', 'delete']];

const response = await fetch(`${base}/openapi/v1.json`);
if (!response.ok) {
  process.stderr.write(`OpenAPI alınamadı: ${response.status}\n`);
  process.exit(1);
}

const spec = await response.json();
for (const [path, method] of excluded) {
  if (!spec.paths?.[path]?.[method]) {
    process.stderr.write(`Hariç tutulacak uç belgede yok: ${method.toUpperCase()} ${path}\n`);
    process.exit(1);
  }
  delete spec.paths[path][method];
}

spec.servers = [{ url: `${base}/` }];
process.stdout.write(JSON.stringify(spec));
