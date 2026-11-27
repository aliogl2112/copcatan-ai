package ai.copcatan.googlecredential

import androidx.credentials.ClearCredentialStateRequest
import androidx.credentials.CredentialManager
import androidx.credentials.CustomCredential
import androidx.credentials.GetCredentialRequest
import androidx.credentials.exceptions.ClearCredentialException
import androidx.credentials.exceptions.GetCredentialCancellationException
import androidx.credentials.exceptions.GetCredentialException
import androidx.credentials.exceptions.NoCredentialException
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential
import com.google.android.libraries.identity.googleid.GoogleIdTokenParsingException
import expo.modules.kotlin.Promise
import expo.modules.kotlin.exception.CodedException
import expo.modules.kotlin.modules.Module
import expo.modules.kotlin.modules.ModuleDefinition
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch

/**
 * Credential Manager + "Sign in with Google" (PRODUCT_PROMPT §7, ADR-025). Sunucunun ürettiği nonce
 * ID token'a gömülür; token yalnızca JS'e döner, loglanmaz ve saklanmaz.
 */
class GoogleCredentialModule : Module() {
  private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)

  override fun definition() = ModuleDefinition {
    Name("GoogleCredential")

    AsyncFunction("signInAsync") { serverClientId: String, nonce: String, promise: Promise ->
      val activity = appContext.currentActivity
      if (activity == null) {
        promise.reject(GoogleCredentialException(UNAVAILABLE, "Etkin activity yok"))
        return@AsyncFunction
      }
      val option = GetSignInWithGoogleOption.Builder(serverClientId).setNonce(nonce).build()
      val request = GetCredentialRequest.Builder().addCredentialOption(option).build()
      scope.launch {
        try {
          val result = CredentialManager.create(activity).getCredential(activity, request)
          val credential = result.credential
          if (credential is CustomCredential &&
            credential.type == GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL
          ) {
            promise.resolve(GoogleIdTokenCredential.createFrom(credential.data).idToken)
          } else {
            promise.reject(GoogleCredentialException(FAILED, "Beklenmeyen kimlik türü"))
          }
        } catch (e: GetCredentialCancellationException) {
          promise.reject(GoogleCredentialException(CANCELED, "İptal edildi"))
        } catch (e: NoCredentialException) {
          promise.reject(GoogleCredentialException(NO_CREDENTIAL, "Google hesabı yok"))
        } catch (e: GetCredentialException) {
          promise.reject(GoogleCredentialException(FAILED, e.type))
        } catch (e: GoogleIdTokenParsingException) {
          promise.reject(GoogleCredentialException(FAILED, "ID token ayrıştırılamadı"))
        }
      }
    }

    AsyncFunction("clearStateAsync") { promise: Promise ->
      val context = appContext.reactContext
      if (context == null) {
        promise.resolve(null)
        return@AsyncFunction
      }
      scope.launch {
        try {
          CredentialManager.create(context).clearCredentialState(ClearCredentialStateRequest())
        } catch (e: ClearCredentialException) {
          // Çıkış yerelde zaten tamamlandı; sağlayıcı durumu temizlenemese de akış sürer.
        }
        promise.resolve(null)
      }
    }

    OnDestroy {
      scope.cancel()
    }
  }

  private class GoogleCredentialException(code: String, message: String) : CodedException(code, message, null)

  private companion object {
    const val CANCELED = "ERR_GOOGLE_CANCELED"
    const val NO_CREDENTIAL = "ERR_GOOGLE_NO_CREDENTIAL"
    const val UNAVAILABLE = "ERR_GOOGLE_UNAVAILABLE"
    const val FAILED = "ERR_GOOGLE_SIGN_IN"
  }
}
