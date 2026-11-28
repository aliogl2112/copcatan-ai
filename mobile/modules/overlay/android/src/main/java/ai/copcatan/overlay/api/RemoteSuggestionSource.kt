package ai.copcatan.overlay.api

import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.ChatTarget
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.ProfileScreenOutcome
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.ReportReason
import ai.copcatan.overlay.model.Speaker
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import ai.copcatan.overlay.model.Tone
import java.nio.ByteBuffer
import org.json.JSONArray
import org.json.JSONObject

/**
 * Gerçek `/v1/suggestions` kaynağı (ADR-053). Görüntü yalnızca zarfın içinde gider; çerçeve ve düz metin kopyaları
 * gönderimden sonra sıfırlanır. Yanıt metinleri arayüzde yalnızca düz metin olarak gösterilir.
 */
internal class RemoteSuggestionSource(private val client: ApiClient) : SuggestionSource {
  override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome {
    val header = JSONObject()
      .put("language", request.language)
      .put("detect_language", request.detectLanguage)
      .put("other_party_age", request.otherPartyAge ?: JSONObject.NULL)
      .put("mode", request.mode.wire)
      .put("target", request.target.wire)
      .put("goal", request.goal.wire)
    if (request.target == ChatTarget.SELECTED) {
      val point = request.selectedPoint ?: return AnalyzeOutcome.Failure(FailureReason.GENERIC)
      header.put("selected_point", JSONObject().put("x", point.x.toDouble()).put("y", point.y.toDouble()))
    }
    val frame = frame(header, image.bytes())
    return try {
      analyzeOutcome(client.sealedPost(ANALYZE, frame), request.mode)
    } finally {
      frame.fill(0)
    }
  }

  override suspend fun refine(
    contextToken: String,
    suggestion: Suggestion,
    currentText: String,
    action: RefineAction,
  ): RefineOutcome {
    val body = JSONObject()
      .put("context_token", contextToken)
      .put("suggestion_id", suggestion.id)
      .put("current_text", currentText)
      .put("action", action.wire)
    return when (val result = client.sealedPost(REFINE, bytes(body))) {
      is ApiResult.Error -> RefineOutcome.Failure(failure(result))
      is ApiResult.Ok -> {
        val json = parse(result.body) ?: return RefineOutcome.Failure(FailureReason.GENERIC)
        val card = json.optJSONObject("suggestion")?.let(::suggestion)
        if (json.optString("status") != "ok" || card == null) {
          RefineOutcome.Failure(FailureReason.RESTRICTED)
        } else {
          RefineOutcome.Success(card, json.optString("context_token"), json.optBoolean("ceiling_reached"))
        }
      }
    }
  }

  override suspend fun correctSpeaker(contextToken: String, lastSpeaker: Speaker): AnalyzeOutcome {
    if (lastSpeaker == Speaker.UNKNOWN) return AnalyzeOutcome.Failure(FailureReason.GENERIC)
    val body = JSONObject()
      .put("context_token", contextToken)
      .put("action", "correct_speaker")
      .put("speaker", lastSpeaker.wire)
    return analyzeOutcome(client.sealedPost(REFINE, bytes(body)), AnalysisMode.CHAT)
  }

  override suspend fun addProfileScreen(image: CapturedImage, profileToken: String?, language: String): ProfileScreenOutcome {
    val header = JSONObject().put("language", language).put("profile_token", profileToken ?: JSONObject.NULL)
    val frame = frame(header, image.bytes())
    val result = try {
      client.sealedPost(PROFILE_NOTES, frame)
    } finally {
      frame.fill(0)
    }
    return when (result) {
      is ApiResult.Error -> ProfileScreenOutcome.Failure(failure(result))
      is ApiResult.Ok -> {
        val json = parse(result.body) ?: return ProfileScreenOutcome.Failure(FailureReason.GENERIC)
        val status = json.optString("status")
        if (status == "minor_suspected") return ProfileScreenOutcome.Locked
        ProfileScreenOutcome.Progress(
          profileToken = json.optStringOrNull("profile_token"),
          screens = json.optInt("screens"),
          cost = if (json.isNull("cost")) null else json.optInt("cost"),
          maxScreens = json.optInt("max_screens"),
          counted = status == "ok" && json.optInt("notes_added") > 0,
          full = status == "full",
        )
      }
    }
  }

  override suspend fun generateProfile(profileToken: String, otherPartyAge: Int?, language: String): AnalyzeOutcome {
    val body = JSONObject().put("profile_token", profileToken).put("other_party_age", otherPartyAge ?: JSONObject.NULL)
    return analyzeOutcome(client.sealedPost(PROFILE_GENERATE, bytes(body)), AnalysisMode.PROFILE)
  }

  override suspend fun feedback(suggestion: Suggestion, helpful: Boolean): Boolean =
    client.jsonPost(FEEDBACK, JSONObject().put("tone", toneWire(suggestion.tone)).put("helpful", helpful)) is ApiResult.Ok

  override suspend fun report(suggestion: Suggestion, text: String, reason: ReportReason): Boolean =
    client.jsonPost(
      REPORTS,
      JSONObject().put("tone", toneWire(suggestion.tone)).put("text", text).put("reason", reason.wire),
    ) is ApiResult.Ok

  internal companion object {
    const val ANALYZE = "/v1/suggestions/analyze"
    const val REFINE = "/v1/suggestions/refine"
    const val PROFILE_NOTES = "/v1/suggestions/profile/notes"
    const val PROFILE_GENERATE = "/v1/suggestions/profile/generate"
    const val FEEDBACK = "/v1/suggestions/feedback"
    const val REPORTS = "/v1/suggestions/reports"

    /** Sunucu ton adları Türkçedir (`Wire.Tone`). */
    private val TONES = mapOf(
      "mesafeli" to Tone.DISTANT,
      "curetkar" to Tone.BOLD,
      "flortoz" to Tone.FLIRTY,
      "arkadasca" to Tone.FRIENDLY,
    )

    fun toneWire(tone: Tone): String = TONES.entries.first { it.value == tone }.key

    /** `[u32 big-endian başlık uzunluğu][başlık JSON][görsel]` (sunucu `AnalyzeFrame`). */
    fun frame(header: JSONObject, image: ByteArray): ByteArray {
      val head = header.toString().toByteArray(Charsets.UTF_8)
      return ByteBuffer.allocate(4 + head.size + image.size).putInt(head.size).put(head).put(image).array()
    }

    fun analyzeOutcome(result: ApiResult, requested: AnalysisMode): AnalyzeOutcome {
      if (result is ApiResult.Error) return AnalyzeOutcome.Failure(failure(result))
      val json = parse((result as ApiResult.Ok).body) ?: return AnalyzeOutcome.Failure(FailureReason.GENERIC)
      return when (json.optString("status")) {
        "boundary" -> AnalyzeOutcome.Boundary(json.optStringOrNull("exit_advice"))
        "unsupported" -> AnalyzeOutcome.Failure(FailureReason.UNSUPPORTED)
        "ok" -> success(json, requested)
        else -> AnalyzeOutcome.Failure(FailureReason.RESTRICTED)
      }
    }

    private fun success(json: JSONObject, requested: AnalysisMode): AnalyzeOutcome {
      val cards = json.optJSONArray("suggestions").objects().mapNotNull(::suggestion)
      if (cards.isEmpty()) return AnalyzeOutcome.Failure(FailureReason.GENERIC)
      val detected = AnalysisMode.fromWire(json.optString("detected_mode"))
      val turns = json.optJSONArray("turns").objects()
      return AnalyzeOutcome.Success(
        suggestions = cards,
        contextToken = json.optStringOrNull("context_token"),
        detectedMode = detected?.takeIf { it != requested },
        repair = json.optString("other_party_signal") == "uncomfortable",
        speakerUncertain = json.optString("speaker_confidence") == "low",
        lastSpeaker = Speaker.fromWire(turns.lastOrNull()?.optString("speaker")),
        goalBlocked = json.optString("goal_status") == "blocked",
        lowPersonalContent = json.optBoolean("low_personal_content"),
      )
    }

    fun failure(error: ApiResult.Error): FailureReason = when {
      error.status == 402 -> FailureReason.INSUFFICIENT_CREDITS
      error.status == 415 -> FailureReason.CAPTURE
      error.code == "tone_locked" -> FailureReason.RESTRICTED
      error.status == 0 || error.status == 401 || error.status == 403 || error.status == 429 || error.status >= 500 ->
        FailureReason.UNAVAILABLE
      else -> FailureReason.GENERIC
    }

    private fun suggestion(json: JSONObject): Suggestion? {
      val tone = TONES[json.optString("tone")] ?: return null
      val id = json.optStringOrNull("id") ?: return null
      val text = json.optStringOrNull("text") ?: return null
      return Suggestion(id, tone, text)
    }

    private fun parse(body: ByteArray): JSONObject? = try {
      JSONObject(String(body, Charsets.UTF_8))
    } catch (_: Exception) {
      null
    } finally {
      body.fill(0)
    }

    private fun bytes(json: JSONObject): ByteArray = json.toString().toByteArray(Charsets.UTF_8)

    private fun JSONArray?.objects(): List<JSONObject> =
      if (this == null) emptyList() else (0 until length()).mapNotNull { optJSONObject(it) }

    private fun JSONObject.optStringOrNull(name: String): String? =
      if (isNull(name)) null else optString(name).takeIf { it.isNotEmpty() }
  }
}
