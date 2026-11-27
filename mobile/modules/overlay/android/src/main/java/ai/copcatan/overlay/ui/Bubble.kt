package ai.copcatan.overlay.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp

const val BUBBLE_SIZE_DP = 56

/**
 * Yüzen baloncuk: iki üst üste binen konuşma balonu (secondary + primary, §10 marka konsepti). Dokunma paneli
 * açar; sürükleme konumu değiştirir. Uygulama yalnızca bu dokunuşla çalışır (§1).
 */
@Composable
fun Bubble(label: String, onTap: () -> Unit, onDrag: (Offset) -> Unit, onDragEnd: () -> Unit) {
  val colors = LocalOverlayColors.current
  Canvas(
    Modifier
      .size(BUBBLE_SIZE_DP.dp)
      .semantics {
        contentDescription = label
        role = Role.Button
        onClick { onTap(); true }
      }
      .pointerInput(Unit) { detectTapGestures(onTap = { onTap() }) }
      .pointerInput(Unit) {
        detectDragGestures(onDragEnd = onDragEnd, onDragCancel = onDragEnd) { change, amount ->
          change.consume()
          onDrag(amount)
        }
      },
  ) {
    val r = size.minDimension * 0.34f
    drawCircle(colors.surface, radius = size.minDimension / 2f)
    drawCircle(colors.secondary, radius = r, center = Offset(size.width * 0.40f, size.height * 0.42f))
    drawCircle(colors.primary, radius = r, center = Offset(size.width * 0.60f, size.height * 0.58f))
    drawCircle(colors.accent, radius = r * 0.22f, center = Offset(size.width * 0.5f, size.height * 0.5f))
  }
}
