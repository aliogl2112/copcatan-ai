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

export type GoogleSignInBody = { idToken: string; adultConfirmed: boolean; termsVersion: string };

export type MeResponse = {
  id: string;
  adultConfirmedAt: string | null;
  termsVersion: string | null;
  createdAt: string;
};
