package ai.copcatan.overlay

import ai.copcatan.overlay.capture.CaptureResult
import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AgeMode
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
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
  )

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
}
