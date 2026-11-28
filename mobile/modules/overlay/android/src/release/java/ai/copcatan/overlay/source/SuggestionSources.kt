package ai.copcatan.overlay.source

import ai.copcatan.overlay.api.ApiClient
import ai.copcatan.overlay.api.OverlayApi
import ai.copcatan.overlay.api.RemoteSuggestionSource
import ai.copcatan.overlay.model.SuggestionSource
import android.content.Context

/**
 * Release: gerçek `/v1/suggestions` istemcisi (ADR-053). Sahte veri yayına çıkmaz. Zarf anahtarı uygulamaya
 * sabitlenmiş imza anahtarıyla doğrulanmadan kullanılmaz; API ayarı veya imza anahtarı yoksa panel "servis
 * kullanılamıyor" gösterir.
 */
object SuggestionSources {
  fun create(@Suppress("UNUSED_PARAMETER") context: Context): SuggestionSource =
    RemoteSuggestionSource(ApiClient({ OverlayApi.config }, requireSignedKey = true))
}
