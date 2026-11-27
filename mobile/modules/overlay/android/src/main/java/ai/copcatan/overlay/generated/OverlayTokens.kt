// ÜRETİLDİ: elle düzenleme. Kaynak: mobile/src/i18n/locales ve mobile/src/theme/tokens.ts; komut: npm run generate:native
package ai.copcatan.overlay.generated

import androidx.compose.runtime.Immutable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Immutable
data class OverlayColors(
  val primary: Color,
  val primaryText: Color,
  val onPrimary: Color,
  val secondary: Color,
  val accent: Color,
  val background: Color,
  val surface: Color,
  val surface2: Color,
  val text: Color,
  val textMuted: Color,
  val border: Color,
  val danger: Color,
  val skeletonBase: Color,
  val skeletonHighlight: Color,
  val toneDistant: Color,
  val toneFriendly: Color,
  val toneBold: Color,
  val toneFlirty: Color,
)

object OverlayTokens {
  val light = OverlayColors(
    primary = Color(0xFFD81B60),
    primaryText = Color(0xFFC2185B),
    onPrimary = Color(0xFFFFFFFF),
    secondary = Color(0xFF6D28D9),
    accent = Color(0xFFFFC83D),
    background = Color(0xFFFFF8FA),
    surface = Color(0xFFFFFFFF),
    surface2 = Color(0xFFF5ECF2),
    text = Color(0xFF1B1124),
    textMuted = Color(0xFF6B5A78),
    border = Color(0xFFE4D6E0),
    danger = Color(0xFFB42318),
    skeletonBase = Color(0xFFEFE3EB),
    skeletonHighlight = Color(0xFFF9F3F7),
    toneDistant = Color(0xFF0EA5A4),
    toneFriendly = Color(0xFF16A34A),
    toneBold = Color(0xFFF97316),
    toneFlirty = Color(0xFFD81B60),
  )

  val dark = OverlayColors(
    primary = Color(0xFFFF5C93),
    primaryText = Color(0xFFFF5C93),
    onPrimary = Color(0xFF1B1124),
    secondary = Color(0xFFA78BFA),
    accent = Color(0xFFFFD166),
    background = Color(0xFF0F0A14),
    surface = Color(0xFF1A1322),
    surface2 = Color(0xFF251B30),
    text = Color(0xFFF6EFFA),
    textMuted = Color(0xFFA99BB8),
    border = Color(0xFF3A2D47),
    danger = Color(0xFFFF8A80),
    skeletonBase = Color(0xFF251B30),
    skeletonHighlight = Color(0xFF33263F),
    toneDistant = Color(0xFF2DD4BF),
    toneFriendly = Color(0xFF4ADE80),
    toneBold = Color(0xFFFB923C),
    toneFlirty = Color(0xFFFF5C93),
  )
}

object OverlaySpacing {
  val xs = 4.dp
  val sm = 8.dp
  val md = 16.dp
  val lg = 24.dp
  val xl = 32.dp
  val xxl = 48.dp
}

object OverlayRadius {
  val sm = 8.dp
  val md = 16.dp
  val lg = 24.dp
}

object OverlayType {
  val displaySize = 32.sp
  val displayLine = 40.sp
  val titleSize = 24.sp
  val titleLine = 32.sp
  val headingSize = 18.sp
  val headingLine = 24.sp
  val bodySize = 16.sp
  val bodyLine = 24.sp
  val labelSize = 16.sp
  val labelLine = 24.sp
  val captionSize = 13.sp
  val captionLine = 18.sp
}

object OverlayTiming {
  const val MIN_TOUCH_DP = 48
  const val SKELETON_SHOW_DELAY_MS = 150L
  const val SKELETON_SHIMMER_MS = 1200
}
