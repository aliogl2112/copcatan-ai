package ai.copcatan.overlay.ui

import ai.copcatan.overlay.generated.OverlayRadius
import ai.copcatan.overlay.generated.OverlaySpacing
import ai.copcatan.overlay.generated.OverlayTiming
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.disabled
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

enum class ButtonKind { PRIMARY, SECONDARY, GHOST }

/**
 * Overlay düğmesi: en az 48 dp. Bekleyen düğme spinner almaz; pasifleşir ve etiketi değişir (§10).
 */
@Composable
fun OverlayButton(
  label: String,
  onClick: () -> Unit,
  modifier: Modifier = Modifier,
  kind: ButtonKind = ButtonKind.SECONDARY,
  enabled: Boolean = true,
) {
  val colors = LocalOverlayColors.current
  val (bg, fg) = when (kind) {
    ButtonKind.PRIMARY -> colors.primary to colors.onPrimary
    ButtonKind.SECONDARY -> colors.surface2 to colors.text
    ButtonKind.GHOST -> Color.Transparent to colors.primaryText
  }
  val shape = RoundedCornerShape(OverlayRadius.md)
  Box(
    modifier
      .defaultMinSize(minWidth = OverlayTiming.MIN_TOUCH_DP.dp, minHeight = OverlayTiming.MIN_TOUCH_DP.dp)
      .background(if (enabled) bg else bg.copy(alpha = 0.5f), shape)
      .clickable(enabled = enabled, role = Role.Button, onClick = onClick)
      .semantics { if (!enabled) disabled() }
      .padding(horizontal = OverlaySpacing.md, vertical = OverlaySpacing.sm),
    contentAlignment = Alignment.Center,
  ) {
    BasicText(label, style = OverlayText.label.copy(color = if (enabled) fg else fg.copy(alpha = 0.6f), textAlign = TextAlign.Center))
  }
}

/** İki/üç seçenekli seçim (JS `SegmentedControl` karşılığı). */
@Composable
fun <T> Segmented(options: List<Pair<T, String>>, selected: T, onSelect: (T) -> Unit, modifier: Modifier = Modifier) {
  val colors = LocalOverlayColors.current
  Row(
    modifier
      .fillMaxWidth()
      .background(colors.surface2, RoundedCornerShape(OverlayRadius.md))
      .padding(OverlaySpacing.xs),
    horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.xs),
  ) {
    options.forEach { (value, label) ->
      val isSelected = value == selected
      Box(
        Modifier
          .weight(1f)
          .defaultMinSize(minHeight = OverlayTiming.MIN_TOUCH_DP.dp)
          .background(if (isSelected) colors.surface else Color.Transparent, RoundedCornerShape(OverlayRadius.sm))
          .then(if (isSelected) Modifier.border(1.dp, colors.border, RoundedCornerShape(OverlayRadius.sm)) else Modifier)
          .clickable(role = Role.RadioButton) { onSelect(value) }
          .semantics { this.selected = isSelected },
        contentAlignment = Alignment.Center,
      ) {
        BasicText(
          label,
          style = OverlayText.label.copy(color = if (isSelected) colors.text else colors.textMuted, textAlign = TextAlign.Center),
        )
      }
    }
  }
}

/** Ton düzeltme çipleri (§4.7). */
@Composable
fun Chip(label: String, onClick: () -> Unit, enabled: Boolean = true) {
  val colors = LocalOverlayColors.current
  Box(
    Modifier
      .defaultMinSize(minHeight = OverlayTiming.MIN_TOUCH_DP.dp)
      .border(1.dp, colors.border, RoundedCornerShape(OverlayRadius.md))
      .clickable(enabled = enabled, role = Role.Button, onClick = onClick)
      .padding(horizontal = OverlaySpacing.md - OverlaySpacing.xs, vertical = OverlaySpacing.sm),
    contentAlignment = Alignment.Center,
  ) {
    BasicText(label, style = OverlayText.caption.copy(color = if (enabled) colors.text else colors.textMuted))
  }
}

/** Tek seçimli çip (amaç seçimi, §4.9): seçili olan birincil renkli çerçeve alır. */
@Composable
fun ChoiceChip(label: String, selected: Boolean, onClick: () -> Unit) {
  val colors = LocalOverlayColors.current
  Box(
    Modifier
      .defaultMinSize(minHeight = OverlayTiming.MIN_TOUCH_DP.dp)
      .background(if (selected) colors.surface else Color.Transparent, RoundedCornerShape(OverlayRadius.md))
      .border(if (selected) 2.dp else 1.dp, if (selected) colors.primary else colors.border, RoundedCornerShape(OverlayRadius.md))
      .clickable(role = Role.RadioButton, onClick = onClick)
      .semantics { this.selected = selected }
      .padding(horizontal = OverlaySpacing.md - OverlaySpacing.xs, vertical = OverlaySpacing.sm),
    contentAlignment = Alignment.Center,
  ) {
    BasicText(label, style = OverlayText.caption.copy(color = if (selected) colors.text else colors.textMuted))
  }
}

/** Küçük "?" bilgi düğmesi: 48 dp dokunma alanı, görünen daire 22 dp. */
@Composable
fun InfoButton(label: String, onClick: () -> Unit) {
  val colors = LocalOverlayColors.current
  Box(
    Modifier
      .size(OverlayTiming.MIN_TOUCH_DP.dp)
      .clickable(role = Role.Button, onClick = onClick)
      .semantics { contentDescription = label },
    contentAlignment = Alignment.Center,
  ) {
    Box(
      Modifier
        .size(22.dp)
        .border(1.5.dp, colors.textMuted, CircleShape),
      contentAlignment = Alignment.Center,
    ) {
      BasicText("?", style = OverlayText.caption.copy(color = colors.textMuted, textAlign = TextAlign.Center))
    }
  }
}

/**
 * Yalnızca ikonlu düğme (ör. "Tekrar üret"): metin yok, TalkBack [description]'ı okur. İkon Canvas ile çizilir; ikon
 * kütüphanesi bağımlılığı eklenmez.
 */
@Composable
fun OverlayIconButton(description: String, onClick: () -> Unit, modifier: Modifier = Modifier, icon: @Composable (Color) -> Unit) {
  val colors = LocalOverlayColors.current
  Box(
    modifier
      .defaultMinSize(minWidth = OverlayTiming.MIN_TOUCH_DP.dp, minHeight = OverlayTiming.MIN_TOUCH_DP.dp)
      .background(colors.surface2, RoundedCornerShape(OverlayRadius.md))
      .clickable(role = Role.Button, onClick = onClick)
      .semantics { contentDescription = description }
      .padding(OverlaySpacing.sm),
    contentAlignment = Alignment.Center,
  ) {
    icon(colors.text)
  }
}

/** "Yenile" ikonu: açık çember yay ve ucunda ok başı. */
@Composable
fun RepeatIcon(color: Color, size: androidx.compose.ui.unit.Dp = 22.dp) {
  androidx.compose.foundation.Canvas(Modifier.size(size)) {
    val stroke = this.size.minDimension * 0.11f
    val inset = stroke / 2 + this.size.minDimension * 0.08f
    val arcSize = androidx.compose.ui.geometry.Size(this.size.width - inset * 2, this.size.height - inset * 2)
    drawArc(
      color = color,
      startAngle = -60f,
      sweepAngle = 300f,
      useCenter = false,
      topLeft = androidx.compose.ui.geometry.Offset(inset, inset),
      size = arcSize,
      style = androidx.compose.ui.graphics.drawscope.Stroke(width = stroke, cap = androidx.compose.ui.graphics.StrokeCap.Round),
    )
    // Yayın başladığı noktada (saat 2 yönü) saat yönünde ok başı.
    val r = arcSize.width / 2
    val cx = this.size.width / 2
    val cy = this.size.height / 2
    val angle = Math.toRadians(-60.0)
    val tip = androidx.compose.ui.geometry.Offset(cx + (r * kotlin.math.cos(angle)).toFloat(), cy + (r * kotlin.math.sin(angle)).toFloat())
    val head = this.size.minDimension * 0.26f
    val path = androidx.compose.ui.graphics.Path().apply {
      moveTo(tip.x + head * 0.55f, tip.y - head * 0.75f)
      lineTo(tip.x + head * 0.15f, tip.y + head * 0.2f)
      lineTo(tip.x - head * 0.85f, tip.y - head * 0.25f)
      close()
    }
    drawPath(path, color)
  }
}
