import { GoogleCredentialErrors } from '../../modules/google-credential';
import { ApiError, NetworkError } from '../api/http';
import { IntegrityUnavailableError } from './integrity';

export type SignInErrorKey =
  | 'signIn.errors.canceled'
  | 'signIn.errors.noCredential'
  | 'signIn.errors.network'
  | 'signIn.errors.integrity'
  | 'signIn.errors.deletionPending'
  | 'signIn.errors.notConfigured'
  | 'signIn.errors.generic';

export type SignInErrorResult =
  { kind: 'ageRestricted' } | { kind: 'message'; key: SignInErrorKey };

function codeOf(error: unknown): string | undefined {
  return typeof error === 'object' && error !== null && 'code' in error
    ? String((error as { code: unknown }).code)
    : undefined;
}

/** Hata → kullanıcı mesajı anahtarı. Ham hata metni kullanıcıya gösterilmez. */
export function classifySignInError(error: unknown): SignInErrorResult {
  if (error instanceof NetworkError) {
    return { kind: 'message', key: 'signIn.errors.network' };
  }
  if (error instanceof IntegrityUnavailableError) {
    return { kind: 'message', key: 'signIn.errors.notConfigured' };
  }
  if (error instanceof ApiError) {
    if (error.code === 'age_restricted') {
      return { kind: 'ageRestricted' };
    }
    if (error.code === 'account_deletion_pending') {
      return { kind: 'message', key: 'signIn.errors.deletionPending' };
    }
    if (error.code?.startsWith('integrity_')) {
      return { kind: 'message', key: 'signIn.errors.integrity' };
    }
    return { kind: 'message', key: 'signIn.errors.generic' };
  }
  switch (codeOf(error)) {
    case GoogleCredentialErrors.canceled:
      return { kind: 'message', key: 'signIn.errors.canceled' };
    case GoogleCredentialErrors.noCredential:
      return { kind: 'message', key: 'signIn.errors.noCredential' };
    case GoogleCredentialErrors.unavailable:
      return { kind: 'message', key: 'signIn.errors.notConfigured' };
    default:
      return { kind: 'message', key: 'signIn.errors.generic' };
  }
}
