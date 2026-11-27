import { secure, secureKeys } from '../storage/secure';

/**
 * Yerel yaş kilidi (§4.6): 18 altı girişten sonra aynı cihazda tekrar deneme kapanır. Sunucuya bildirim
 * başarısız olursa `pending` kalır ve her açılışta yeniden denenir. Doğum tarihi hiçbir yerde saklanmaz.
 */
export type AgeGateState = 'none' | 'adult' | 'lockedPending' | 'locked';

const LOCK_PENDING = 'pending';
const LOCK_REPORTED = 'reported';

export async function readAgeGateState(): Promise<AgeGateState> {
  const lock = await secure.get(secureKeys.ageGateLock);
  if (lock === LOCK_REPORTED) {
    return 'locked';
  }
  if (lock !== null) {
    // Bilinmeyen değer de kilit sayılır (kurcalamaya karşı güvenli taraf).
    return 'lockedPending';
  }
  return (await secure.get(secureKeys.adultConfirmed)) === '1' ? 'adult' : 'none';
}

export async function lockAgeGate(): Promise<void> {
  await secure.set(secureKeys.ageGateLock, LOCK_PENDING);
  await secure.remove(secureKeys.adultConfirmed);
}

export async function markAgeGateReported(): Promise<void> {
  await secure.set(secureKeys.ageGateLock, LOCK_REPORTED);
}

export async function confirmAdult(): Promise<void> {
  await secure.set(secureKeys.adultConfirmed, '1');
}
