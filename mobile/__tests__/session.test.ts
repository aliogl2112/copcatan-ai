import { readAgeGateState } from '../src/ageGate/ageGateStore';
import { reportAgeGateDenied, signInWithGoogle } from '../src/auth/authApi';
import { lockAfterServerRestriction, useSession } from '../src/auth/session';
import { clearTokens, resetTokenMemory, saveTokens } from '../src/auth/tokenStore';
import { secure, secureKeys } from '../src/storage/secure';

jest.mock('../src/auth/authApi', () => ({
  reportAgeGateDenied: jest.fn(async () => undefined),
  signInWithGoogle: jest.fn(async () => undefined),
  signOut: jest.fn(async () => undefined),
}));

const flush = () => new Promise((r) => setTimeout(r, 0));

beforeEach(async () => {
  jest.clearAllMocks();
  await secure.remove(secureKeys.ageGateLock);
  await secure.remove(secureKeys.adultConfirmed);
  await clearTokens();
  resetTokenMemory();
  useSession.setState({ status: 'booting' });
});

describe('oturum akışı (§2)', () => {
  it('ilk açılış yaş kapısıyla başlar', async () => {
    await useSession.getState().bootstrap();
    expect(useSession.getState().status).toBe('ageGate');
  });

  it('18+ beyanından sonra giriş ekranı; doğum tarihi saklanmaz', async () => {
    await useSession.getState().submitAge(true);
    expect(useSession.getState().status).toBe('signedOut');
    await expect(readAgeGateState()).resolves.toBe('adult');
    await useSession.getState().bootstrap();
    expect(useSession.getState().status).toBe('signedOut');
  });

  it('18 altı: yerel kilit + sunucuya bildirim; yeniden açılışta kilit kalır', async () => {
    await useSession.getState().submitAge(false);
    await flush();
    expect(useSession.getState().status).toBe('ageLocked');
    expect(reportAgeGateDenied).toHaveBeenCalledTimes(1);
    await expect(readAgeGateState()).resolves.toBe('locked');

    useSession.setState({ status: 'booting' });
    await useSession.getState().bootstrap();
    expect(useSession.getState().status).toBe('ageLocked');
    expect(reportAgeGateDenied).toHaveBeenCalledTimes(1);
  });

  it('bildirim başarısızsa kilit pending kalır ve sonraki açılışta tekrar denenir', async () => {
    jest.mocked(reportAgeGateDenied).mockRejectedValueOnce(new Error('ağ yok'));
    await useSession.getState().submitAge(false);
    await flush();
    await expect(readAgeGateState()).resolves.toBe('lockedPending');

    await useSession.getState().bootstrap();
    await flush();
    expect(useSession.getState().status).toBe('ageLocked');
    expect(reportAgeGateDenied).toHaveBeenCalledTimes(2);
    await expect(readAgeGateState()).resolves.toBe('locked');
  });

  it('kilitli cihazda yetişkin kaydı da silinir', async () => {
    await useSession.getState().submitAge(true);
    await useSession.getState().submitAge(false);
    await expect(secure.get(secureKeys.adultConfirmed)).resolves.toBeNull();
  });

  it('kayıtlı refresh token varsa doğrudan ana ekran', async () => {
    await useSession.getState().submitAge(true);
    await saveTokens({
      accessToken: 'a',
      tokenType: 'Bearer',
      expiresIn: 900,
      refreshToken: 'r',
      refreshExpiresIn: 1,
      userId: 'u',
      isNewUser: false,
    });
    resetTokenMemory();
    await useSession.getState().bootstrap();
    expect(useSession.getState().status).toBe('signedIn');
  });

  it('giriş ve çıkış durumu değiştirir', async () => {
    await useSession.getState().signIn();
    expect(signInWithGoogle).toHaveBeenCalled();
    expect(useSession.getState().status).toBe('signedIn');
    await useSession.getState().signOut();
    expect(useSession.getState().status).toBe('signedOut');
  });

  it('sunucu age_restricted dönerse yerelde de kilitlenir', async () => {
    await useSession.getState().submitAge(true);
    await lockAfterServerRestriction();
    expect(useSession.getState().status).toBe('ageLocked');
    await expect(readAgeGateState()).resolves.toBe('locked');
  });
});
