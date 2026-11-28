package ai.copcatan.overlay

import ai.copcatan.overlay.capture.CaptureResult
import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AgeMode
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.ChatGoal
import ai.copcatan.overlay.model.ChatTarget
import ai.copcatan.overlay.model.NormalizedPoint
import ai.copcatan.overlay.model.ProfileScreenOutcome
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.ReportReason
import ai.copcatan.overlay.model.Speaker
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import ai.copcatan.overlay.model.Tone
import ai.copcatan.overlay.panel.ModeStore
import ai.copcatan.overlay.panel.PanelController
import ai.copcatan.overlay.panel.PanelState
import ai.copcatan.overlay.panel.RequestSettings
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PanelControllerTest {
  private class FakeSource : SuggestionSource {
    val analyzed = mutableListOf<AnalyzeRequest>()
    var imageWasOpenDuringCall = false
    var analyzeResult: AnalyzeOutcome = AnalyzeOutcome.Success(
      listOf(Tone.DISTANT, Tone.BOLD, Tone.FLIRTY).map { Suggestion("s-${it.wire}", it, "metin ${it.wire}") },
      contextToken = "ctx-1",
      detectedMode = null,
    )
    var refineResult: RefineOutcome? = null
    val refines = mutableListOf<Triple<String, String, RefineAction>>()

    override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome {
      imageWasOpenDuringCall = !image.isClosed
      analyzed += request
      return analyzeResult
    }

    val corrections = mutableListOf<Pair<String, Speaker>>()
    val votes = mutableListOf<Pair<String, Boolean>>()
    val reports = mutableListOf<Triple<String, String, ReportReason>>()
    var feedbackOk = true

    override suspend fun feedback(suggestion: Suggestion, helpful: Boolean): Boolean {
      votes += suggestion.id to helpful
      return feedbackOk
    }

    override suspend fun report(suggestion: Suggestion, text: String, reason: ReportReason): Boolean {
      reports += Triple(suggestion.id, text, reason)
      return feedbackOk
    }
    val profileTokens = mutableListOf<String?>()
    val generatedFrom = mutableListOf<String>()
    var profileImageOpen = false
    var profileOutcome: ((Int) -> ProfileScreenOutcome)? = null

    override suspend fun addProfileScreen(image: CapturedImage, profileToken: String?, language: String): ProfileScreenOutcome {
      profileImageOpen = !image.isClosed
      profileTokens += profileToken
      val screens = profileTokens.size
      return profileOutcome?.invoke(screens)
        ?: ProfileScreenOutcome.Progress("pt-$screens", screens, if (screens <= 5) 1 else 2, 50, counted = true)
    }

    override suspend fun generateProfile(profileToken: String, otherPartyAge: Int?, language: String): AnalyzeOutcome {
      generatedFrom += profileToken
      return AnalyzeOutcome.Success(
        listOf(Tone.DISTANT, Tone.BOLD, Tone.FLIRTY).map { Suggestion("p-${it.wire}", it, "ilk mesaj ${it.wire}") },
        contextToken = "ctx-profile",
        detectedMode = null,
        lowPersonalContent = true,
      )
    }

    override suspend fun correctSpeaker(contextToken: String, lastSpeaker: Speaker): AnalyzeOutcome {
      corrections += contextToken to lastSpeaker
      return AnalyzeOutcome.Success(
        listOf(Tone.DISTANT, Tone.BOLD, Tone.FLIRTY).map { Suggestion("c-${it.wire}", it, "düzeltilmiş ${it.wire}") },
        contextToken = "ctx-fixed",
        detectedMode = null,
        lastSpeaker = lastSpeaker,
      )
    }

    override suspend fun refine(contextToken: String, suggestion: Suggestion, currentText: String, action: RefineAction): RefineOutcome {
      refines += Triple(contextToken, currentText, action)
      return refineResult ?: RefineOutcome.Success(suggestion.copy(id = "r-1", text = "yeni"), "ctx-2", ceilingReached = true)
    }
  }

  private class MemoryModeStore(var mode: AnalysisMode = AnalysisMode.CHAT) : ModeStore {
    override fun load() = mode

    override fun save(mode: AnalysisMode) {
      this.mode = mode
    }
  }

  private val source = FakeSource()
  private val modeStore = MemoryModeStore()
  private var captures = 0
  private var lastImage: CapturedImage? = null
  private var captureResult: () -> CaptureResult = {
    CaptureResult.Ok(CapturedImage(byteArrayOf(9, 9, 9), 1, 1).also { lastImage = it })
  }

  // Dispatchers.Unconfined: launch gövdesi askıya alınmadan çağrı içinde tamamlanır.
  private val controller = PanelController(
    scope = CoroutineScope(Dispatchers.Unconfined),
    source = source,
    capture = {
      captures++
      captureResult()
    },
    settings = { RequestSettings("tr", detectLanguage = false) },
    modeStore = modeStore,
    onGenerated = { generated++ },
  )

  private var generated = 0

  @Test
  fun `kendiliginden analiz yok - acmak yakalama yapmaz`() {
    controller.open()
    assertTrue(controller.state.value is PanelState.Options)
    assertEquals(0, captures)
    assertTrue(source.analyzed.isEmpty())
  }

  @Test
  fun `analiz tek yakalama yapar, uc kart doner, goruntu sonra silinir`() {
    controller.open()
    controller.selectMode(AnalysisMode.IMAGE)
    controller.analyze()

    val state = controller.state.value as PanelState.Results
    assertEquals(3, state.cards.size)
    assertEquals(1, captures)
    assertTrue(source.imageWasOpenDuringCall)
    assertTrue(lastImage!!.isClosed)
    assertEquals(AnalyzeRequest(AnalysisMode.IMAGE, null, "tr", false), source.analyzed.single())
    assertEquals(AnalysisMode.IMAGE, modeStore.mode)
  }

  @Test
  fun `18 alti veya gecersiz elle yas istek olusturmaz`() {
    controller.open()
    controller.selectAgeMode(AgeMode.MANUAL)
    for (age in listOf("17", "5", "", "0")) {
      controller.setManualAge(age)
      controller.analyze()
      val options = (controller.state.value as PanelState.Options).options
      assertTrue(options.ageError)
    }
    assertEquals(0, captures)
    controller.setManualAge("24")
    controller.analyze()
    assertEquals(24, source.analyzed.single().otherPartyAge)
  }

  @Test
  fun `FLAG_SECURE ve yakalama hatasi kullaniciya bildirilir`() {
    captureResult = { CaptureResult.Secure }
    controller.open()
    controller.analyze()
    assertEquals(FailureReason.SECURE_CONTENT, (controller.state.value as PanelState.Failed).reason)

    captureResult = { CaptureResult.Failed }
    controller.analyze()
    assertEquals(FailureReason.CAPTURE, (controller.state.value as PanelState.Failed).reason)
    assertTrue(source.analyzed.isEmpty())
  }

  @Test
  fun `unsupported ve bos yanit hata olarak gosterilir`() {
    source.analyzeResult = AnalyzeOutcome.Failure(FailureReason.UNSUPPORTED)
    controller.open()
    controller.analyze()
    assertEquals(FailureReason.UNSUPPORTED, (controller.state.value as PanelState.Failed).reason)

    source.analyzeResult = AnalyzeOutcome.Success(emptyList(), null, null)
    controller.analyze()
    assertEquals(FailureReason.UNSUPPORTED, (controller.state.value as PanelState.Failed).reason)
  }

  @Test
  fun `farkli mod algilaninca gecis onerilir ve onayla yeniden analiz edilir`() {
    source.analyzeResult = AnalyzeOutcome.Success(
      listOf(Suggestion("a", Tone.FLIRTY, "x")),
      contextToken = "ctx",
      detectedMode = AnalysisMode.IMAGE,
    )
    controller.open()
    controller.analyze()
    assertEquals(AnalysisMode.IMAGE, (controller.state.value as PanelState.Results).modeHint)

    controller.switchMode(AnalysisMode.IMAGE)
    assertEquals(2, captures)
    assertEquals(AnalysisMode.IMAGE, source.analyzed.last().mode)
  }

  @Test
  fun `duzenlenen metin ton duzeltmeye gider, kart yerinde guncellenir`() {
    controller.open()
    controller.analyze()
    controller.startEdit("s-bold")
    controller.editText("s-bold", "benim metnim")
    controller.finishEdit("s-bold")
    controller.refine("s-bold", RefineAction.MORE_FLIRTY)

    assertEquals(Triple("ctx-1", "benim metnim", RefineAction.MORE_FLIRTY), source.refines.single())
    val state = controller.state.value as PanelState.Results
    assertEquals(listOf("s-distant", "r-1", "s-flirty"), state.cards.map { it.suggestion.id })
    assertTrue(state.cards[1].ceilingReached)
    assertEquals("ctx-2", state.contextToken)
    assertEquals(1, captures) // ton düzeltme ekranı yeniden yakalamaz (§4.7)
  }

  @Test
  fun `ton duzeltme kart etiketini yanitin tonuna tasir`() {
    source.refineResult = RefineOutcome.Success(Suggestion("r-2", Tone.FLIRTY, "flortoz metin"), "ctx-2", ceilingReached = false)
    controller.open()
    controller.analyze()
    controller.refine("s-distant", RefineAction.MORE_FLIRTY)

    val card = (controller.state.value as PanelState.Results).cards.first()
    assertEquals("r-2", card.suggestion.id)
    assertEquals(Tone.FLIRTY, card.suggestion.tone)
  }

  @Test
  fun `ton duzeltme hatasi yalnizca o karti etkiler`() {
    source.refineResult = RefineOutcome.Failure(FailureReason.UNAVAILABLE)
    controller.open()
    controller.analyze()
    controller.refine("s-distant", RefineAction.REGENERATE)
    val cards = (controller.state.value as PanelState.Results).cards
    assertEquals(FailureReason.UNAVAILABLE, cards[0].error)
    assertEquals("metin distant", cards[0].text)
    assertNull(cards[1].error)
  }

  @Test
  fun `kapatmak paneli gizler`() {
    controller.open()
    controller.analyze()
    controller.close()
    assertTrue(controller.state.value is PanelState.Hidden)
  }

  @Test
  fun `yas ayristirma sinirlari`() {
    assertNull(PanelController.parseAdultAge("17"))
    assertEquals(18, PanelController.parseAdultAge("18"))
    assertEquals(99, PanelController.parseAdultAge("99"))
    assertNull(PanelController.parseAdultAge("abc"))
  }

  @Test
  fun `rahatsizlikta flort ve curetkar duzeltme gonderilmez`() {
    source.analyzeResult = AnalyzeOutcome.Success(
      listOf(Suggestion("r1", Tone.DISTANT, "kusura bakma"), Suggestion("r2", Tone.FRIENDLY, "geri adım atıyorum")),
      contextToken = "ctx",
      detectedMode = null,
      repair = true,
    )
    controller.open()
    controller.analyze()
    assertTrue((controller.state.value as PanelState.Results).repair)

    controller.refine("r1", RefineAction.MORE_FLIRTY)
    controller.refine("r2", RefineAction.MORE_BOLD)
    assertTrue(source.refines.isEmpty())
    controller.refine("r2", RefineAction.MORE_DISTANT)
    assertEquals(RefineAction.MORE_DISTANT, source.refines.single().third)
  }

  @Test
  fun `kesin sinirda oneri karti yok, kapanis metni korunur`() {
    source.analyzeResult = AnalyzeOutcome.Boundary("anladım, iyi günler")
    controller.open()
    controller.analyze()
    val state = controller.state.value as PanelState.Boundary
    assertEquals("anladım, iyi günler", state.closing)
  }

  @Test
  fun `belirli mesajda kare once secime sunulur, istek yalnizca dokunma konumuyla gider`() {
    controller.open()
    controller.selectTarget(ChatTarget.SELECTED)
    controller.selectGoal(ChatGoal.STEER_FLIRTY)
    controller.analyze()

    val selecting = controller.state.value as PanelState.Selecting
    assertFalse(selecting.image.isClosed)
    assertTrue(source.analyzed.isEmpty())
    assertEquals(0, generated)

    controller.selectPoint(NormalizedPoint(0.3f, 0.6f))
    val request = source.analyzed.single()
    assertEquals(ChatTarget.SELECTED, request.target)
    assertEquals(NormalizedPoint(0.3f, 0.6f), request.selectedPoint)
    assertEquals(ChatGoal.STEER_FLIRTY, request.goal)
    assertTrue(lastImage!!.isClosed)
    assertEquals(1, captures)
    assertEquals(1, generated)
    assertTrue(controller.state.value is PanelState.Results)
  }

  @Test
  fun `secimden vazgecmek kareyi siler ve istek gondermez`() {
    controller.open()
    controller.selectTarget(ChatTarget.SELECTED)
    controller.analyze()
    controller.backToOptions()
    assertTrue(lastImage!!.isClosed)
    controller.selectPoint(NormalizedPoint(0.5f, 0.5f))
    assertTrue(source.analyzed.isEmpty())

    controller.analyze()
    controller.close()
    assertTrue(lastImage!!.isClosed)
    assertTrue(source.analyzed.isEmpty())
  }

  @Test
  fun `gorsel modda hedef ve amac gonderilmez`() {
    controller.open()
    controller.selectTarget(ChatTarget.SELECTED)
    controller.selectGoal(ChatGoal.REVIVE)
    controller.selectMode(AnalysisMode.IMAGE)
    controller.analyze()
    val request = source.analyzed.single()
    assertEquals(ChatTarget.GENERAL, request.target)
    assertEquals(ChatGoal.REPLY, request.goal)
  }

  @Test
  fun `dusuk konusan guveninde soru sorulur, farkli cevap ekransiz yeniden uretir`() {
    source.analyzeResult = AnalyzeOutcome.Success(
      listOf(Suggestion("a", Tone.DISTANT, "x")),
      contextToken = "ctx-1",
      detectedMode = null,
      speakerUncertain = true,
      lastSpeaker = Speaker.OTHER,
    )
    controller.open()
    controller.analyze()
    assertTrue((controller.state.value as PanelState.Results).speakerQuestion)

    controller.answerSpeaker(lastFromOther = false)
    assertEquals(listOf("ctx-1" to Speaker.USER), source.corrections)
    val fixed = controller.state.value as PanelState.Results
    assertFalse(fixed.speakerQuestion)
    assertEquals("ctx-fixed", fixed.contextToken)
    assertEquals(1, captures)
    assertEquals(2, generated)
  }

  @Test
  fun `konusan dogruysa yalnizca soru kapanir`() {
    source.analyzeResult = AnalyzeOutcome.Success(
      listOf(Suggestion("a", Tone.DISTANT, "x")),
      contextToken = "ctx-1",
      detectedMode = null,
      speakerUncertain = true,
      lastSpeaker = Speaker.OTHER,
    )
    controller.open()
    controller.analyze()
    controller.answerSpeaker(lastFromOther = true)
    assertFalse((controller.state.value as PanelState.Results).speakerQuestion)
    assertTrue(source.corrections.isEmpty())
  }

  @Test
  fun `engellenen amac ve yetersiz hak panelde gosterilir`() {
    source.analyzeResult = AnalyzeOutcome.Success(listOf(Suggestion("a", Tone.DISTANT, "x")), "ctx", null, goalBlocked = true)
    controller.open()
    controller.analyze()
    assertTrue((controller.state.value as PanelState.Results).goalBlocked)

    source.analyzeResult = AnalyzeOutcome.Failure(FailureReason.INSUFFICIENT_CREDITS)
    controller.analyze()
    assertEquals(FailureReason.INSUFFICIENT_CREDITS, (controller.state.value as PanelState.Failed).reason)
    assertEquals(1, generated)
  }

  @Test
  fun `profilde ekran ekle hak dusurmez, kare silinir, uret yalnizca notlardan uretir`() {
    controller.open()
    controller.selectMode(AnalysisMode.PROFILE)
    controller.analyze()
    assertTrue(source.generatedFrom.isEmpty()) // ekran yokken Üret çalışmaz

    repeat(6) { controller.addProfileScreen() }
    val options = (controller.state.value as PanelState.Options).options
    assertEquals(6, options.profile.screens)
    assertEquals(2, options.profile.cost)
    assertEquals(listOf(null, "pt-1", "pt-2", "pt-3", "pt-4", "pt-5"), source.profileTokens)
    assertTrue(source.profileImageOpen)
    assertTrue(lastImage!!.isClosed)
    assertEquals(0, generated)
    assertTrue(source.analyzed.isEmpty())

    controller.analyze()
    assertEquals(listOf("pt-6"), source.generatedFrom)
    assertEquals(6, captures) // Üret ekranı yeniden okumaz
    val results = controller.state.value as PanelState.Results
    assertTrue(results.lowPersonalContent)
    assertEquals(1, generated)
  }

  @Test
  fun `profil ilerlemesi panel kapanip acilinca korunur, yeni profil sifirlar`() {
    controller.open()
    controller.selectMode(AnalysisMode.PROFILE)
    controller.addProfileScreen()
    controller.close()
    modeStore.mode = AnalysisMode.PROFILE
    controller.open()
    assertEquals(1, (controller.state.value as PanelState.Options).options.profile.screens)

    controller.resetProfile()
    assertEquals(0, (controller.state.value as PanelState.Options).options.profile.screens)
    controller.addProfileScreen()
    assertEquals(null, source.profileTokens.last())
  }

  @Test
  fun `profil olmayan ekran sayilmaz, resit olmama kilidi oturumu siler`() {
    controller.open()
    controller.selectMode(AnalysisMode.PROFILE)
    source.profileOutcome = { ProfileScreenOutcome.Progress(null, 0, null, 50, counted = false) }
    controller.addProfileScreen()
    val progress = (controller.state.value as PanelState.Options).options.profile
    assertEquals(0, progress.screens)
    assertEquals(FailureReason.UNSUPPORTED, progress.notice)

    source.profileOutcome = { ProfileScreenOutcome.Locked }
    controller.addProfileScreen()
    assertEquals(FailureReason.RESTRICTED, (controller.state.value as PanelState.Failed).reason)
    controller.backToOptions()
    assertEquals(0, (controller.state.value as PanelState.Options).options.profile.screens)
  }

  @Test
  fun `oy kart basina bir kez gider, basarisizsa geri alinir`() {
    controller.open()
    controller.analyze()
    controller.vote("s-bold", true)
    controller.vote("s-bold", false)
    assertEquals(listOf("s-bold" to true), source.votes)
    assertEquals(true, (controller.state.value as PanelState.Results).cards[1].vote)

    source.feedbackOk = false
    controller.vote("s-flirty", false)
    assertNull((controller.state.value as PanelState.Results).cards[2].vote)
  }

  @Test
  fun `bildir duzenlenmis metni ve nedeni gonderir, ekran yeniden okunmaz`() {
    controller.open()
    controller.analyze()
    controller.startEdit("s-distant")
    controller.editText("s-distant", "duzenlenmis")
    controller.finishEdit("s-distant")
    controller.toggleReport("s-distant")
    assertTrue((controller.state.value as PanelState.Results).cards[0].reporting)

    controller.report("s-distant", ReportReason.HARASSMENT)
    controller.report("s-distant", ReportReason.OTHER)
    assertEquals(listOf(Triple("s-distant", "duzenlenmis", ReportReason.HARASSMENT)), source.reports)
    val card = (controller.state.value as PanelState.Results).cards[0]
    assertTrue(card.reported)
    assertFalse(card.reporting)
    assertEquals(1, captures)
  }
}
