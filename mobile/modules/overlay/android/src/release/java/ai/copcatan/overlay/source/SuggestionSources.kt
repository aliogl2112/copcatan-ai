package ai.copcatan.overlay.source

import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.ProfileScreenOutcome
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.Speaker
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import android.content.Context

/**
 * Release: gerçek `/v1/suggestions` istemcisi anahtarlar gelince bağlanır (ADR-030). O zamana kadar sahte veri
 * yayına çıkmaz; panel "servis kullanılamıyor" gösterir.
 */
object SuggestionSources {
  fun create(@Suppress("UNUSED_PARAMETER") context: Context): SuggestionSource = UnavailableSource
}

private object UnavailableSource : SuggestionSource {
  override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome =
    AnalyzeOutcome.Failure(FailureReason.UNAVAILABLE)

  override suspend fun refine(
    contextToken: String,
    suggestion: Suggestion,
    currentText: String,
    action: RefineAction,
  ): RefineOutcome = RefineOutcome.Failure(FailureReason.UNAVAILABLE)

  override suspend fun correctSpeaker(contextToken: String, lastSpeaker: Speaker): AnalyzeOutcome =
    AnalyzeOutcome.Failure(FailureReason.UNAVAILABLE)

  override suspend fun addProfileScreen(image: CapturedImage, profileToken: String?, language: String): ProfileScreenOutcome =
    ProfileScreenOutcome.Failure(FailureReason.UNAVAILABLE)

  override suspend fun generateProfile(profileToken: String, otherPartyAge: Int?, language: String): AnalyzeOutcome =
    AnalyzeOutcome.Failure(FailureReason.UNAVAILABLE)
}
