import { authorizedRequest } from '../auth/authApi';

/** Backend `SubscriptionsEndpoints.cs` sözleşmesi (camelCase). */
export type SubscriptionStatusCode =
  'none' | 'trial' | 'active' | 'grace' | 'on_hold' | 'canceled' | 'expired' | 'revoked';

export type QuotaStatus = {
  limit: number;
  remaining: number;
  periodEndsAt: string | null;
  isTrial: boolean;
};

export type SubscriptionStatus = {
  status: SubscriptionStatusCode;
  entitled: boolean;
  plan: string | null;
  expiresAt: string | null;
  autoRenewing: boolean;
  quota: QuotaStatus | null;
  productId: string;
  packageName: string;
  obfuscatedAccountId: string;
};

export const subscriptionQueryKey = ['subscription'] as const;

export function fetchSubscriptionStatus(): Promise<SubscriptionStatus> {
  return authorizedRequest<SubscriptionStatus>('/v1/subscriptions/me');
}

/** Satın alma token'ı sunucuda Play Developer API ile doğrulanır ve onaylanır; istemciye güvenilmez. */
export function verifyPurchase(purchaseToken: string): Promise<SubscriptionStatus> {
  return authorizedRequest<SubscriptionStatus>('/v1/subscriptions/verify', {
    method: 'POST',
    body: { purchaseToken },
  });
}

export function restorePurchases(purchaseTokens: string[]): Promise<SubscriptionStatus> {
  return authorizedRequest<SubscriptionStatus>('/v1/subscriptions/restore', {
    method: 'POST',
    body: { purchaseTokens },
  });
}
