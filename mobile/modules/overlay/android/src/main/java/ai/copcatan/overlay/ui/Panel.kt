package ai.copcatan.overlay.ui

import ai.copcatan.overlay.R
import ai.copcatan.overlay.generated.OverlayRadius
import ai.copcatan.overlay.generated.OverlaySpacing
import ai.copcatan.overlay.model.AgeMode
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.ChatTarget
import ai.copcatan.overlay.model.NormalizedPoint
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.Gender
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.ReportReason
import ai.copcatan.overlay.model.Tone
import ai.copcatan.overlay.panel.CardState
import ai.copcatan.overlay.panel.PanelController
import ai.copcatan.overlay.panel.PanelOptions
import ai.copcatan.overlay.panel.PanelState
import ai.copcatan.overlay.session.OverlaySettings
import android.graphics.BitmapFactory
import androidx.compose.foundation.Image
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

/** Panelin dışarıya bağımlı eylemleri (pano, odak). Gönderme eylemi yoktur (§1). */
interface PanelEffects {
  fun copy(text: String)

  /** Düzenleme sırasında klavye için pencere odaklanabilir olur. */
  fun setFocusable(focusable: Boolean)

  /** Hak bitince (402) uygulamanın mağaza ekranını açar (§7). */
  fun openStore()
}

@Composable
fun ResultPanel(state: PanelState, controller: PanelController, effects: PanelEffects, maxHeight: Dp) {
  val colors = LocalOverlayColors.current
  // Klavye gereken anlar: kart düzenleme veya elle yaş girişi. Overlay penceresi ancak o zaman odak alır.
  val needsKeyboard = when (state) {
    is PanelState.Results -> state.cards.any { it.editing }
    is PanelState.Options -> state.options.ageMode == AgeMode.MANUAL
    else -> false
  }
  LaunchedEffect(needsKeyboard) { effects.setFocusable(needsKeyboard) }
  Column(
    Modifier
      .fillMaxWidth()
      .background(colors.surface, RoundedCornerShape(topStart = OverlayRadius.lg, topEnd = OverlayRadius.lg))
      .border(1.dp, colors.border, RoundedCornerShape(topStart = OverlayRadius.lg, topEnd = OverlayRadius.lg))
      .navigationBarsPadding()
      .imePadding()
      .padding(OverlaySpacing.md),
  ) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
      BasicText(
        "çöpçatan.ai",
        modifier = Modifier.weight(1f).semantics { heading() },
        style = OverlayText.heading.copy(color = colors.text),
      )
      OverlayButton(text(R.string.overlay_close), onClick = controller::close, kind = ButtonKind.GHOST)
    }
    Column(
      Modifier
        .heightIn(max = maxHeight)
        .verticalScroll(rememberScrollState()),
      verticalArrangement = Arrangement.spacedBy(OverlaySpacing.md),
    ) {
      when (state) {
        PanelState.Hidden -> Unit
        is PanelState.Options -> OptionsContent(state.options, controller, maxHeight)
        is PanelState.Selecting -> SelectingContent(state, controller, maxHeight)
        is PanelState.Working -> WorkingContent()
        is PanelState.Results -> ResultsContent(state, controller, effects)
        is PanelState.Failed -> FailedContent(state.reason, controller, effects)
        is PanelState.Boundary -> BoundaryContent(state.closing, controller, effects)
      }
    }
  }
}

@Composable
private fun OptionsContent(options: PanelOptions, controller: PanelController, maxHeight: Dp) {
  val colors = LocalOverlayColors.current
  val frame by controller.frame.collectAsState()
  BasicText(text(R.string.overlay_mode_title), style = OverlayText.label.copy(color = colors.text))
  Segmented(
    options = listOf(
      AnalysisMode.CHAT to text(R.string.overlay_mode_chat),
      AnalysisMode.IMAGE to text(R.string.overlay_mode_image),
      // Profil analizi bu aşamada kapalı (ADR-061); açmak için satırı geri al ve AnalysisMode.available'a ekle.
      // AnalysisMode.PROFILE to text(R.string.overlay_mode_profile),
    ).filter { it.first in AnalysisMode.available },
    selected = options.mode,
    onSelect = controller::selectMode,
  )
  if (options.mode == AnalysisMode.CHAT) ChatOptions(options, controller)
  if (options.mode == AnalysisMode.IMAGE) FramePicker(controller, maxHeight)
  if (options.mode != AnalysisMode.PROFILE) GenderOptions(options, controller)
  if (options.mode == AnalysisMode.PROFILE) ProfileOptions(options.profile, controller)
  var showAgeInfo by remember { mutableStateOf(false) }
  Row(verticalAlignment = Alignment.CenterVertically) {
    BasicText(text(R.string.overlay_age_title), style = OverlayText.label.copy(color = colors.text))
    InfoButton(text(R.string.overlay_age_info_label)) { showAgeInfo = !showAgeInfo }
  }
  if (showAgeInfo) {
    Column(
      Modifier
        .fillMaxWidth()
        .background(colors.surface2, RoundedCornerShape(OverlayRadius.sm))
        .padding(OverlaySpacing.sm)
        .semantics { liveRegion = LiveRegionMode.Polite },
      verticalArrangement = Arrangement.spacedBy(OverlaySpacing.xs),
    ) {
      BasicText(text(R.string.overlay_age_info_title), style = OverlayText.label.copy(color = colors.text))
      BasicText(text(R.string.overlay_age_info_body), style = OverlayText.caption.copy(color = colors.textMuted))
    }
  }
  Segmented(
    options = listOf(
      AgeMode.AUTO to text(R.string.overlay_age_auto),
      AgeMode.MANUAL to text(R.string.overlay_age_manual),
    ),
    selected = options.ageMode,
    onSelect = controller::selectAgeMode,
  )
  if (options.ageMode == AgeMode.MANUAL) {
    val hint = text(R.string.overlay_age_hint)
    BasicTextField(
      value = options.manualAge,
      onValueChange = controller::setManualAge,
      singleLine = true,
      keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
      textStyle = OverlayText.body.copy(color = colors.text),
      cursorBrush = SolidColor(colors.primary),
      modifier = Modifier
        .fillMaxWidth()
        .border(1.dp, if (options.ageError) colors.danger else colors.border, RoundedCornerShape(OverlayRadius.sm))
        .padding(OverlaySpacing.md)
        .semantics { contentDescription = hint },
      decorationBox = { inner ->
        if (options.manualAge.isEmpty()) BasicText(hint, style = OverlayText.body.copy(color = colors.textMuted))
        inner()
      },
    )
    if (options.ageError) {
      BasicText(
        text(R.string.overlay_age_invalid),
        style = OverlayText.caption.copy(color = colors.danger),
        modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
      )
    }
  }
  val credits by OverlaySettings.credits.collectAsState()
  credits?.let {
    BasicText(
      text(R.string.overlay_credits_left, it),
      style = OverlayText.caption.copy(color = if (it > 0) colors.textMuted else colors.danger),
    )
  }
  // Belirgin Üret düğmesi: sohbet ekranı yalnızca buna basınca okunur (görselde kare önceden alınıp panelde
  // gösterilir, ADR-064); hak ve token ancak Üret ile, başarılı üretimde düşer (§1, §7).
  OverlayButton(
    text(R.string.overlay_analyze),
    onClick = controller::analyze,
    kind = ButtonKind.PRIMARY,
    modifier = Modifier.fillMaxWidth().heightIn(min = 56.dp),
    enabled = when (options.mode) {
      AnalysisMode.PROFILE -> options.profile.screens > 0 && !options.profile.adding
      // Kare alınırken veya alınamadıysa Üret beklemez (ADR-064).
      AnalysisMode.IMAGE -> frame is ai.copcatan.overlay.panel.HeldFrame.Ready
      AnalysisMode.CHAT -> true
    },
  )
}

/**
 * Profil modu (§4.10): kullanıcı profilde gezip "Ekran ekle" ile ekran toplar; uygulama kendisi kaydırmaz. Her ekran
 * hemen gönderilip silinir; sayaç ve Üret'in hak maliyeti sunucudan gelir.
 */
@Composable
private fun ProfileOptions(progress: ai.copcatan.overlay.panel.ProfileProgress, controller: PanelController) {
  val colors = LocalOverlayColors.current
  BasicText(text(R.string.overlay_profile_hint), style = OverlayText.caption.copy(color = colors.textMuted))
  Row(horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.sm), verticalAlignment = Alignment.CenterVertically) {
    OverlayButton(
      text(if (progress.adding) R.string.overlay_profile_adding else R.string.overlay_profile_add),
      onClick = controller::addProfileScreen,
      enabled = !progress.adding && !progress.full,
    )
    if (progress.screens > 0 && !progress.adding) {
      OverlayButton(text(R.string.overlay_profile_reset), onClick = controller::resetProfile, kind = ButtonKind.GHOST)
    }
  }
  BasicText(
    if (progress.screens > 0) {
      text(R.string.overlay_profile_count, progress.screens, progress.cost ?: 0)
    } else {
      text(R.string.overlay_profile_empty)
    },
    style = OverlayText.label.copy(color = colors.text),
    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
  )
  if (progress.full) {
    BasicText(text(R.string.overlay_profile_full), style = OverlayText.caption.copy(color = colors.textMuted))
  }
  progress.notice?.let {
    val message = if (it == FailureReason.UNSUPPORTED) R.string.overlay_profile_unsupported else failureText(it)
    BasicText(text(message), style = OverlayText.caption.copy(color = colors.danger))
  }
  progress.readout?.let { PreviewReadout(it) }
}

/**
 * Cinsiyetler (ADR-062): elle seçilir ve hatırlanır. Uygulamayı kadın da erkek de kullanır; aynı cinsiyet arkadaşlık
 * sayılmaz. İkisi seçilmeden Üret çalışmaz.
 */
@Composable
private fun GenderOptions(options: PanelOptions, controller: PanelController) {
  val colors = LocalOverlayColors.current
  val genders = listOf(Gender.FEMALE to text(R.string.overlay_gender_female), Gender.MALE to text(R.string.overlay_gender_male))
  BasicText(text(R.string.overlay_gender_user_title), style = OverlayText.label.copy(color = colors.text))
  Segmented<Gender?>(options = genders, selected = options.userGender, onSelect = { g -> g?.let(controller::selectUserGender) })
  BasicText(text(R.string.overlay_gender_other_title), style = OverlayText.label.copy(color = colors.text))
  Segmented<Gender?>(options = genders, selected = options.otherGender, onSelect = { g -> g?.let(controller::selectOtherGender) })
  if (options.genderError) {
    BasicText(
      text(R.string.overlay_gender_required),
      style = OverlayText.caption.copy(color = colors.danger),
      modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
    )
  }
}

/** Sohbet hedefi (§4.3). Amaç seçimi kalktı: sohbeti canlandırmaya model kendisi karar verir (ADR-061). */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun ChatOptions(options: PanelOptions, controller: PanelController) {
  val colors = LocalOverlayColors.current
  BasicText(text(R.string.overlay_target_title), style = OverlayText.label.copy(color = colors.text))
  Segmented(
    options = listOf(
      ChatTarget.GENERAL to text(R.string.overlay_target_general),
      ChatTarget.SELECTED to text(R.string.overlay_target_selected),
    ),
    selected = options.target,
    onSelect = controller::selectTarget,
  )
}

/**
 * "Belirli mesaj": donmuş kare yalnızca bu native panelde çizilir (JS'e geçmez). Dokunulan konum görüntü
 * boyutuna oranlanıp gönderilir; bitmap panelden çıkınca geri dönüştürülür.
 */
@Composable
private fun SelectingContent(state: PanelState.Selecting, controller: PanelController, maxHeight: Dp) {
  val colors = LocalOverlayColors.current
  val bitmap = remember(state.image) {
    if (state.image.isClosed) null else state.image.bytes().let { BitmapFactory.decodeByteArray(it, 0, it.size) }
  }
  DisposableEffect(bitmap) { onDispose { bitmap?.recycle() } }
  BasicText(text(R.string.overlay_select_title), style = OverlayText.label.copy(color = colors.text), modifier = Modifier.semantics { heading() })
  BasicText(text(R.string.overlay_select_body), style = OverlayText.caption.copy(color = colors.textMuted))
  if (bitmap != null) {
    val label = text(R.string.overlay_select_image_label)
    Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
      Image(
        bitmap = bitmap.asImageBitmap(),
        contentDescription = label,
        contentScale = ContentScale.FillBounds,
        modifier = Modifier
          .heightIn(max = maxHeight * 0.75f)
          .aspectRatio(state.image.width.toFloat() / state.image.height, matchHeightConstraintsFirst = true)
          .border(1.dp, colors.border, RoundedCornerShape(OverlayRadius.sm))
          .pointerInput(state.image) {
            detectTapGestures { offset ->
              controller.selectPoint(
                NormalizedPoint(
                  (offset.x / size.width).coerceIn(0f, 1f),
                  (offset.y / size.height).coerceIn(0f, 1f),
                ),
              )
            }
          },
      )
    }
  }
  OverlayButton(text(R.string.overlay_cancel), onClick = controller::backToOptions, modifier = Modifier.fillMaxWidth())
}

@Composable
private fun WorkingContent() {
  val description = text(R.string.overlay_loading)
  repeat(3) { SuggestionCardSkeleton(description) }
}

@Composable
private fun ResultsContent(state: PanelState.Results, controller: PanelController, effects: PanelEffects) {
  val colors = LocalOverlayColors.current
  if (controller.isPreview) {
    BasicText(
      text(R.string.overlay_preview_notice),
      modifier = Modifier
        .fillMaxWidth()
        .border(1.dp, colors.accent, RoundedCornerShape(OverlayRadius.sm))
        .padding(OverlaySpacing.sm),
      style = OverlayText.caption.copy(color = colors.text),
    )
  }
  if (state.repair) {
    Notice(text(R.string.overlay_uncomfortable_warning), colors.toneBold)
  }
  if (state.lowPersonalContent) {
    Notice(text(R.string.overlay_low_personal_content), colors.border)
  }
  state.estimatedAgeBand?.let { band ->
    BasicText(
      text(R.string.overlay_estimated_age, band),
      modifier = Modifier.fillMaxWidth(),
      style = OverlayText.caption.copy(color = colors.textMuted),
    )
  }
  state.readout?.let { PreviewReadout(it) }
  state.modeHint?.let { hint ->
    Row(
      Modifier
        .fillMaxWidth()
        .background(colors.surface2, RoundedCornerShape(OverlayRadius.sm))
        .padding(OverlaySpacing.sm),
      verticalAlignment = Alignment.CenterVertically,
    ) {
      BasicText(
        text(if (hint == AnalysisMode.CHAT) R.string.overlay_detected_chat else R.string.overlay_detected_image),
        modifier = Modifier.weight(1f),
        style = OverlayText.caption.copy(color = colors.text),
      )
      OverlayButton(text(R.string.overlay_switch_mode), onClick = { controller.switchMode(hint) }, kind = ButtonKind.GHOST)
    }
  }
  state.cards.forEach { card -> SuggestionCard(card, state.contextToken != null, state.repair, controller, effects) }
  BasicText(text(R.string.overlay_send_hint), style = OverlayText.caption.copy(color = colors.textMuted))
  // Sonuçlar panel kapanınca korunur (ADR-062); yeni üretim için seçeneklere dönülür, eski öneriler yeni üretimde silinir.
  OverlayButton(text(R.string.overlay_new_generation), onClick = controller::backToOptions, modifier = Modifier.fillMaxWidth())
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SuggestionCard(card: CardState, canRefine: Boolean, repair: Boolean, controller: PanelController, effects: PanelEffects) {
  val colors = LocalOverlayColors.current
  val toneColor = colors.toneColors.getValue(card.suggestion.tone)
  val id = card.suggestion.id
  Column(
    Modifier
      .fillMaxWidth()
      .background(colors.background, RoundedCornerShape(OverlayRadius.md))
      .border(1.dp, colors.border, RoundedCornerShape(OverlayRadius.md))
      .padding(OverlaySpacing.md),
    verticalArrangement = Arrangement.spacedBy(OverlaySpacing.sm),
  ) {
    BasicText(text(toneLabel(card.suggestion.tone)), style = OverlayText.label.copy(color = toneColor), modifier = Modifier.semantics { heading() })
    when {
      card.refining -> SuggestionCardSkeleton(text(R.string.overlay_loading))
      card.editing -> BasicTextField(
        value = card.text,
        onValueChange = { controller.editText(id, it) },
        textStyle = OverlayText.body.copy(color = colors.text),
        cursorBrush = SolidColor(colors.primary),
        modifier = Modifier
          .fillMaxWidth()
          .border(1.dp, colors.primary, RoundedCornerShape(OverlayRadius.sm))
          .padding(OverlaySpacing.sm),
      )
      // LLM çıktısı yalnızca düz metin (CLAUDE.md §3): BasicText biçim yorumlamaz.
      else -> BasicText(card.text, style = OverlayText.body.copy(color = colors.text))
    }
    if (card.ceilingReached) {
      BasicText(text(R.string.overlay_ceiling_reached), style = OverlayText.caption.copy(color = colors.textMuted))
    }
    card.error?.let { BasicText(text(failureText(it)), style = OverlayText.caption.copy(color = colors.danger)) }
    if (!card.refining) {
      var copied by remember(card.text) { mutableStateOf(false) }
      LaunchedEffect(copied) {
        if (copied) {
          delay(COPIED_FEEDBACK_MS)
          copied = false
        }
      }
      Row(horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.sm)) {
        OverlayButton(
          text(if (copied) R.string.overlay_copied else R.string.overlay_copy),
          onClick = {
            effects.copy(card.text)
            copied = true
          },
          kind = ButtonKind.PRIMARY,
        )
        if (card.editing) {
          OverlayButton(text(R.string.overlay_edit_done), onClick = { controller.finishEdit(id) })
        } else {
          OverlayButton(text(R.string.overlay_edit), onClick = { controller.startEdit(id) })
          if (canRefine) {
            OverlayIconButton(text(R.string.overlay_regenerate), onClick = { controller.refine(id, RefineAction.REGENERATE) }) { RepeatIcon(it) }
          }
        }
      }
      if (canRefine && !card.editing) {
        // Kartın tonu sabit (ADR-061): yalnızca o tonu güçlendiren düğme ve "Daha mesafeli" (tonu korur, yumuşatır).
        FlowRow(
          horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.sm),
          verticalArrangement = Arrangement.spacedBy(OverlaySpacing.sm),
        ) {
          card.suggestion.tone.actions.filterNot { repair && it in PanelController.LOCKED_IN_REPAIR }.forEach { action ->
            Chip(text(refineLabel(action)), onClick = { controller.refine(id, action) })
          }
        }
      }
      if (!card.editing) FeedbackRow(card, controller)
    }
  }
}

/** 👍/👎 ve "Bildir" (§2.4, ADR-049): hiçbiri mesaj göndermez; bildirimde yalnızca bu kartın metni gider. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun FeedbackRow(card: CardState, controller: PanelController) {
  val colors = LocalOverlayColors.current
  val id = card.suggestion.id
  Row(horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.sm), verticalAlignment = Alignment.CenterVertically) {
    if (card.vote == null) {
      val up = text(R.string.overlay_vote_up_label)
      val down = text(R.string.overlay_vote_down_label)
      Box(Modifier.semantics { contentDescription = up }) { Chip(text(R.string.overlay_vote_up), onClick = { controller.vote(id, true) }) }
      Box(Modifier.semantics { contentDescription = down }) { Chip(text(R.string.overlay_vote_down), onClick = { controller.vote(id, false) }) }
    } else {
      BasicText(text(R.string.overlay_voted), style = OverlayText.caption.copy(color = colors.textMuted))
    }
    if (!card.reported) {
      OverlayButton(text(R.string.overlay_report), onClick = { controller.toggleReport(id) }, kind = ButtonKind.GHOST)
    }
  }
  if (card.reported) {
    BasicText(
      text(R.string.overlay_reported),
      style = OverlayText.caption.copy(color = colors.textMuted),
      modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
    )
  } else if (card.reporting) {
    BasicText(text(R.string.overlay_report_title), style = OverlayText.label.copy(color = colors.text))
    FlowRow(
      horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.sm),
      verticalArrangement = Arrangement.spacedBy(OverlaySpacing.sm),
    ) {
      REPORT_REASONS.forEach { (reason, label) -> Chip(text(label), onClick = { controller.report(id, reason) }) }
    }
  }
}

private val REPORT_REASONS = listOf(
  ReportReason.SEXUAL to R.string.overlay_reason_sexual,
  ReportReason.HARASSMENT to R.string.overlay_reason_harassment,
  ReportReason.HATE to R.string.overlay_reason_hate,
  ReportReason.MINOR to R.string.overlay_reason_minor,
  ReportReason.SELF_HARM to R.string.overlay_reason_self_harm,
  ReportReason.OTHER to R.string.overlay_reason_other,
)

@Composable
private fun Notice(message: String, accent: androidx.compose.ui.graphics.Color) {
  val colors = LocalOverlayColors.current
  BasicText(
    message,
    modifier = Modifier
      .fillMaxWidth()
      .border(1.dp, accent, RoundedCornerShape(OverlayRadius.sm))
      .padding(OverlaySpacing.sm)
      .semantics { liveRegion = LiveRegionMode.Polite },
    style = OverlayText.caption.copy(color = colors.text),
  )
}

/** Kesin sınır (§4.8): öneri yok; saygı uyarısı ve isteğe bağlı kısa kapanış. */
@Composable
private fun BoundaryContent(closing: String?, controller: PanelController, effects: PanelEffects) {
  val colors = LocalOverlayColors.current
  Column(
    Modifier
      .fillMaxWidth()
      .border(1.dp, colors.danger, RoundedCornerShape(OverlayRadius.md))
      .padding(OverlaySpacing.md)
      .semantics { liveRegion = LiveRegionMode.Polite },
    verticalArrangement = Arrangement.spacedBy(OverlaySpacing.sm),
  ) {
    BasicText(text(R.string.overlay_boundary_title), style = OverlayText.heading.copy(color = colors.text), modifier = Modifier.semantics { heading() })
    BasicText(text(R.string.overlay_boundary_body), style = OverlayText.body.copy(color = colors.text))
  }
  if (closing != null) {
    BasicText(text(R.string.overlay_boundary_closing), style = OverlayText.caption.copy(color = colors.textMuted))
    BasicText(closing, style = OverlayText.body.copy(color = colors.text))
    var copied by remember(closing) { mutableStateOf(false) }
    OverlayButton(
      text(if (copied) R.string.overlay_copied else R.string.overlay_copy),
      onClick = {
        effects.copy(closing)
        copied = true
      },
    )
  }
  OverlayButton(text(R.string.overlay_close), onClick = controller::close, kind = ButtonKind.PRIMARY, modifier = Modifier.fillMaxWidth())
}

@Composable
private fun FailedContent(reason: FailureReason, controller: PanelController, effects: PanelEffects) {
  val colors = LocalOverlayColors.current
  BasicText(
    text(failureText(reason)),
    style = OverlayText.body.copy(color = colors.text),
    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
  )
  if (reason == FailureReason.INSUFFICIENT_CREDITS) {
    OverlayButton(
      text(R.string.overlay_buy_credits),
      onClick = {
        controller.close()
        effects.openStore()
      },
      kind = ButtonKind.PRIMARY,
      modifier = Modifier.fillMaxWidth(),
    )
    OverlayButton(text(R.string.overlay_mode_title), onClick = controller::backToOptions)
    return
  }
  Row(horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.sm)) {
    OverlayButton(text(R.string.common_retry), onClick = controller::analyze, kind = ButtonKind.PRIMARY)
    OverlayButton(text(R.string.overlay_mode_title), onClick = controller::backToOptions)
  }
}

private const val COPIED_FEEDBACK_MS = 1_500L

private fun refineLabel(action: RefineAction): Int = when (action) {
  RefineAction.REGENERATE -> R.string.overlay_regenerate
  RefineAction.MORE_FLIRTY -> R.string.overlay_more_flirty
  RefineAction.MORE_DISTANT -> R.string.overlay_more_distant
  RefineAction.MORE_FRIENDLY -> R.string.overlay_more_friendly
  RefineAction.MORE_BOLD -> R.string.overlay_more_bold
}

/** Yalnızca debug önizleme (ADR-061): cihazda ekrandan okunanlar, gerçekten tarandığı görülsün diye. */
@Composable
private fun PreviewReadout(readout: String) {
  val colors = LocalOverlayColors.current
  Column(
    Modifier
      .fillMaxWidth()
      .background(colors.surface2, RoundedCornerShape(OverlayRadius.sm))
      .padding(OverlaySpacing.sm),
    verticalArrangement = Arrangement.spacedBy(OverlaySpacing.xs),
  ) {
    BasicText(text(R.string.overlay_preview_read_title), style = OverlayText.label.copy(color = colors.text))
    BasicText(readout, style = OverlayText.caption.copy(color = colors.text))
  }
}

private fun toneLabel(tone: Tone): Int = when (tone) {
  Tone.DISTANT -> R.string.overlay_tone_distant
  Tone.BOLD -> R.string.overlay_tone_bold
  Tone.FLIRTY -> R.string.overlay_tone_flirty
  Tone.FRIENDLY -> R.string.overlay_tone_friendly
}

fun failureText(reason: FailureReason): Int = when (reason) {
  FailureReason.SECURE_CONTENT -> R.string.overlay_errors_secure
  FailureReason.UNSUPPORTED -> R.string.overlay_errors_unsupported
  FailureReason.RESTRICTED -> R.string.overlay_errors_restricted
  FailureReason.CAPTURE -> R.string.overlay_errors_capture
  FailureReason.UNAVAILABLE -> R.string.overlay_errors_unavailable
  FailureReason.INSUFFICIENT_CREDITS -> R.string.overlay_errors_insufficient_credits
  FailureReason.NO_CHAT -> R.string.overlay_errors_no_chat
  FailureReason.NO_IMAGE -> R.string.overlay_errors_no_image
  FailureReason.GENERIC -> R.string.overlay_errors_generic
}
