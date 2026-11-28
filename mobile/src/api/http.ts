import { getDeviceId } from '../auth/deviceId';
import { computeRequestHash, getIntegrityToken } from '../auth/integrity';
import { config } from '../config';

/** Backend `ApiProblem` gövdesindeki `code` (ör. `age_restricted`, `integrity_device`). */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | undefined,
  ) {
    super(`API ${status}${code ? ` ${code}` : ''}`);
    this.name = 'ApiError';
  }
}

/** Ağ hatası (sunucuya ulaşılamadı). */
export class NetworkError extends Error {
  constructor() {
    super('network');
    this.name = 'NetworkError';
  }
}

export type RequestOptions = {
  method?: 'GET' | 'POST' | 'PATCH' | 'DELETE';
  body?: unknown;
  accessToken?: string;
  /** Play Integrity korumalı uç (ADR-016): istek özeti hesaplanır, `X-Play-Integrity` eklenir. */
  integrity?: boolean;
};

async function readProblemCode(response: Response): Promise<string | undefined> {
  try {
    const data: unknown = await response.json();
    if (typeof data === 'object' && data !== null && 'code' in data) {
      const code = (data as { code: unknown }).code;
      return typeof code === 'string' ? code : undefined;
    }
  } catch {
    // Gövde JSON değil; kod yok.
  }
  return undefined;
}

/**
 * Tek HTTP giriş noktası. Gövde bir kez dizgeye çevrilir; aynı dizge hem istek özetine hem isteğe girer.
 * Hassas değerler (token, gövde) loglanmaz.
 */
export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? 'GET';
  const body = options.body === undefined ? '' : JSON.stringify(options.body);
  const deviceId = await getDeviceId();
  const headers: Record<string, string> = {
    Accept: 'application/json',
    'X-Device-Id': deviceId,
  };
  if (body) {
    headers['Content-Type'] = 'application/json';
  }
  if (options.accessToken) {
    headers.Authorization = `Bearer ${options.accessToken}`;
  }
  if (options.integrity) {
    const hash = await computeRequestHash(method, path, deviceId, body);
    const token = await getIntegrityToken(hash);
    if (token) {
      headers['X-Play-Integrity'] = token;
    }
  }

  let response: Response;
  try {
    response = await fetch(`${config.apiBaseUrl}${path}`, {
      method,
      headers,
      body: body || undefined,
    });
  } catch {
    throw new NetworkError();
  }

  if (!response.ok) {
    throw new ApiError(response.status, await readProblemCode(response));
  }
  if (response.status === 204) {
    return undefined as T;
  }
  // 202 Accepted gibi gövdesiz başarılı yanıtlar (ör. `DELETE /v1/me`) JSON ayrıştırmasında patlamaz.
  const text = await response.text();
  return (text === '' ? undefined : JSON.parse(text)) as T;
}
