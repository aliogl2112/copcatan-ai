package ai.copcatan.overlay.ui

import ai.copcatan.overlay.generated.OverlayRadius
import ai.copcatan.overlay.generated.OverlaySpacing
import ai.copcatan.overlay.generated.OverlayTiming
import androidx.compose.animation.animateColor
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

/**
 * Tek Compose skeleton karşılığı (§10; JS `Skeleton` bileşeniyle aynı kurallar): 150 ms'den kısa beklemede hiç
 * görünmez ama yeri ayrılır (yerleşim zıplamaz), sonra parıltı; reduce-motion açıksa statik blok.
 * Yükleme göstergesi olarak yalnızca bu kullanılır.
 */
@Composable
fun SkeletonBlock(height: Dp, modifier: Modifier = Modifier, widthFraction: Float = 1f) {
  var visible by remember { mutableStateOf(false) }
  LaunchedEffect(Unit) {
    delay(OverlayTiming.SKELETON_SHOW_DELAY_MS)
    visible = true
  }
  val colors = LocalOverlayColors.current
  val color = when {
    !visible -> Color.Transparent
    LocalReduceMotion.current -> colors.skeletonBase
    else -> {
      val transition = rememberInfiniteTransition(label = "skeleton")
      val animated by transition.animateColor(
        initialValue = colors.skeletonBase,
        targetValue = colors.skeletonHighlight,
        animationSpec = infiniteRepeatable(
          tween(OverlayTiming.SKELETON_SHIMMER_MS / 2, easing = LinearEasing),
          RepeatMode.Reverse,
        ),
        label = "skeletonColor",
      )
      animated
    }
  }
  Box(
    modifier
      .fillMaxWidth(widthFraction)
      .height(height)
      .background(color, RoundedCornerShape(OverlayRadius.sm)),
  )
}

/** Öneri kartının boyutunu taklit eden skeleton. */
@Composable
fun SuggestionCardSkeleton(description: String, modifier: Modifier = Modifier) {
  Column(
    modifier
      .fillMaxWidth()
      .semantics { contentDescription = description },
  ) {
    SkeletonBlock(height = 18.dp, widthFraction = 0.3f)
    Box(Modifier.height(OverlaySpacing.sm))
    SkeletonBlock(height = 22.dp)
    Box(Modifier.height(OverlaySpacing.xs))
    SkeletonBlock(height = 22.dp, widthFraction = 0.7f)
    Box(Modifier.height(OverlaySpacing.md))
    SkeletonBlock(height = OverlayTiming.MIN_TOUCH_DP.dp, widthFraction = 0.6f)
  }
}
