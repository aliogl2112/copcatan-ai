import { PermissionsAndroid, Platform } from 'react-native';
import { create } from 'zustand';

import {
  addAccessTokenRequestListener,
  addSessionListener,
  canDrawOverlays,
  isOverlayAvailable,
  isSessionActive,
  OverlayErrors,
  startSessionAsync,
  stopSession,
} from '../../modules/overlay';
import { refreshTokens } from '../auth/authApi';
import { configureSuggestionApi, initIntegrityBridge } from './apiBridge';
import { hasCaptureConsent } from './consent';

export type OverlayStatus = 'inactive' | 'starting' | 'active';
export type OverlayNotice =
  'overlayPermission' | 'captureCanceled' | 'unavailable' | 'failed' | null;
export type StartOutcome = 'started' | 'needsConsent' | 'blocked';

type OverlayState = {
  status: OverlayStatus;
  notice: OverlayNotice;
  overlayPermission: boolean;
  /** Ayarlardan dönünce (AppState active) izin ve oturum durumunu yeniden okur. */
  refresh: () => void;
  /** Kullanıcının Başlat'ı (§2): rıza → overlay izni → bildirim izni → MediaProjection onayı. */
  start: () => Promise<StartOutcome>;
  stop: () => void;
};

async function requestNotificationPermission(): Promise<void> {
  if (Platform.OS !== 'android' || Number(Platform.Version) < 33) return;
  try {
    // Reddedilirse oturum yine çalışır; yalnızca "Durdur" bildirimi görünmez.
    await PermissionsAndroid.request(PermissionsAndroid.PERMISSIONS.POST_NOTIFICATIONS);
  } catch {
    // İzin penceresi açılamadı; devam.
  }
}

function errorCode(error: unknown): string | undefined {
  if (typeof error === 'object' && error !== null && 'code' in error) {
    const code = (error as { code: unknown }).code;
    return typeof code === 'string' ? code : undefined;
  }
  return undefined;
}

export const useOverlaySession = create<OverlayState>((set, get) => ({
  status: isSessionActive() ? 'active' : 'inactive',
  notice: null,
  overlayPermission: canDrawOverlays(),

  refresh() {
    const permission = canDrawOverlays();
    set((s) => ({
      overlayPermission: permission,
      status: s.status === 'starting' ? s.status : isSessionActive() ? 'active' : 'inactive',
      notice: permission && s.notice === 'overlayPermission' ? null : s.notice,
    }));
  },

  async start() {
    if (get().status !== 'inactive') return 'blocked';
    if (!isOverlayAvailable()) {
      set({ notice: 'unavailable' });
      return 'blocked';
    }
    if (!hasCaptureConsent()) return 'needsConsent';
    if (!canDrawOverlays()) {
      set({ notice: 'overlayPermission', overlayPermission: false });
      return 'blocked';
    }
    set({ status: 'starting', notice: null, overlayPermission: true });
    await requestNotificationPermission();
    try {
      const result = await startSessionAsync();
      if (result === 'started') {
        set({ status: 'active' });
        return 'started';
      }
      set({ status: 'inactive', notice: 'captureCanceled' });
      return 'blocked';
    } catch (error) {
      const code = errorCode(error);
      set({
        status: 'inactive',
        notice: code === OverlayErrors.overlayPermission ? 'overlayPermission' : 'failed',
      });
      return 'blocked';
    }
  },

  stop() {
    stopSession();
    set({ status: 'inactive', notice: null });
  },
}));

let initialized = false;

/** Native olaylarını bir kez bağlar: oturum sonu (sistem/boşta/hata) ve overlay'in token yenileme isteği. */
export function initOverlaySession(): void {
  if (initialized) return;
  initialized = true;
  addSessionListener((event) => {
    useOverlaySession.setState({ status: event.active ? 'active' : 'inactive' });
  });
  initIntegrityBridge();
  void configureSuggestionApi().catch(() => undefined);
  addAccessTokenRequestListener(() => {
    // Yenileme başarılıysa `saveTokens` yeni token'ı native belleğe iter.
    refreshTokens().catch(() => undefined);
  });
}
