import { create } from 'zustand';

import { stopSession } from '../../modules/overlay';
import {
  confirmAdult,
  lockAgeGate,
  markAgeGateReported,
  readAgeGateState,
} from '../ageGate/ageGateStore';
import { kv, prefKeys } from '../storage/kv';
import { reportAgeGateDenied, requestAccountDeletion, signInWithGoogle, signOut } from './authApi';
import { loadTokens } from './tokenStore';

/**
 * Akış (§2): yaş kapısı → giriş → ana ekran. Navigasyon bu durumdan türetilir (`Stack.Protected`).
 * `booting` süresince statik splash kalır.
 */
export type SessionStatus = 'booting' | 'ageGate' | 'ageLocked' | 'signedOut' | 'signedIn';

type SessionState = {
  status: SessionStatus;
  bootstrap: () => Promise<void>;
  submitAge: (adult: boolean) => Promise<void>;
  signIn: () => Promise<void>;
  signOut: () => Promise<void>;
  /** Hesap silme talebi; sunucu kabul etmezse hata fırlatır, oturum açık kalır. */
  deleteAccount: () => Promise<void>;
  /** Refresh başarısız olunca (oturum düştü). */
  expire: () => void;
};

/** Sunucu bildirimi en iyi çaba; başarısızsa kilit `pending` kalır, sonraki açılışta tekrar denenir. */
async function reportDenied(): Promise<void> {
  try {
    await reportAgeGateDenied();
    await markAgeGateReported();
  } catch {
    // Yerel kilit zaten aktif.
  }
}

export const useSession = create<SessionState>((set) => ({
  status: 'booting',

  async bootstrap() {
    const ageGate = await readAgeGateState();
    if (ageGate === 'locked' || ageGate === 'lockedPending') {
      set({ status: 'ageLocked' });
      if (ageGate === 'lockedPending') {
        void reportDenied();
      }
      return;
    }
    if (ageGate === 'none') {
      set({ status: 'ageGate' });
      return;
    }
    set({ status: (await loadTokens()) ? 'signedIn' : 'signedOut' });
  },

  async submitAge(adult) {
    if (adult) {
      await confirmAdult();
      set({ status: 'signedOut' });
      return;
    }
    await lockAgeGate();
    set({ status: 'ageLocked' });
    void reportDenied();
  },

  async signIn() {
    await signInWithGoogle();
    set({ status: 'signedIn' });
  },

  async signOut() {
    // Çıkışta baloncuk oturumu da biter.
    stopSession();
    await signOut();
    set({ status: 'signedOut' });
  },

  async deleteAccount() {
    await requestAccountDeletion();
    stopSession();
    // Hesaba bağlı yerel durum gider; yaş onayı, dil ve tema cihazındır, kalır.
    kv.remove(prefKeys.captureConsentVersion);
    kv.remove(prefKeys.consentSyncPending);
    kv.remove(prefKeys.preferencesSyncPending);
    set({ status: 'signedOut' });
  },

  expire() {
    stopSession();
    set({ status: 'signedOut' });
  },
}));

/** Sunucu `age_restricted` döndüğünde (aynı Google hesabı daha önce reddedilmiş) yerelde de kilitle. */
export async function lockAfterServerRestriction(): Promise<void> {
  await lockAgeGate();
  await markAgeGateReported();
  useSession.setState({ status: 'ageLocked' });
}
