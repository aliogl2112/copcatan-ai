package ai.copcatan.overlay.source

import ai.copcatan.overlay.R
import ai.copcatan.overlay.api.ApiClient
import ai.copcatan.overlay.api.OverlayApi
import ai.copcatan.overlay.api.RemoteSuggestionSource
import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.NormalizedPoint
import ai.copcatan.overlay.model.ProfileScreenOutcome
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.ReportReason
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import ai.copcatan.overlay.model.Tone
import ai.copcatan.overlay.session.OverlaySettings
import ai.copcatan.overlay.ui.localizedResources
import android.content.Context
import kotlinx.coroutines.delay

/**
 * YALNIZCA debug derleme (ADR-030, ADR-061). Ekran cihazda gerçekten okunur (ML Kit: metin ve görsel etiketleri), panel
 * okunanları gösterir; öneri metinleri ise yerel örnek havuzundan gelir (gerçek model ücretli). Görüntü hiçbir yere
 * gönderilmez, çağıran `use {}` ile hemen siler. Release derlemesinde bu dosya yoktur.
 */
object SuggestionSources {
  /**
   * JS API ayarını yalnızca `EXPO_PUBLIC_SUGGESTION_SOURCE=remote` ile iterse gerçek istemci kullanılır (ADR-053);
   * yoksa yerel önizleme. Debug'da imzasız zarf anahtarı kabul edilir (yerel sunucunun anahtarı süreç ömürlü).
   */
  fun create(context: Context): SuggestionSource =
    if (OverlayApi.config != null) RemoteSuggestionSource(ApiClient({ OverlayApi.config }, requireSignedKey = false))
    else PreviewSuggestionSource(context.applicationContext, ScreenReader::read)
}

/**
 * Önizleme ton düzeltmesi sunucuyla aynı kuralda (ADR-061): kartın tonu hiç değişmez, yoğunluk 0..3 arasında kayar;
 * sınırda düğmeye basılırsa `ceilingReached` döner.
 */
internal fun previewIntensity(tone: Tone, intensity: Int, action: RefineAction): Pair<Int, Boolean> {
  val step = when (action) {
    RefineAction.REGENERATE -> 0
    RefineAction.MORE_DISTANT -> if (tone == Tone.DISTANT) 1 else -1
    else -> 1
  }
  val next = (intensity + step).coerceIn(0, 3)
  return next to (step != 0 && next == intensity)
}

internal class PreviewSuggestionSource(
  private val context: Context,
  private val reader: suspend (CapturedImage) -> ScreenRead,
) : SuggestionSource {
  override val isPreview: Boolean = true

  private var round = 0
  private val cursor = mutableMapOf<String, Int>()
  private val intensity = mutableMapOf<String, Int>()
  private var profileScreens = 0
  private val profileSnippets = mutableListOf<String>()

  private fun res(language: String) = localizedResources(context, language)

  override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome {
    val started = System.currentTimeMillis()
    val read = reader(image)
    // Sunucu 402 insufficient_credits davranışı: bakiye bitince panel mağazaya yönlendirir.
    if ((OverlaySettings.credits.value ?: 1) <= 0) return AnalyzeOutcome.Failure(FailureReason.INSUFFICIENT_CREDITS)
    val r = res(request.language)
    val chat = ChatLayout.read(read.lines)
    val turns = chat.turns
    val text = read.lines.filterNot { ChatLayout.isNoise(it.text) }
    if (text.isEmpty() && read.labels.isEmpty()) return AnalyzeOutcome.Failure(FailureReason.UNSUPPORTED)

    val pool: String
    val readout: String
    var detected: AnalysisMode? = null
    if (request.mode == AnalysisMode.CHAT) {
      if (turns.isEmpty()) {
        // Sohbet düzeni yok: model gibi "bu bir fotoğrafa benziyor" önerir.
        detected = AnalysisMode.IMAGE
        pool = "image"
        readout = imageReadout(r, read)
      } else {
        val target = request.selectedPoint?.let { nearest(read.lines, it) }
        val last = turns.last()
        val lastMessage = chat.messages.last()
        pool = when {
          ChatLayout.isDull(turns) -> "revive"
          last.speaker == LineSpeaker.USER && target == null -> "followup"
          else -> "chat"
        }
        val speaker = r.getString(if (last.speaker == LineSpeaker.USER) R.string.overlay_preview_speaker_user else R.string.overlay_preview_speaker_other)
        readout = buildString {
          append(r.getString(R.string.overlay_preview_read_chat, chat.messages.size.toString(), turns.size.toString(), speaker, clip(lastMessage.text)))
          target?.let { append('\n').append(r.getString(R.string.overlay_preview_read_selected, clip(it))) }
          if (pool == "revive") append('\n').append(r.getString(R.string.overlay_preview_read_dull))
        }
      }
    } else {
      if (turns.size >= 4) detected = AnalysisMode.CHAT
      pool = "image"
      readout = imageReadout(r, read)
    }
    waitAtLeast(started)
    round++
    return AnalyzeOutcome.Success(
      suggestions = cards(pool, request.language),
      contextToken = "preview-context-$round",
      detectedMode = detected,
      previewReadout = readout,
    )
  }

  /** Profil "Ekran ekle": ekran cihazda okunur; okunacak içerik yoksa sayılmaz (sunucudaki `counted=false` gibi). */
  override suspend fun addProfileScreen(image: CapturedImage, profileToken: String?, language: String): ProfileScreenOutcome {
    val read = reader(image)
    if (profileToken == null) {
      profileScreens = 0
      profileSnippets.clear()
    }
    val r = res(language)
    val lines = read.lines.map { it.text.trim() }.filter { it.length >= MIN_PROFILE_LINE && !ChatLayout.isNoise(it) }
    if (lines.isEmpty() && read.labels.size < 2) {
      return ProfileScreenOutcome.Progress(
        if (profileScreens == 0) null else "preview-profile", profileScreens, cost(), MAX_PROFILE_SCREENS, counted = false,
        readout = r.getString(R.string.overlay_preview_read_nothing),
      )
    }
    profileScreens = (profileScreens + 1).coerceAtMost(MAX_PROFILE_SCREENS)
    val snippet = (lines.take(3).map(::clip) + read.labels.take(3)).joinToString(" · ")
    profileSnippets += snippet
    return ProfileScreenOutcome.Progress(
      "preview-profile", profileScreens, cost(), MAX_PROFILE_SCREENS, counted = true,
      readout = r.getString(R.string.overlay_preview_read_profile, snippet),
    )
  }

  override suspend fun generateProfile(profileToken: String, otherPartyAge: Int?, language: String): AnalyzeOutcome {
    delay(LATENCY_MS)
    if ((OverlaySettings.credits.value ?: 1) <= 0) return AnalyzeOutcome.Failure(FailureReason.INSUFFICIENT_CREDITS)
    round++
    val r = res(language)
    return AnalyzeOutcome.Success(
      suggestions = cards("profile", language),
      contextToken = "preview-context-$round",
      detectedMode = null,
      lowPersonalContent = profileScreens == 1,
      previewReadout = r.getString(R.string.overlay_preview_read_profile, profileSnippets.joinToString(" | ")),
    )
  }

  /** Önizleme: oy ve bildirim yerelde kabul edilir, hiçbir yere gönderilmez. */
  override suspend fun feedback(suggestion: Suggestion, helpful: Boolean): Boolean {
    delay(LATENCY_MS / 6)
    return true
  }

  override suspend fun report(suggestion: Suggestion, text: String, reason: ReportReason): Boolean {
    delay(LATENCY_MS / 6)
    return true
  }

  override suspend fun refine(contextToken: String, suggestion: Suggestion, currentText: String, action: RefineAction): RefineOutcome {
    delay(LATENCY_MS)
    round++
    val (next, limit) = previewIntensity(suggestion.tone, intensity[suggestion.id] ?: 1, action)
    // Kartın tonu korunur; "Daha mesafeli" yumuşak, güçlendirme güçlü örnek havuzundan gelir.
    val pool = when {
      action == RefineAction.REGENERATE -> "chat"
      next < 1 -> "soft"
      else -> "strong"
    }
    val language = OverlaySettings.language.value
    var text = next("$pool/${suggestion.tone.wire}", language)
    if (text == currentText) text = next("$pool/${suggestion.tone.wire}", language)
    val id = "preview-$round-${suggestion.tone.wire}"
    intensity[id] = next
    return RefineOutcome.Success(Suggestion(id, suggestion.tone, text), "preview-context-$round", ceilingReached = limit)
  }

  private fun cards(pool: String, language: String): List<Suggestion> =
    listOf(Tone.FRIENDLY, Tone.FLIRTY, Tone.BOLD).map { tone ->
      val id = "preview-$round-${tone.wire}"
      intensity[id] = 1
      Suggestion(id, tone, next("$pool/${tone.wire}", language))
    }

  private fun imageReadout(r: android.content.res.Resources, read: ScreenRead): String {
    val words = read.lines.filterNot { ChatLayout.isNoise(it.text) }.joinToString(" ") { it.text.trim() }
    return listOfNotNull(
      read.labels.takeIf { it.isNotEmpty() }?.let { r.getString(R.string.overlay_preview_read_labels, it.joinToString(", ")) },
      words.takeIf { it.isNotBlank() }?.let { r.getString(R.string.overlay_preview_read_text, clip(it)) },
    ).joinToString("\n")
  }

  private fun nearest(lines: List<ReadLine>, point: NormalizedPoint): String? =
    lines.filterNot { ChatLayout.isNoise(it.text) }.minByOrNull { kotlin.math.abs(it.top - point.y) }?.text

  private fun cost(): Int = when {
    profileScreens <= 5 -> 1
    profileScreens <= 20 -> 2
    else -> 3
  }

  private suspend fun waitAtLeast(started: Long) {
    val left = LATENCY_MS - (System.currentTimeMillis() - started)
    if (left > 0) delay(left)
  }

  private fun next(pool: String, language: String): String {
    val texts = (if (language == "tr") PreviewSamples.TR else PreviewSamples.EN).getValue(pool)
    val index = cursor.getOrDefault("$language/$pool", 0)
    cursor["$language/$pool"] = index + 1
    return texts[index % texts.size]
  }

  private fun clip(text: String): String = text.trim().let { if (it.length <= MAX_CLIP) it else it.take(MAX_CLIP).trimEnd() + "…" }

  companion object {
    private const val LATENCY_MS = 900L
    private const val MAX_PROFILE_SCREENS = 50
    private const val MIN_PROFILE_LINE = 8
    private const val MAX_CLIP = 70
  }
}
