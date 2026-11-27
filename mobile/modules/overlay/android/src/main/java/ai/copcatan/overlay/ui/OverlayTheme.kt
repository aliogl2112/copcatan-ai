package ai.copcatan.overlay.ui

import ai.copcatan.overlay.generated.OverlayColors
import ai.copcatan.overlay.generated.OverlayTokens
import ai.copcatan.overlay.generated.OverlayType
import android.content.Context
import android.content.res.Configuration
import android.content.res.Resources
import android.provider.Settings
import androidx.annotation.StringRes
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import java.util.Locale

val LocalOverlayColors = staticCompositionLocalOf { OverlayTokens.light }
val LocalOverlayResources = staticCompositionLocalOf<Resources> { error("Overlay kaynakları verilmedi") }
val LocalReduceMotion = staticCompositionLocalOf { false }

/** Uygulamada seçilen dile göre kaynaklar (cihaz dili değil; §10). */
fun localizedResources(context: Context, language: String): Resources {
  val config = Configuration(context.resources.configuration)
  config.setLocale(Locale.forLanguageTag(language))
  return context.createConfigurationContext(config).resources
}

fun resolveDark(theme: String, systemDark: Boolean): Boolean = when (theme) {
  "dark" -> true
  "light" -> false
  else -> systemDark
}

/** Sistem animasyonları kapalıysa skeleton parıltısı yerine statik bloklar (§10). */
fun isReduceMotion(context: Context): Boolean =
  Settings.Global.getFloat(context.contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) == 0f

@Composable
fun OverlayTheme(dark: Boolean, resources: Resources, reduceMotion: Boolean, content: @Composable () -> Unit) {
  CompositionLocalProvider(
    LocalOverlayColors provides if (dark) OverlayTokens.dark else OverlayTokens.light,
    LocalOverlayResources provides resources,
    LocalReduceMotion provides reduceMotion,
    content = content,
  )
}

@Composable
@ReadOnlyComposable
fun text(@StringRes id: Int, vararg args: Any): String = LocalOverlayResources.current.getString(id, *args)

object OverlayText {
  val title = TextStyle(fontSize = OverlayType.titleSize, lineHeight = OverlayType.titleLine, fontWeight = FontWeight.Bold)
  val heading = TextStyle(fontSize = OverlayType.headingSize, lineHeight = OverlayType.headingLine, fontWeight = FontWeight.SemiBold)
  val body = TextStyle(fontSize = OverlayType.bodySize, lineHeight = OverlayType.bodyLine, fontWeight = FontWeight.Normal)
  val label = TextStyle(fontSize = OverlayType.labelSize, lineHeight = OverlayType.labelLine, fontWeight = FontWeight.SemiBold)
  val caption = TextStyle(fontSize = OverlayType.captionSize, lineHeight = OverlayType.captionLine, fontWeight = FontWeight.Medium)
}

val OverlayColors.toneColors: Map<ai.copcatan.overlay.model.Tone, androidx.compose.ui.graphics.Color>
  get() = mapOf(
    ai.copcatan.overlay.model.Tone.DISTANT to toneDistant,
    ai.copcatan.overlay.model.Tone.BOLD to toneBold,
    ai.copcatan.overlay.model.Tone.FLIRTY to toneFlirty,
    ai.copcatan.overlay.model.Tone.FRIENDLY to toneFriendly,
  )
