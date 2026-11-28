import { Share } from 'react-native';

import { ApiError } from '../api/http';
import { authorizedRequest } from '../auth/authApi';

/**
 * Android paylaşım niyeti (Binder) yaklaşık 1 MB ile sınırlı; metin bu eşiği aşarsa paylaşım sayfası açılmaz,
 * kullanıcıya açık bir mesaj gösterilir (ADR-050).
 */
export const MAX_SHARE_CHARS = 500_000;

export type ExportOutcome = 'shared' | 'dismissed' | 'rateLimited' | 'tooLarge' | 'failed';

/**
 * `GET /v1/me/export` belgesini okunur JSON metni olarak paylaşım sayfasıyla verir (§8, ADR-050). Dosya diske
 * yazılmaz: metin yalnızca bellekte durur ve paylaşım bitince bırakılır.
 */
export async function exportMyData(title: string): Promise<ExportOutcome> {
  let json: string;
  try {
    const data = await authorizedRequest<unknown>('/v1/me/export');
    json = JSON.stringify(data, null, 2);
  } catch (error) {
    return error instanceof ApiError && error.status === 429 ? 'rateLimited' : 'failed';
  }
  if (json.length > MAX_SHARE_CHARS) return 'tooLarge';
  try {
    const result = await Share.share({ title, message: json }, { dialogTitle: title });
    return result.action === Share.dismissedAction ? 'dismissed' : 'shared';
  } catch {
    return 'failed';
  }
}
