package ai.copcatan.overlay.source

import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.ScreenCheck
import android.graphics.BitmapFactory
import com.google.android.gms.tasks.Task
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.label.ImageLabeling
import com.google.mlkit.vision.label.defaults.ImageLabelerOptions
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException

/** Cihazda okunan ekran: satırlar (konumlu) ve görsel etiketleri (ML Kit İngilizce etiket adları). */
data class ScreenRead(val lines: List<ReadLine>, val labels: List<String>)

/**
 * Yakalanan kareyi cihaz üzerinde ML Kit ile okur (metin + görsel etiketleri): üretimden önce boş ekran kontrolü
 * (ADR-062) ve debug önizleme (ADR-061). Modeller uygulamaya gömülüdür, ağ kullanılmaz; kare ve okunan metin yalnızca
 * bellekte kalır, diske yazılmaz, loglanmaz, JS köprüsüne geçmez, sunucuya gönderilmez.
 */
internal object ScreenReader {
  private const val MIN_LABEL_CONFIDENCE = 0.6f
  private const val MAX_LABELS = 5

  /**
   * Üretimden önce: sohbet modunda en az bir mesaj balonu, görsel modunda en az bir görsel etiketi gerekir. Okuma hata
   * verirse engellenmez (kullanıcı yanlışlıkla durdurulmasın); profil kontrol edilmez.
   */
  suspend fun check(image: CapturedImage, mode: AnalysisMode): ScreenCheck {
    val read = try {
      read(image)
    } catch (e: kotlinx.coroutines.CancellationException) {
      throw e
    } catch (_: Exception) {
      return ScreenCheck.OK
    }
    return when (mode) {
      AnalysisMode.CHAT -> if (ChatLayout.read(read.lines).messages.isEmpty()) ScreenCheck.NO_CHAT else ScreenCheck.OK
      AnalysisMode.IMAGE -> if (read.labels.isEmpty()) ScreenCheck.NO_IMAGE else ScreenCheck.OK
      AnalysisMode.PROFILE -> ScreenCheck.OK
    }
  }

  suspend fun read(image: CapturedImage): ScreenRead {
    val bytes = image.bytes()
    val bitmap = BitmapFactory.decodeByteArray(bytes, 0, bytes.size) ?: return ScreenRead(emptyList(), emptyList())
    val input = InputImage.fromBitmap(bitmap, 0)
    val recognizer = TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS)
    val labeler = ImageLabeling.getClient(ImageLabelerOptions.DEFAULT_OPTIONS)
    return try {
      val width = bitmap.width.toFloat()
      val height = bitmap.height.toFloat()
      val text = recognizer.process(input).await()
      val lines = text.textBlocks.flatMap { it.lines }.mapNotNull { line ->
        val box = line.boundingBox ?: return@mapNotNull null
        ReadLine(line.text, box.left / width, box.right / width, box.top / height, box.bottom / height)
      }
      val labels = labeler.process(input).await()
        .filter { it.confidence >= MIN_LABEL_CONFIDENCE }
        .sortedByDescending { it.confidence }
        .take(MAX_LABELS)
        .map { it.text.lowercase() }
      ScreenRead(lines, labels)
    } finally {
      recognizer.close()
      labeler.close()
      bitmap.recycle()
    }
  }

  private suspend fun <T> Task<T>.await(): T = suspendCancellableCoroutine { cont ->
    addOnSuccessListener { cont.resume(it) }
    addOnFailureListener { cont.resumeWithException(it) }
    addOnCanceledListener { cont.cancel() }
  }
}
