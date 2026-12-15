package ai.copcatan.overlay

import ai.copcatan.overlay.capture.CaptureResult
import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AgeMode
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.ChatTarget
import ai.copcatan.overlay.model.CropRect
import ai.copcatan.overlay.model.NormalizedPoint
import ai.copcatan.overlay.model.ProfileScreenOutcome
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.ScreenCheck
import ai.copcatan.overlay.model.Gender
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.ReportReason
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import ai.copcatan.overlay.model.Tone
import ai.copcatan.overlay.panel.HeldFrame
import ai.copcatan.overlay.panel.ModeStore
import ai.copcatan.overlay.panel.PanelController
import ai.copcatan.overlay.panel.PanelState
import ai.copcatan.overlay.panel.RequestSettings
import kotlinx.coroutines.CompletableDeferred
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
      listOf(Tone.FRIENDLY, Tone.FLIRTY, Tone.BOLD).map { Suggestion("s-${it.wire}", it, "metin ${it.wire}") },
      contextToken = "ctx-1",
      detectedMode = null,
    )
    var refineResult: RefineOutcome? = null
    val refines = mutableListOf<Triple<String, String, RefineAction>>()

    /** Doluysa analiz bu kapı açılana kadar sürer (panel kapanınca işin sürdüğünü denemek için). */
    var analyzeGate: CompletableDeferred<Unit>? = null

    override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome {
      imageWasOpenDuringCall = !image.isClosed
      analyzeGate?.await()
      analyzed += request
      return analyzeResult
    }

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
        listOf(Tone.FRIENDLY, Tone.FLIRTY, Tone.BOLD).map { Suggestion("p-${it.wire}", it, "ilk mesaj ${it.wire}") },
        contextToken = "ctx-profile",
        detectedMode = null,
        lowPersonalContent = true,
      )
    }

    var refineGate: CompletableDeferred<Unit>? = null

    override suspend fun refine(contextToken: String, suggestion: Suggestion, currentText: String, action: RefineAction): RefineOutcome {
      refines += Triple(contextToken, currentText, action)
      refineGate?.await()
      return refineResult
        ?: RefineOutcome.Success(suggestion.copy(id = "r-${refines.size}", text = "yeni"), "ctx-${refines.size + 1}", ceilingReached = true)
    }
  }

  private class MemoryModeStore(var mode: AnalysisMode = AnalysisMode.CHAT) : ModeStore {
    var genders: Pair<Gender?, Gender?> = Gender.MALE to Gender.FEMALE

    override fun load() = mode

    override fun save(mode: AnalysisMode) {
      this.mode = mode
    }

    override fun loadGenders() = genders

    override fun saveGenders(user: Gender?, other: Gender?) {
      genders = user to other
    }
  }

  private var screenResult = ScreenCheck.OK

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
    availableModes = AnalysisMode.entries,
    screenCheck = { _, _ -> screenResult },
    cropper = { image, rect ->
      crops += rect
      CapturedImage(image.bytes().copyOf(), image.width, image.height)
    },
  )

  private val crops = mutableListOf<CropRect>()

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
    assertEquals(AnalyzeRequest(AnalysisMode.IMAGE, null, "tr", false, userGender = Gender.MALE, otherGender = Gender.FEMALE), source.analyzed.single())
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
  fun `tahmini yas araligi yalnizca otomatik yasta gosterilir`() {
    source.analyzeResult = AnalyzeOutcome.Success(listOf(Suggestion("a", Tone.FRIENDLY, "x")), "ctx", null, estimatedAgeBand = "25-34")
    controller.open()
    controller.analyze()
    assertEquals("25-34", (controller.state.value as PanelState.Results).estimatedAgeBand)

    controller.backToOptions()
    controller.selectAgeMode(AgeMode.MANUAL)
    controller.setManualAge("30")
    controller.analyze()
    assertNull((controller.state.value as PanelState.Results).estimatedAgeBand)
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
    controller.refine("s-bold", RefineAction.MORE_BOLD)

    assertEquals(Triple("ctx-1", "benim metnim", RefineAction.MORE_BOLD), source.refines.single())
    val state = controller.state.value as PanelState.Results
    assertEquals(listOf("s-friendly", "s-flirty", "r-1"), state.cards.map { it.suggestion.id })
    assertTrue(state.cards[2].ceilingReached)
    assertEquals("ctx-2", state.contextToken)
    assertEquals(1, captures) // ton düzeltme ekranı yeniden yakalamaz (§4.7)
  }

  @Test
  fun `kartta olmayan ton dugmesi istek gondermez`() {
    controller.open()
    controller.analyze()
    // Arkadaşça kartta "Daha cüretkar" yok; flörtöz kartta "Daha arkadaşça" yok (ADR-061).
    controller.refine("s-friendly", RefineAction.MORE_BOLD)
    controller.refine("s-flirty", RefineAction.MORE_FRIENDLY)
    assertTrue(source.refines.isEmpty())

    controller.refine("s-flirty", RefineAction.MORE_DISTANT)
    assertEquals(RefineAction.MORE_DISTANT, source.refines.single().third)
  }

  @Test
  fun `ton duzeltme hatasi yalnizca o karti etkiler`() {
    source.refineResult = RefineOutcome.Failure(FailureReason.UNAVAILABLE)
    controller.open()
    controller.analyze()
    controller.refine("s-friendly", RefineAction.REGENERATE)
    val cards = (controller.state.value as PanelState.Results).cards
    assertEquals(FailureReason.UNAVAILABLE, cards[0].error)
    assertEquals("metin friendly", cards[0].text)
    assertNull(cards[1].error)
  }

  @Test
  fun `kapatmak paneli gizler, acinca son oneriler aynen doner, yeni uretim eskileri siler`() {
    controller.open()
    controller.analyze()
    val first = controller.state.value as PanelState.Results
    controller.close()
    assertTrue(controller.state.value is PanelState.Hidden)

    controller.open()
    assertEquals(first, controller.state.value)
    assertEquals(1, captures)

    controller.backToOptions()
    source.analyzeResult = AnalyzeOutcome.Success(listOf(Suggestion("yeni", Tone.FRIENDLY, "yeni metin")), "ctx-9", null)
    controller.analyze()
    controller.close()
    controller.open()
    assertEquals(listOf("yeni"), (controller.state.value as PanelState.Results).cards.map { it.suggestion.id })
  }

  @Test
  fun `uretim surerken panel kapanirsa is iptal edilmez, sonuc acinca gorunur`() {
    val gate = CompletableDeferred<Unit>()
    source.analyzeGate = gate
    controller.open()
    controller.analyze()
    assertTrue(controller.state.value is PanelState.Working)
    controller.close()
    gate.complete(Unit)
    assertTrue(controller.state.value is PanelState.Hidden)
    assertEquals(1, generated)

    controller.open()
    assertTrue(controller.state.value is PanelState.Results)
  }

  @Test
  fun `cinsiyetler secilmeden uretim yok, secilince istege gider ve hatirlanir`() {
    modeStore.genders = null to null
    controller.open()
    controller.analyze()
    assertTrue((controller.state.value as PanelState.Options).options.genderError)
    assertEquals(0, captures)

    controller.selectUserGender(Gender.FEMALE)
    controller.selectOtherGender(Gender.FEMALE)
    assertEquals(Gender.FEMALE to Gender.FEMALE, modeStore.genders)
    controller.analyze()
    val request = source.analyzed.single()
    assertEquals(Gender.FEMALE, request.userGender)
    assertEquals(Gender.FEMALE, request.otherGender)
  }

  @Test
  fun `ekranda mesaj veya gorsel yoksa istek gitmez ve uyari gosterilir`() {
    screenResult = ScreenCheck.NO_CHAT
    controller.open()
    controller.analyze()
    assertEquals(FailureReason.NO_CHAT, (controller.state.value as PanelState.Failed).reason)
    assertTrue(source.analyzed.isEmpty())
    assertTrue(lastImage!!.isClosed)
    assertEquals(0, generated)

    screenResult = ScreenCheck.NO_IMAGE
    controller.backToOptions()
    controller.selectMode(AnalysisMode.IMAGE)
    controller.analyze()
    assertEquals(FailureReason.NO_IMAGE, (controller.state.value as PanelState.Failed).reason)
    assertTrue(source.analyzed.isEmpty())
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
    controller.analyze()

    val selecting = controller.state.value as PanelState.Selecting
    assertFalse(selecting.image.isClosed)
    assertTrue(source.analyzed.isEmpty())
    assertEquals(0, generated)

    controller.selectPoint(NormalizedPoint(0.3f, 0.6f))
    val request = source.analyzed.single()
    assertEquals(ChatTarget.SELECTED, request.target)
    assertEquals(NormalizedPoint(0.3f, 0.6f), request.selectedPoint)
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
  fun `profil modu varsayilan olarak secilemez, kayitli profil sohbete doner`() {
    val closed = PanelController(CoroutineScope(Dispatchers.Unconfined), source, { captureResult() }, { RequestSettings("tr", false) }, modeStore)
    modeStore.mode = AnalysisMode.PROFILE
    closed.open()
    assertEquals(AnalysisMode.CHAT, (closed.state.value as PanelState.Options).options.mode)
    closed.selectMode(AnalysisMode.PROFILE)
    assertEquals(AnalysisMode.CHAT, (closed.state.value as PanelState.Options).options.mode)
    assertEquals(listOf(AnalysisMode.IMAGE, AnalysisMode.CHAT), AnalysisMode.available)
  }

  @Test
  fun `gorsel modda hedef gonderilmez`() {
    controller.open()
    controller.selectTarget(ChatTarget.SELECTED)
    controller.selectMode(AnalysisMode.IMAGE)
    controller.analyze()
    assertEquals(ChatTarget.GENERAL, source.analyzed.single().target)
  }

  @Test
  fun `onizleme okuma ozeti ve yetersiz hak panelde gosterilir`() {
    source.analyzeResult = AnalyzeOutcome.Success(listOf(Suggestion("a", Tone.FRIENDLY, "x")), "ctx", null, previewReadout = "okunan")
    controller.open()
    controller.analyze()
    assertEquals("okunan", (controller.state.value as PanelState.Results).readout)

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
    assertEquals(true, (controller.state.value as PanelState.Results).cards[2].vote)

    source.feedbackOk = false
    controller.vote("s-flirty", false)
    assertNull((controller.state.value as PanelState.Results).cards[1].vote)
  }

  @Test
  fun `bildir duzenlenmis metni ve nedeni gonderir, ekran yeniden okunmaz`() {
    controller.open()
    controller.analyze()
    controller.startEdit("s-friendly")
    controller.editText("s-friendly", "duzenlenmis")
    controller.finishEdit("s-friendly")
    controller.toggleReport("s-friendly")
    assertTrue((controller.state.value as PanelState.Results).cards[0].reporting)

    controller.report("s-friendly", ReportReason.HARASSMENT)
    controller.report("s-friendly", ReportReason.OTHER)
    assertEquals(listOf(Triple("s-friendly", "duzenlenmis", ReportReason.HARASSMENT)), source.reports)
    val card = (controller.state.value as PanelState.Results).cards[0]
    assertTrue(card.reported)
    assertFalse(card.reporting)
    assertEquals(1, captures)
  }

  @Test
  fun `gorsel secilince kare alinir, Uret yeniden yakalamaz ve kirpilan alan gider`() {
    controller.open()
    assertEquals(0, captures)
    controller.selectMode(AnalysisMode.IMAGE)
    assertEquals(1, captures)
    val held = controller.frame.value as HeldFrame.Ready
    assertFalse(held.image.isClosed)

    val crop = CropRect(0.1f, 0.2f, 0.9f, 0.6f)
    controller.setCrop(crop)
    controller.analyze()

    assertEquals(1, captures)
    assertEquals(listOf(crop), crops)
    assertTrue(controller.state.value is PanelState.Results)
    // Başarılı üretimden sonra kare silinir; seçeneklere dönünce "Ekranı yakala" görünür.
    assertTrue(held.image.isClosed)
    assertEquals(HeldFrame.Empty, controller.frame.value)
    controller.backToOptions()
    controller.recapture()
    assertEquals(2, captures)
    assertTrue(controller.frame.value is HeldFrame.Ready)
  }

  @Test
  fun `gorsel modunda acilinca kare hemen alinir, kapaninca silinir`() {
    modeStore.mode = AnalysisMode.IMAGE
    controller.open()
    assertEquals(1, captures)
    val first = (controller.frame.value as HeldFrame.Ready).image

    controller.close()
    assertTrue(first.isClosed)
    assertNull(controller.frame.value)

    controller.open()
    assertEquals(2, captures)
    assertTrue(controller.frame.value is HeldFrame.Ready)
  }

  @Test
  fun `sohbete gecince kare silinir, sohbet acilisi yakalamaz`() {
    controller.open()
    controller.selectMode(AnalysisMode.IMAGE)
    val image = (controller.frame.value as HeldFrame.Ready).image
    controller.selectMode(AnalysisMode.CHAT)
    assertTrue(image.isClosed)
    assertNull(controller.frame.value)
    assertEquals(1, captures)
  }

  @Test
  fun `hata olursa kare kalir ve ayni kareyle yeniden denenir`() {
    source.analyzeResult = AnalyzeOutcome.Failure(FailureReason.GENERIC)
    controller.open()
    controller.selectMode(AnalysisMode.IMAGE)
    controller.analyze()
    assertEquals(FailureReason.GENERIC, (controller.state.value as PanelState.Failed).reason)
    val held = controller.frame.value as HeldFrame.Ready
    assertFalse(held.image.isClosed)

    source.analyzeResult = AnalyzeOutcome.Success(listOf(Suggestion("a", Tone.FRIENDLY, "x")), null, null)
    controller.analyze()
    assertEquals(1, captures)
    assertTrue(controller.state.value is PanelState.Results)
  }

  @Test
  fun `korumali ekran karesi bildirilir`() {
    captureResult = { CaptureResult.Secure }
    controller.open()
    controller.selectMode(AnalysisMode.IMAGE)
    assertEquals(HeldFrame.Secure, controller.frame.value)
  }

  @Test
  fun `ton duzeltmeleri sirayla gider, ikinci istek ilkinin yeni tokeniyla gider`() {
    controller.open()
    controller.analyze()
    val cards = (controller.state.value as PanelState.Results).cards
    val gate = CompletableDeferred<Unit>()
    source.refineGate = gate
    controller.refine(cards[0].suggestion.id, RefineAction.REGENERATE)
    controller.refine(cards[1].suggestion.id, RefineAction.REGENERATE)
    // İkinci istek ilki bitmeden gitmez.
    assertEquals(1, source.refines.size)
    source.refineGate = null
    gate.complete(Unit)
    assertEquals(2, source.refines.size)
    assertEquals("ctx-2", source.refines[1].first)
    val state = controller.state.value as PanelState.Results
    assertEquals("ctx-3", state.contextToken)
    assertTrue(state.cards.none { it.refining })
  }
}
