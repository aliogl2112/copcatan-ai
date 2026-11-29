import { markPreferencesDirty, syncPreferences } from '../preferences/preferences';
import { kv, prefKeys } from '../storage/kv';

/**
 * İlk açılış öğreticisi durumu (§9). `tourCompleted` hem yerelde (MMKV) hem sunucuda (kullanıcı profili,
 * `PATCH /v1/me/preferences`) tutulur; yeniden kurulumda veya başka cihazda tur tekrar çıkmaz. Ayarlar'dan
 * tekrar izlemek durumu sıfırlamaz.
 */
export function isTourCompletedLocally(): boolean {
  return kv.getString(prefKeys.tourCompleted) === '1';
}

/** Bitir veya Atla: yerelde hemen işaretlenir, sunucuya en iyi çabayla yazılır (başarısızsa sonra tekrar). */
export function completeTour(): void {
  if (!isTourCompletedLocally()) {
    kv.setString(prefKeys.tourCompleted, '1');
    markPreferencesDirty();
  }
  void syncPreferences();
}

/**
 * Girişten sonra tur otomatik başlar mı? Yalnızca sunucu açıkça "tamamlanmadı" derse ve yerelde de
 * tamamlanmamışsa. Sunucu tamamlandı diyorsa yerel işaret de yazılır (yeni kurulum, başka cihaz).
 */
export function shouldAutoStartTour(serverCompleted: boolean | undefined): boolean {
  if (serverCompleted === true) {
    kv.setString(prefKeys.tourCompleted, '1');
    return false;
  }
  return serverCompleted === false && !isTourCompletedLocally();
}
