/** Backend Identity sözleşmeleri (camelCase, `IdentityEndpoints.cs`). */

export type NonceResponse = { nonce: string; expiresIn: number };

export type TokenResponse = {
  accessToken: string;
  tokenType: string;
  expiresIn: number;
  refreshToken: string;
  refreshExpiresIn: number;
  userId: string;
  isNewUser: boolean;
};

/** `deviceSignal`: Android ID, yalnızca dolandırıcılık önleme (ADR-038); sunucu blind index tutar. */
export type GoogleSignInBody = {
  idToken: string;
  adultConfirmed: boolean;
  termsVersion: string;
  deviceSignal?: string;
};

export type MeResponse = {
  id: string;
  adultConfirmedAt: string | null;
  termsVersion: string | null;
  createdAt: string;
  preferences: Preferences;
};

/** `PATCH /v1/me/preferences` yanıtı; sunucu yalnızca saklar, kaynak istemcidir (§10). */
export type Preferences = {
  language: string | null;
  theme: string | null;
  detectMessageLanguage: boolean;
  /** İlk açılış öğreticisi bitirildi/atlandı (§9). Eski sunucu alanı göndermeyebilir. */
  tourCompleted?: boolean;
};
