package ai.copcatan.overlay.panel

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
import ai.copcatan.overlay.model.Gender
import ai.copcatan.overlay.model.ScreenCheck
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.ReportReason
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

/** Profil oturumunun panelde görünen durumu; notlar ve token istemciye açılmaz (§4.10). */
data class ProfileProgress(
  val screens: Int = 0,
  /** Şimdi Üret'e basılırsa düşecek hak (ekran kademesi). */
  val cost: Int? = null,
  val maxScreens: Int? = null,
  val adding: Boolean = false,
  val full: Boolean = false,
  /** Son "Ekran ekle"nin sorunu (sayılmadı, FLAG_SECURE, hata). */
  val notice: FailureReason? = null,
  /** Yalnızca debug önizleme: son eklenen ekrandan cihazda okunanlar. */
  val readout: String? = null,
)

data class PanelOptions(
  val mode: AnalysisMode = AnalysisMode.CHAT,
  val ageMode: AgeMode = AgeMode.AUTO,
  val manualAge: String = "",
  val ageError: Boolean = false,
  /** Yalnızca sohbet modunda (§2.3). */
  val target: ChatTarget = ChatTarget.GENERAL,
  /** Elle seçilir ve hatırlanır (ADR-062); ikisi seçilmeden Üret çalışmaz. */
  val userGender: Gender? = null,
  val otherGender: Gender? = null,
  val genderError: Boolean = false,
  val profile: ProfileProgress = ProfileProgress(),
)

data class CardState(
  val suggestion: Suggestion,
  val text: String = suggestion.text,
  val editing: Boolean = false,
  val refining: Boolean = false,
  val ceilingReached: Boolean = false,
  val error: FailureReason? = null,
  /** Verilen oy (null = yok). */
  val vote: Boolean? = null,
  /** Bildirim nedeni seçiliyor. */
  val reporting: Boolean = false,
  val reported: Boolean = false,
)

sealed interface PanelState {
  data object Hidden : PanelState

  data class Options(val options: PanelOptions) : PanelState

  /**
   * "Belirli mesaj": yakalanan kare yalnızca native panelde donmuş gösterilir, kullanıcı cevaplanacak mesaja dokunur
   * (§2.3). Kare JS'e geçmez; seçim bitince veya iptalde baytlar sıfırlanır.
   */
  class Selecting(val options: PanelOptions, val image: CapturedImage) : PanelState

  /** Yakalama + öneri bekleme; arayüz skeleton gösterir (spinner yok). */
  data class Working(val options: PanelOptions) : PanelState

  data class Results(
    val options: PanelOptions,
    val cards: List<CardState>,
    val contextToken: String?,
    val modeHint: AnalysisMode?,
    /** Rahatsızlık sinyali: uyarı gösterilir, flörtöz/cüretkar düzeltme kapalı (§4.8). */
    val repair: Boolean = false,
    val lowPersonalContent: Boolean = false,
    /** Yalnızca debug önizleme: ekrandan cihazda okunanlar. */
    val readout: String? = null,
    /** Yaş "Otomatik" seçiliyken modelin tahmin ettiği aralık; sonuç panelinde gösterilir (ADR-066). */
    val estimatedAgeBand: String? = null,
  ) : PanelState

  /** Kesin sınır: öneri yok (§4.8). */
  data class Boundary(val options: PanelOptions, val closing: String?) : PanelState

  data class Failed(val options: PanelOptions, val reason: FailureReason) : PanelState
}

/**
 * Görsel modunda panelde tutulan kare (ADR-064). Görsel seçilince veya panel görsel modunda açılınca tek kare alınır;
 * yalnızca bellekte yaşar, panel kapanınca, mod değişince veya başarılı üretimden sonra silinir. Hak ve token yalnızca
 * Üret'te harcanır.
 */
sealed interface HeldFrame {
  data object Capturing : HeldFrame

  /** Kullanıcı kırpma alanını değiştirdikçe aynı görüntüyle yeni örnek oluşur. */
  class Ready(val image: CapturedImage, val crop: CropRect = CropRect.FULL) : HeldFrame

  data object Secure : HeldFrame

  data object Failed : HeldFrame

  /** Kare kullanıldı veya henüz alınmadı: panelde "Ekranı yakala" görünür. */
  data object Empty : HeldFrame
}

/** Oturum ayarları (dil, mesaj dilini algıla) her istekte güncel okunur. */
data class RequestSettings(val language: String, val detectLanguage: Boolean)

/** Son seçilen mod (§2.3: hatırlanır). */
interface ModeStore {
  fun load(): AnalysisMode

  fun save(mode: AnalysisMode)

  /** Son seçilen cinsiyetler (kullanıcı, karşı taraf). */
  fun loadGenders(): Pair<Gender?, Gender?> = null to null

  fun saveGenders(user: Gender?, other: Gender?) {}
}

/**
 * Sonuç panelinin durum makinesi. Yalnızca kullanıcı eylemiyle ilerler: kendiliğinden analiz, yeniden üretim veya
 * gönderim yoktur (§1, §13). Android bağımlılığı yoktur; birim testli.
 */
class PanelController(
  private val scope: CoroutineScope,
  private val source: SuggestionSource,
  private val capture: suspend () -> CaptureResult,
  private val settings: () -> RequestSettings,
  private val modeStore: ModeStore,
  /** Başarılı üretimden sonra (hak düştü): JS bakiyeyi sunucudan yeniden okur. */
  private val onGenerated: () -> Unit = {},
  /** Seçilebilir modlar; profil şimdilik kapalı (ADR-061). Testler tüm modlarla kurar. */
  private val availableModes: List<AnalysisMode> = AnalysisMode.available,
  /** Üretimden önce cihazda ekran kontrolü (ADR-062); boşsa istek gitmez. */
  private val screenCheck: suspend (CapturedImage, AnalysisMode) -> ScreenCheck = { _, _ -> ScreenCheck.OK },
  /** Tutulan karenin kırpılmış kopyası (ADR-064); kaynak kapatılmaz. Varsayılan: kırpmadan kopya (testler). */
  private val cropper: suspend (CapturedImage, CropRect) -> CapturedImage = { image, _ ->
    CapturedImage(image.bytes().copyOf(), image.width, image.height)
  },
) {
  /** Önizleme kaynağı: sonuçlar örnek veridir (debug). */
  val isPreview: Boolean get() = source.isPreview

  private val mutableState = MutableStateFlow<PanelState>(PanelState.Hidden)
  val state: StateFlow<PanelState> = mutableState.asStateFlow()

  private var analyzeJob: Job? = null
  private val refineJobs = mutableMapOf<String, Job>()

  /**
   * Ton düzeltmeleri sırayla gider: her yanıt yeni bir bağlam token'ı ve düzeltilen karta yeni kimlik döner. Paralel
   * istekler eski token'la gidince son yanıtın token'ı diğer kartların yeni kimliklerini tanımaz ve sunucu 400 verir.
   */
  private val refineLock = Mutex()

  /** Profil oturumu panel kapanıp açılınca korunur: kullanıcı profilde kaydırıp yeni ekran ekleyebilir. */
  private var profileToken: String? = null
  private var profileProgress = ProfileProgress()

  /**
   * Panel kapanınca (boşluğa dokunma, baloncuk, Kapat) son sonuç ve süren üretim bellekte korunur; açılınca aynen döner
   * (ADR-062). Hak düşmüş bir üretim kaybolmaz. Diske yazılmaz (öneri geçmişi varsayılan kapalı, CLAUDE.md §3).
   */
  private var retained: PanelState? = null

  private val mutableFrame = MutableStateFlow<HeldFrame?>(null)

  /** Görsel modunun tuttuğu kare; panel önizleme ve kırpma için okur. */
  val frame: StateFlow<HeldFrame?> = mutableFrame.asStateFlow()
  private var frameJob: Job? = null

  fun open() {
    if (mutableState.value !is PanelState.Hidden) return
    retained?.let {
      retained = null
      mutableState.value = it
      return
    }
    val mode = modeStore.load().takeIf { it in availableModes } ?: AnalysisMode.CHAT
    val (user, other) = modeStore.loadGenders()
    mutableState.value = PanelState.Options(PanelOptions(mode = mode, userGender = user, otherGender = other, profile = profileProgress))
    // Görsel zaten seçiliyse kare baloncuğa dokunulduğu anda alınır: hikaye gibi kısa süren içerik kaçmasın (ADR-064).
    if (mode == AnalysisMode.IMAGE) captureFrame()
  }

  /** Görsel modunda "Ekranı yakala" / "Yeniden yakala": paneli gizleyip tek kare alır. */
  fun recapture() {
    val options = (mutableState.value as? PanelState.Options)?.options ?: return
    if (options.mode == AnalysisMode.IMAGE) captureFrame()
  }

  /** Kırpma alanı değişti; yalnızca bu alan gönderilir. */
  fun setCrop(rect: CropRect) {
    val held = mutableFrame.value as? HeldFrame.Ready ?: return
    if (held.image.isClosed) return
    mutableFrame.value = HeldFrame.Ready(held.image, rect)
  }

  private fun captureFrame() {
    frameJob?.cancel()
    releaseFrame()
    mutableFrame.value = HeldFrame.Capturing
    frameJob = scope.launch {
      val next = try {
        when (val captured = capture()) {
          is CaptureResult.Ok -> HeldFrame.Ready(captured.image)
          CaptureResult.Secure -> HeldFrame.Secure
          CaptureResult.Failed -> HeldFrame.Failed
        }
      } catch (e: CancellationException) {
        throw e
      } catch (_: Exception) {
        HeldFrame.Failed
      }
      if (mutableFrame.value == HeldFrame.Capturing) {
        mutableFrame.value = next
      } else {
        (next as? HeldFrame.Ready)?.image?.close()
      }
    }
  }

  /** Tutulan kareyi siler (baytlar sıfırlanır). */
  private fun releaseFrame(next: HeldFrame? = null) {
    (mutableFrame.value as? HeldFrame.Ready)?.image?.close()
    mutableFrame.value = next
  }

  /** Arka planda biten iş: panel açıksa ekrana, kapalıysa saklanan duruma yazılır. */
  private fun deliver(next: PanelState) {
    when {
      mutableState.value is PanelState.Working -> mutableState.value = next
      mutableState.value is PanelState.Hidden && retained is PanelState.Working -> retained = next
      next is PanelState.Selecting -> next.image.close()
    }
  }

  /**
   * Profil "Ekran ekle": tek yakalama, kare native bellekten doğrudan şifreli gönderilir ve silinir (§3). Hak düşmez;
   * hak yalnızca Üret'te düşer.
   */
  fun addProfileScreen() {
    val current = mutableState.value as? PanelState.Options ?: return
    if (current.options.mode != AnalysisMode.PROFILE || profileProgress.adding || profileProgress.full) return
    setProfile(profileProgress.copy(adding = true, notice = null))
    val prefs = settings()
    analyzeJob = scope.launch {
      val outcome = try {
        when (val captured = capture()) {
          is CaptureResult.Ok -> captured.image.use { source.addProfileScreen(it, profileToken, prefs.language) }
          CaptureResult.Secure -> ProfileScreenOutcome.Failure(FailureReason.SECURE_CONTENT)
          CaptureResult.Failed -> ProfileScreenOutcome.Failure(FailureReason.CAPTURE)
        }
      } catch (e: CancellationException) {
        throw e
      } catch (_: Exception) {
        ProfileScreenOutcome.Failure(FailureReason.GENERIC)
      }
      when (outcome) {
        is ProfileScreenOutcome.Progress -> {
          if (outcome.profileToken != null) profileToken = outcome.profileToken
          setProfile(
            ProfileProgress(
              screens = outcome.screens,
              cost = outcome.cost,
              maxScreens = outcome.maxScreens,
              full = outcome.full || outcome.screens >= outcome.maxScreens,
              notice = if (outcome.counted) null else FailureReason.UNSUPPORTED,
              readout = outcome.readout,
            ),
          )
        }
        ProfileScreenOutcome.Locked -> {
          resetProfile()
          val options = currentOptions() ?: return@launch
          mutableState.value = PanelState.Failed(options, FailureReason.RESTRICTED)
        }
        is ProfileScreenOutcome.Failure -> setProfile(profileProgress.copy(adding = false, notice = outcome.reason))
      }
    }
  }

  /** "Yeni profil": toplanan notlar bellekten atılır. */
  fun resetProfile() {
    profileToken = null
    setProfile(ProfileProgress())
  }

  private fun setProfile(progress: ProfileProgress) {
    profileProgress = progress
    mutableState.update { if (it is PanelState.Options) it.copy(options = it.options.copy(profile = progress)) else it }
  }

  fun close() {
    val current = mutableState.value
    releaseSelection()
    frameJob?.cancel()
    releaseFrame()
    // Süren üretim iptal edilmez: sunucu hakkı düşürebilir; sonuç saklanır ve panel açılınca gösterilir.
    retained = when (current) {
      is PanelState.Working, is PanelState.Results, is PanelState.Boundary -> current
      else -> null
    }
    mutableState.value = PanelState.Hidden
  }

  /** Sonuç/hata ekranından seçeneklere dön. */
  fun backToOptions() {
    val options = currentOptions() ?: return
    if (mutableState.value is PanelState.Working) return
    releaseSelection()
    if (options.mode == AnalysisMode.IMAGE && mutableFrame.value == null) mutableFrame.value = HeldFrame.Empty
    mutableState.value = PanelState.Options(options.copy(ageError = false, profile = profileProgress))
  }

  fun selectMode(mode: AnalysisMode) {
    val options = (mutableState.value as? PanelState.Options)?.options ?: return
    if (mode !in availableModes || mode == options.mode) return
    updateOptions { it.copy(mode = mode) }
    if (mode == AnalysisMode.IMAGE) {
      captureFrame()
    } else {
      frameJob?.cancel()
      releaseFrame()
    }
  }

  fun selectTarget(target: ChatTarget) = updateOptions { it.copy(target = target) }

  fun selectUserGender(gender: Gender) = updateGenders { it.copy(userGender = gender, genderError = false) }

  fun selectOtherGender(gender: Gender) = updateGenders { it.copy(otherGender = gender, genderError = false) }

  private fun updateGenders(transform: (PanelOptions) -> PanelOptions) {
    updateOptions(transform)
    (mutableState.value as? PanelState.Options)?.options?.let { modeStore.saveGenders(it.userGender, it.otherGender) }
  }

  fun selectAgeMode(ageMode: AgeMode) = updateOptions { it.copy(ageMode = ageMode, ageError = false) }

  fun setManualAge(value: String) =
    updateOptions { it.copy(manualAge = value.filter(Char::isDigit).take(2), ageError = false) }

  /**
   * Kullanıcı "Üret"e bastığında tek bir yakalama + istek. "Belirli mesaj"da yakalanan kare önce seçim için
   * gösterilir; istek dokunma konumu seçilince gider (hak da o zaman düşer).
   */
  fun analyze() {
    val current = mutableState.value
    val options = when (current) {
      is PanelState.Options -> current.options
      is PanelState.Failed -> current.options
      is PanelState.Results -> current.options
      is PanelState.Boundary -> current.options
      else -> return
    }
    val age = when (options.ageMode) {
      AgeMode.AUTO -> null
      AgeMode.MANUAL -> parseAdultAge(options.manualAge)
        ?: run {
          mutableState.value = PanelState.Options(options.copy(ageError = true))
          return
        }
    }
    if (options.mode != AnalysisMode.PROFILE && (options.userGender == null || options.otherGender == null)) {
      mutableState.value = PanelState.Options(options.copy(genderError = true))
      return
    }
    val held = mutableFrame.value
    // Kare alınırken Üret beklemez; kullanıcı önizlemeyi görüp kırptıktan sonra basar.
    if (options.mode == AnalysisMode.IMAGE && held == HeldFrame.Capturing) return
    modeStore.save(options.mode)
    retained = null
    refineJobs.values.forEach { it.cancel() }
    refineJobs.clear()
    val prefs = settings()
    if (options.mode == AnalysisMode.PROFILE) {
      // Profilde Üret ekranı yeniden okumaz: yalnızca toplanan notlardan üretir (ADR-039).
      val token = profileToken
      if (token == null || profileProgress.screens == 0 || profileProgress.adding) return
      mutableState.value = PanelState.Working(options)
      analyzeJob = scope.launch {
        val next = try {
          source.generateProfile(token, age, prefs.language).toState(options)
        } catch (e: CancellationException) {
          throw e
        } catch (_: Exception) {
          PanelState.Failed(options, FailureReason.GENERIC)
        }
        deliver(next)
      }
      return
    }
    mutableState.value = PanelState.Working(options)
    val chat = options.mode == AnalysisMode.CHAT
    val request = AnalyzeRequest(
      options.mode,
      age,
      prefs.language,
      prefs.detectLanguage,
      target = if (chat) options.target else ChatTarget.GENERAL,
      userGender = options.userGender,
      otherGender = options.otherGender,
    )
    analyzeJob = scope.launch {
      val next = try {
        val captured = if (options.mode == AnalysisMode.IMAGE && held is HeldFrame.Ready && !held.image.isClosed) {
          // Tutulan kare: yalnızca kırpılan alan gönderilir; kaynak, başarılı üretime kadar panelde kalır.
          CaptureResult.Ok(cropper(held.image, held.crop))
        } else {
          capture()
        }
        when (captured) {
          is CaptureResult.Ok -> when (screenCheck(captured.image, options.mode)) {
            // Boş ekran: istek gitmez, hak ve token harcanmaz (ADR-062).
            ScreenCheck.NO_CHAT -> PanelState.Failed(options, FailureReason.NO_CHAT).also { captured.image.close() }
            ScreenCheck.NO_IMAGE -> PanelState.Failed(options, FailureReason.NO_IMAGE).also { captured.image.close() }
            ScreenCheck.OK ->
              if (request.target == ChatTarget.SELECTED) {
                PanelState.Selecting(options, captured.image).also { pendingRequest = request }
              } else {
                captured.image.use { source.analyze(it, request) }.toState(options)
              }
          }
          CaptureResult.Secure -> PanelState.Failed(options, FailureReason.SECURE_CONTENT)
          CaptureResult.Failed -> PanelState.Failed(options, FailureReason.CAPTURE)
        }
      } catch (e: CancellationException) {
        throw e
      } catch (_: Exception) {
        PanelState.Failed(options, FailureReason.GENERIC)
      }
      // Başarılı üretimden sonra kare silinir; hatada kalır, kullanıcı aynı kareyle yeniden deneyebilir.
      if (options.mode == AnalysisMode.IMAGE && (next is PanelState.Results || next is PanelState.Boundary)) {
        releaseFrame(HeldFrame.Empty)
      }
      deliver(next)
    }
  }

  private var pendingRequest: AnalyzeRequest? = null

  /** Donmuş karede dokunulan mesaj seçildi: aynı kare bu konumla analiz edilir, sonra silinir. */
  fun selectPoint(point: NormalizedPoint) {
    val current = mutableState.value as? PanelState.Selecting ?: return
    val request = pendingRequest?.copy(selectedPoint = point) ?: return
    pendingRequest = null
    val options = current.options
    mutableState.value = PanelState.Working(options)
    analyzeJob = scope.launch {
      val next = try {
        current.image.use { source.analyze(it, request) }.toState(options)
      } catch (e: CancellationException) {
        throw e
      } catch (_: Exception) {
        PanelState.Failed(options, FailureReason.GENERIC)
      }
      deliver(next)
    }
  }

  private fun releaseSelection() {
    (mutableState.value as? PanelState.Selecting)?.image?.close()
    pendingRequest = null
  }

  /** Model başka mod algıladıysa kullanıcı onayıyla o modda yeniden analiz. */
  fun switchMode(mode: AnalysisMode) {
    val current = mutableState.value as? PanelState.Results ?: return
    mutableState.value = PanelState.Options(current.options.copy(mode = mode))
    analyze()
  }

  /** 👍/👎: kullanıcı eylemiyle, kart başına bir oy (§2.4). */
  fun vote(id: String, helpful: Boolean) {
    val card = (mutableState.value as? PanelState.Results)?.cards?.firstOrNull { it.suggestion.id == id } ?: return
    if (card.vote != null) return
    updateCard(id) { it.copy(vote = helpful) }
    scope.launch {
      val ok = try {
        source.feedback(card.suggestion, helpful)
      } catch (e: CancellationException) {
        throw e
      } catch (_: Exception) {
        false
      }
      if (!ok) updateCard(id) { it.copy(vote = null) }
    }
  }

  fun toggleReport(id: String) = updateCard(id) { if (it.reported) it else it.copy(reporting = !it.reporting) }

  /** "Bildir": kartın o anki metni (kullanıcı düzenlediyse düzenlenmiş hâli) ve neden gönderilir. */
  fun report(id: String, reason: ReportReason) {
    val card = (mutableState.value as? PanelState.Results)?.cards?.firstOrNull { it.suggestion.id == id } ?: return
    if (card.reported) return
    updateCard(id) { it.copy(reporting = false, reported = true) }
    scope.launch {
      val ok = try {
        source.report(card.suggestion, card.text, reason)
      } catch (e: CancellationException) {
        throw e
      } catch (_: Exception) {
        false
      }
      if (!ok) updateCard(id) { it.copy(reported = false, error = FailureReason.GENERIC) }
    }
  }

  fun startEdit(id: String) = updateCard(id) { if (it.refining) it else it.copy(editing = true) }

  fun editText(id: String, text: String) = updateCard(id) { if (it.editing) it.copy(text = text) else it }

  fun finishEdit(id: String) = updateCard(id) { it.copy(editing = false) }

  fun refine(id: String, action: RefineAction) {
    val current = mutableState.value as? PanelState.Results ?: return
    if (current.contextToken == null) return
    if (current.repair && action in LOCKED_IN_REPAIR) return
    val card = current.cards.firstOrNull { it.suggestion.id == id } ?: return
    // Kartın tonu sabit: yalnızca o kartın düğmeleri geçerlidir (ADR-061).
    if (card.refining || (action != RefineAction.REGENERATE && action !in card.suggestion.tone.actions)) return
    updateCard(id) { it.copy(editing = false, refining = true, error = null) }
    refineJobs[id] = scope.launch {
      refineLock.withLock {
        // Sıra gelince en güncel token okunur (önceki düzeltmenin yanıtı onu yenilemiş olabilir).
        val token = latestContextToken()
        val outcome = if (token == null) {
          RefineOutcome.Failure(FailureReason.GENERIC)
        } else {
          try {
            source.refine(token, card.suggestion, card.text, action)
          } catch (e: CancellationException) {
            throw e
          } catch (_: Exception) {
            RefineOutcome.Failure(FailureReason.GENERIC)
          }
        }
        refineJobs.remove(id)
        applyRefine(id, outcome)
      }
    }
  }

  private fun latestContextToken(): String? =
    (mutableState.value as? PanelState.Results)?.contextToken ?: (retained as? PanelState.Results)?.contextToken

  private fun applyRefine(id: String, outcome: RefineOutcome) {
    if (outcome is RefineOutcome.Success) onGenerated()
    // Panel kapalıyken biten ton düzeltmesi saklanan sonuca yazılır.
    (retained as? PanelState.Results)?.let { retained = refined(it, id, outcome) }
    mutableState.update { state -> if (state is PanelState.Results) refined(state, id, outcome) else state }
  }

  private fun refined(state: PanelState.Results, id: String, outcome: RefineOutcome): PanelState.Results = when (outcome) {
    is RefineOutcome.Success -> state.copy(
      contextToken = outcome.contextToken,
      cards = state.cards.map { if (it.suggestion.id == id) CardState(outcome.suggestion, ceilingReached = outcome.ceilingReached) else it },
    )
    is RefineOutcome.Failure -> state.copy(
      cards = state.cards.map { if (it.suggestion.id == id) it.copy(refining = false, error = outcome.reason) else it },
    )
  }

  private fun AnalyzeOutcome.toState(options: PanelOptions): PanelState = when (this) {
    is AnalyzeOutcome.Success ->
      if (suggestions.isEmpty()) {
        PanelState.Failed(options, FailureReason.UNSUPPORTED)
      } else {
        PanelState.Results(
          options = options,
          cards = suggestions.map { CardState(it) },
          contextToken = contextToken,
          modeHint = detectedMode?.takeIf { it != options.mode },
          repair = repair,
          lowPersonalContent = lowPersonalContent,
          readout = previewReadout,
          estimatedAgeBand = estimatedAgeBand.takeIf { options.ageMode == AgeMode.AUTO },
        ).also { onGenerated() }
      }
    is AnalyzeOutcome.Boundary -> PanelState.Boundary(options, closing)
    is AnalyzeOutcome.Failure -> PanelState.Failed(options, reason)
  }

  private fun currentOptions(): PanelOptions? = when (val s = mutableState.value) {
    is PanelState.Options -> s.options
    is PanelState.Selecting -> s.options
    is PanelState.Working -> s.options
    is PanelState.Results -> s.options
    is PanelState.Failed -> s.options
    is PanelState.Boundary -> s.options
    PanelState.Hidden -> null
  }

  private fun updateOptions(transform: (PanelOptions) -> PanelOptions) {
    mutableState.update { if (it is PanelState.Options) it.copy(options = transform(it.options)) else it }
  }

  private fun updateCard(id: String, transform: (CardState) -> CardState) {
    mutableState.update { state ->
      if (state is PanelState.Results) {
        state.copy(cards = state.cards.map { if (it.suggestion.id == id) transform(it) else it })
      } else {
        state
      }
    }
  }

  companion object {
    /** Rahatsız karşı tarafa kapalı ton düzeltmeleri (§4.8); sunucu da `tone_locked` ile reddeder. */
    val LOCKED_IN_REPAIR = setOf(RefineAction.MORE_FLIRTY, RefineAction.MORE_BOLD)

    const val MIN_AGE = 18
    const val MAX_AGE = 99

    /** 18 altı veya geçersiz yaş null döner; bu durumda istek oluşturulmaz (§4.6). */
    fun parseAdultAge(value: String): Int? = value.toIntOrNull()?.takeIf { it in MIN_AGE..MAX_AGE }
  }
}
