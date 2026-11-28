package ai.copcatan.overlay.source

import ai.copcatan.overlay.api.ApiClient
import ai.copcatan.overlay.api.OverlayApi
import ai.copcatan.overlay.api.RemoteSuggestionSource
import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.ChatGoal
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.ProfileScreenOutcome
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.ReportReason
import ai.copcatan.overlay.model.Speaker
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import ai.copcatan.overlay.model.Tone
import ai.copcatan.overlay.session.OverlaySettings
import android.content.Context
import kotlinx.coroutines.delay

/**
 * YALNIZCA debug derleme: anahtarlar gelene kadar paneli yerel örnek veriyle geliştirmek için (ADR-030). Ekran
 * gerçekte analiz edilmez (panel bunu "önizleme" uyarısıyla söyler); görüntü hiçbir yere gönderilmez, çağıran
 * `use {}` ile hemen siler. Release derlemesinde bu dosya yoktur.
 */
object SuggestionSources {
  /**
   * JS API ayarını yalnızca `EXPO_PUBLIC_SUGGESTION_SOURCE=remote` ile iterse gerçek istemci kullanılır (ADR-053);
   * yoksa yerel önizleme. Debug'da imzasız zarf anahtarı kabul edilir (yerel sunucunun anahtarı süreç ömürlü).
   */
  fun create(@Suppress("UNUSED_PARAMETER") context: Context): SuggestionSource =
    if (OverlayApi.config != null) RemoteSuggestionSource(ApiClient({ OverlayApi.config }, requireSignedKey = false))
    else PreviewSuggestionSource()
}

/** Önizleme ton düzeltmesinin döndürdüğü ton: "Tekrar üret" tonu korur, "Daha X" kartı X tonuna geçirir. */
internal fun previewRefinedTone(current: Tone, action: RefineAction): Tone = when (action) {
  RefineAction.REGENERATE -> current
  RefineAction.MORE_FLIRTY -> Tone.FLIRTY
  RefineAction.MORE_BOLD -> Tone.BOLD
  RefineAction.MORE_DISTANT -> Tone.DISTANT
  RefineAction.MORE_FRIENDLY -> Tone.FRIENDLY
}

private class PreviewSuggestionSource : SuggestionSource {
  override val isPreview: Boolean = true

  private var round = 0
  private val cursor = mutableMapOf<String, Int>()

  override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome {
    delay(LATENCY_MS)
    // Sunucu 402 insufficient_credits davranışı: bakiye bitince panel mağazaya yönlendirir.
    if ((OverlaySettings.credits.value ?: 1) <= 0) return AnalyzeOutcome.Failure(FailureReason.INSUFFICIENT_CREDITS)
    round++
    val chat = request.mode == AnalysisMode.CHAT
    return AnalyzeOutcome.Success(
      suggestions = threeTones(chat, request.language),
      contextToken = "preview-context-$round",
      detectedMode = null,
      // Sohbet önizlemesinde her ikinci analizde konuşan sorusu ve "cüretkar" yönlendirmede engel örneği gösterilir.
      speakerUncertain = chat && round % 2 == 1,
      lastSpeaker = if (chat) Speaker.OTHER else Speaker.UNKNOWN,
      goalBlocked = chat && request.goal == ChatGoal.STEER_BOLD && round % 2 == 0,
    )
  }

  override suspend fun correctSpeaker(contextToken: String, lastSpeaker: Speaker): AnalyzeOutcome {
    delay(LATENCY_MS)
    round++
    return AnalyzeOutcome.Success(
      suggestions = threeTones(chat = true, OverlaySettings.language.value),
      contextToken = "preview-context-$round",
      detectedMode = null,
      lastSpeaker = lastSpeaker,
    )
  }

  private var profileScreens = 0

  /** Sunucu davranışı: her ekran sayılır, hak kademesi 1–5/6–20/21–50 = 1/2/3 (önizlemede sabit). */
  override suspend fun addProfileScreen(image: CapturedImage, profileToken: String?, language: String): ProfileScreenOutcome {
    delay(LATENCY_MS / 3)
    profileScreens = if (profileToken == null) 1 else (profileScreens + 1).coerceAtMost(MAX_PROFILE_SCREENS)
    val cost = when {
      profileScreens <= 5 -> 1
      profileScreens <= 20 -> 2
      else -> 3
    }
    return ProfileScreenOutcome.Progress("preview-profile", profileScreens, cost, MAX_PROFILE_SCREENS, counted = true)
  }

  override suspend fun generateProfile(profileToken: String, otherPartyAge: Int?, language: String): AnalyzeOutcome {
    delay(LATENCY_MS)
    if ((OverlaySettings.credits.value ?: 1) <= 0) return AnalyzeOutcome.Failure(FailureReason.INSUFFICIENT_CREDITS)
    round++
    return AnalyzeOutcome.Success(
      suggestions = listOf(Tone.DISTANT, Tone.BOLD, Tone.FLIRTY).map { tone ->
        Suggestion("preview-$round-${tone.wire}", tone, next("profile_${tone.wire}", language))
      },
      contextToken = "preview-context-$round",
      detectedMode = null,
      lowPersonalContent = profileScreens == 1,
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

  private fun threeTones(chat: Boolean, language: String): List<Suggestion> =
    listOf(Tone.DISTANT, Tone.BOLD, Tone.FLIRTY).map { tone ->
      Suggestion("preview-$round-${tone.wire}", tone, next(if (chat) "chat_${tone.wire}" else tone.wire, language))
    }

  override suspend fun refine(
    contextToken: String,
    suggestion: Suggestion,
    currentText: String,
    action: RefineAction,
  ): RefineOutcome {
    delay(LATENCY_MS)
    round++
    // Gerçek uçta "daha X" kartı bir kademe kaydırır ve yanıt yeni tonu taşır (§4.1, §4.7); önizlemede hedef tonun
    // havuzundan sıradaki örnek gelir ve kart etiketi o tona geçer.
    val tone = previewRefinedTone(suggestion.tone, action)
    val pool = tone.wire
    var text = next(pool, OverlaySettings.language.value)
    if (text == currentText) text = next(pool, OverlaySettings.language.value)
    return RefineOutcome.Success(
      suggestion = Suggestion(id = "preview-$round-${tone.wire}", tone = tone, text = text),
      contextToken = "preview-context-$round",
      ceilingReached = false,
    )
  }

  private fun next(pool: String, language: String): String {
    val texts = (if (language == "tr") TR else EN).getValue(pool)
    val index = cursor.getOrDefault("$language/$pool", 0)
    cursor["$language/$pool"] = index + 1
    return texts[index % texts.size]
  }

  companion object {
    private const val LATENCY_MS = 900L
    private const val FRIENDLY = "friendly"
    private const val MAX_PROFILE_SCREENS = 50
    private val TR = mapOf(
      "distant" to listOf(
        "bu fotoğraftaki ışık çok iyi, nerede çekildi?",
        "arka plandaki yer tanıdık geldi, orası neresi",
        "fotoğrafı sen mi çektin yoksa biri mi yardım etti",
      ),
      "bold" to listOf(
        "o manzarayı tek başına mı keşfettin yoksa rehberin mi vardı",
        "bahse girerim oraya ilk giden sen değilsin ama en iyi pozu sen vermişsin",
        "itiraf et, o fotoğraf için en az on deneme yaptın",
      ),
      "flirty" to listOf(
        "böyle bir gün batımını paylaşacak birini arıyor gibisin 🙂",
        "o manzara güzel ama kadrajdaki gülümseme daha çok dikkatimi çekti",
        "bir dahaki gün batımında rehberlik teklifim geçerli",
      ),
      FRIENDLY to listOf(
        "harika bir yer seçmişsin, oraya ben de gitmek istiyorum",
        "bu fotoğraf iyi bir hafta sonu hikâyesine benziyor, anlatsana",
      ),
      "chat_distant" to listOf("ilk kampta çadır kurmak cesaret ister, nereye gittiniz", "kamp nasıl geçti, uyuyabildin mi bari"),
      "chat_bold" to listOf("ilk seferde çadır kurduysan bence gizli yeteneğin var, kanıt fotoğraf lazım", "kampı sen planladıysan bir dahakine rehberliği bana bırak"),
      "chat_flirty" to listOf("bir dahaki kampa ateşi yakacak biri lazımsa aday hazır", "yıldızları anlatacak biri olsa kamp daha mı güzel olurdu"),
      "profile_distant" to listOf("tırmanışa ne zaman başladın, salonda mı yoksa kayada mı daha rahatsın", "kahveyi filtre mi seversin yoksa demlik mi"),
      "profile_bold" to listOf("bence duvarda benden hızlısın ama bunu bir gün kanıtlaman lazım", "en iyi kahveciyi bildiğini iddia ediyorum, itiraz eden kaybeder"),
      "profile_flirty" to listOf("bir gün beraber tırmanırsak ipi sana emanet ederim, kahveler benden", "kedin onay verirse bir kahveye ne dersin"),
    )
    private val EN = mapOf(
      "distant" to listOf(
        "the light in this one is great, where was it taken?",
        "that place in the back looks familiar, where is it",
        "did you take this one or did someone help",
      ),
      "bold" to listOf(
        "did you find that view on your own or did someone show you",
        "bet you weren't the first one there but you got the best shot",
        "be honest, how many tries did that photo take",
      ),
      "flirty" to listOf(
        "looks like a sunset that needs company 🙂",
        "the view is nice but the smile in the frame caught my eye more",
        "my offer to be your sunset guide next time still stands",
      ),
      FRIENDLY to listOf(
        "great spot, now i want to go there too",
        "this looks like a good weekend story, tell me",
      ),
      "chat_distant" to listOf("first time camping and you built the tent yourself? where did you go", "how was the trip, did you get any sleep"),
      "chat_bold" to listOf("tent on the first try means hidden talent, i need photo proof", "if you planned it, next time i'm taking over as guide"),
      "chat_flirty" to listOf("if the next trip needs someone to light the fire, i'm volunteering", "would the stars be better with someone naming them for you"),
      "profile_distant" to listOf("how long have you been climbing, gym or real rock", "filter coffee or espresso, important question"),
      "profile_bold" to listOf("i bet you're faster on the wall than me, prove it someday", "i claim i know the best coffee spot in town, fight me"),
      "profile_flirty" to listOf("if we ever climb together i'll trust you with the rope, coffee's on me", "if your cat approves, how about a coffee"),
    )
  }
}
