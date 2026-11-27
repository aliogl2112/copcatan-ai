import { authorizedRequest } from '../auth/authApi';

/** Backend `CreditsEndpoints.cs` sözleşmesi (camelCase, ADR-038). */
export type CreditPackage = { productId: string; credits: number };

export type ProfileTier = { maxScreens: number; cost: number };

export type CreditCosts = {
  analyze: number;
  refine: number;
  freeRefinesPerAnalysis: number;
  profileTiers: ProfileTier[];
};

export type CreditStatus = {
  balance: number;
  /** Yalnızca yerel geliştirme (`Credits:Mode=Free`). */
  unlimited: boolean;
  packages: CreditPackage[];
  costs: CreditCosts;
  packageName: string;
  obfuscatedAccountId: string;
};

export type LedgerEntry = {
  kind: 'welcome' | 'purchase' | 'consume' | 'refund' | 'void' | 'other';
  delta: number;
  createdAt: string;
};

export const creditsQueryKey = ['credits'] as const;

export function fetchCredits(): Promise<CreditStatus> {
  return authorizedRequest<CreditStatus>('/v1/credits/me');
}

export function fetchLedger(): Promise<LedgerEntry[]> {
  return authorizedRequest<LedgerEntry[]>('/v1/credits/ledger');
}

/** Satın alma token'ı sunucuda Play Developer API ile doğrulanır, hak deftere yazılır ve consume edilir; istemciye güvenilmez. */
export function verifyPurchase(productId: string, purchaseToken: string): Promise<CreditStatus> {
  return authorizedRequest<CreditStatus>('/v1/credits/purchases', {
    method: 'POST',
    body: { productId, purchaseToken },
  });
}

export function restorePurchases(
  purchases: { productId: string; purchaseToken: string }[],
): Promise<CreditStatus> {
  return authorizedRequest<CreditStatus>('/v1/credits/restore', {
    method: 'POST',
    body: { purchases },
  });
}
