package ai.copcatan.overlay.ui

import ai.copcatan.overlay.R
import ai.copcatan.overlay.generated.OverlayRadius
import ai.copcatan.overlay.generated.OverlaySpacing
import ai.copcatan.overlay.model.CropRect
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.panel.CropMath
import ai.copcatan.overlay.panel.HeldFrame
import ai.copcatan.overlay.panel.PanelController
import android.graphics.BitmapFactory
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

/**
 * Görsel modunda gönderilecek kare (ADR-064): yakalanan ekran yalnızca bu native panelde çizilir (JS'e geçmez),
 * kullanıcı köşeleri sürükleyerek kırpar. Yalnızca çerçevedeki alan Üret'te gönderilir.
 */
@Composable
internal fun FramePicker(controller: PanelController, maxHeight: Dp) {
  val colors = LocalOverlayColors.current
  val frame by controller.frame.collectAsState()
  BasicText(text(R.string.overlay_frame_title), style = OverlayText.label.copy(color = colors.text))
  when (val current = frame) {
    null, HeldFrame.Capturing -> {
      val description = text(R.string.overlay_frame_capturing)
      SkeletonBlock(height = 220.dp, modifier = Modifier.semantics { contentDescription = description })
    }
    is HeldFrame.Ready -> {
      BasicText(text(R.string.overlay_frame_body), style = OverlayText.caption.copy(color = colors.textMuted))
      CropImage(current, controller, maxHeight * 0.6f)
      Row(horizontalArrangement = Arrangement.spacedBy(OverlaySpacing.sm)) {
        OverlayButton(text(R.string.overlay_frame_recapture), onClick = controller::recapture)
        if (!current.crop.isFull) {
          OverlayButton(text(R.string.overlay_frame_reset_crop), onClick = { controller.setCrop(CropRect.FULL) }, kind = ButtonKind.GHOST)
        }
      }
    }
    HeldFrame.Secure -> FrameNotice(text(failureText(FailureReason.SECURE_CONTENT)), text(R.string.overlay_frame_recapture), controller)
    HeldFrame.Failed -> FrameNotice(text(R.string.overlay_frame_failed), text(R.string.overlay_frame_recapture), controller)
    HeldFrame.Empty -> FrameNotice(text(R.string.overlay_frame_empty), text(R.string.overlay_frame_capture), controller, danger = false)
  }
}

@Composable
private fun FrameNotice(message: String, action: String, controller: PanelController, danger: Boolean = true) {
  val colors = LocalOverlayColors.current
  BasicText(
    message,
    style = OverlayText.caption.copy(color = if (danger) colors.danger else colors.textMuted),
    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
  )
  OverlayButton(action, onClick = controller::recapture)
}

@Composable
private fun CropImage(frame: HeldFrame.Ready, controller: PanelController, maxHeight: Dp) {
  val colors = LocalOverlayColors.current
  val image = frame.image
  val bitmap = remember(image) {
    if (image.isClosed) null else image.bytes().let { BitmapFactory.decodeByteArray(it, 0, it.size) }
  }
  DisposableEffect(bitmap) { onDispose { bitmap?.recycle() } }
  if (bitmap == null) return
  val crop by rememberUpdatedState(frame.crop)
  val label = text(R.string.overlay_frame_image_label)
  val density = androidx.compose.ui.platform.LocalDensity.current
  val touch = with(density) { HANDLE_TOUCH.toPx() }
  val pad = with(density) { HANDLE_PAD.toPx() }
  Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
    // Dokunma alanı resmin çevresine taşar: kenardaki köşe tutamaçları da yakalanır.
    Box(
      Modifier
        .pointerInput(image) {
          awaitEachGesture {
            val down = awaitFirstDown(requireUnconsumed = false)
            val w = size.width - 2 * pad
            val h = size.height - 2 * pad
            var rect = crop
            val handle = CropMath.pick(rect, (down.position.x - pad) / w, (down.position.y - pad) / h, touch / w, touch / h)
            if (!CropMath.capturesTouch(rect, handle)) return@awaitEachGesture
            // Dokunuş anında sahiplenilir: panel kaydırması dokunma eşiğine hiç ulaşamaz.
            down.consume()
            var last = down.position
            while (true) {
              val change = awaitPointerEvent().changes.firstOrNull { it.id == down.id } ?: break
              if (!change.pressed) break
              val delta = change.position - last
              last = change.position
              change.consume()
              if (delta != Offset.Zero) {
                rect = CropMath.drag(rect, handle, delta.x / w, delta.y / h)
                controller.setCrop(rect)
              }
            }
          }
        }
        .padding(HANDLE_PAD),
    ) {
    Box(
      Modifier
        .heightIn(max = maxHeight)
        .aspectRatio(image.width.toFloat() / image.height, matchHeightConstraintsFirst = true)
        .border(1.dp, colors.border, RoundedCornerShape(OverlayRadius.sm))
        .semantics { contentDescription = label },
    ) {
      Image(
        bitmap = bitmap.asImageBitmap(),
        contentDescription = null,
        contentScale = ContentScale.FillBounds,
        modifier = Modifier.fillMaxSize(),
      )
      Canvas(Modifier.fillMaxSize()) {
        val l = crop.left * size.width
        val t = crop.top * size.height
        val r = crop.right * size.width
        val b = crop.bottom * size.height
        val dim = colors.surface.copy(alpha = 0.7f)
        // Çerçeve dışı soluk: gönderilmeyecek alan.
        drawRect(dim, Offset.Zero, Size(size.width, t))
        drawRect(dim, Offset(0f, b), Size(size.width, size.height - b))
        drawRect(dim, Offset(0f, t), Size(l, b - t))
        drawRect(dim, Offset(r, t), Size(size.width - r, b - t))
        drawRect(colors.primary, Offset(l, t), Size(r - l, b - t), style = Stroke(width = 2.dp.toPx()))
        val handle = 12.dp.toPx()
        listOf(Offset(l, t), Offset(r, t), Offset(l, b), Offset(r, b)).forEach {
          drawCircle(colors.primary, radius = handle, center = it)
        }
      }
    }
    }
  }
}

/** Köşe tutamacının parmakla yakalanma yarıçapı ve resmin çevresindeki ek dokunma payı. */
private val HANDLE_TOUCH = 36.dp
private val HANDLE_PAD = 20.dp
