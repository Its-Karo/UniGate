package ir.urmia.unigate.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable

private val DarkColorScheme = darkColorScheme(
    primary = AccentColor,
    onPrimary = InkColor,
    primaryContainer = AccentSoftColor,
    onPrimaryContainer = AccentColor,
    secondary = AmberColor,
    onSecondary = InkColor,
    background = BgColor,
    onBackground = TextColor,
    surface = CardColor,
    onSurface = TextColor,
    surfaceVariant = RowColor,
    onSurfaceVariant = TextMutedColor,
    outline = BorderColor,
    error = RedColor,
    onError = InkColor
)

@Composable
fun UniGateTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = DarkColorScheme,
        typography = Typography,
        content = content
    )
}
