import {
  addIntegrityRequestListener,
  configureOverlayApi,
  resolveOverlayIntegrity,
} from '../../modules/overlay';
import { getDeviceId } from '../auth/deviceId';
import { getIntegrityToken } from '../auth/integrity';
import { config, type AppConfig } from '../config';

/**
 * Overlay'in gerçek öneri istemcisi için ayar ve Play Integrity köprüsü (ADR-053). Native, zarflı gövdenin yalnızca
 * istek özetini gönderir; JS `@expo/app-integrity` ile token üretip döner. Görüntü ve gövde JS'e girmez.
 */
export async function configureSuggestionApi(app: AppConfig = config): Promise<void> {
  if (!app.remoteSuggestions || !app.apiBaseUrl) {
    configureOverlayApi(null, null, null);
    return;
  }
  configureOverlayApi(app.apiBaseUrl, await getDeviceId(), app.envelopeSigningKey || null);
}

let listening = false;

/** Token alınamazsa native isteği göndermez ve panel "kullanılamıyor" gösterir. */
export function initIntegrityBridge(): void {
  if (listening) return;
  listening = true;
  addIntegrityRequestListener(({ id, requestHash }) => {
    getIntegrityToken(requestHash).then(
      (token) => resolveOverlayIntegrity(id, token, true),
      () => resolveOverlayIntegrity(id, null, false),
    );
  });
}
