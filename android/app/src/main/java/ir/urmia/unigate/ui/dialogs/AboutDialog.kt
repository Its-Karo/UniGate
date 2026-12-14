package ir.urmia.unigate.ui.dialogs

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import ir.urmia.unigate.ui.theme.AccentColor
import ir.urmia.unigate.ui.theme.AccentHotColor
import ir.urmia.unigate.ui.theme.AccentSoftColor
import ir.urmia.unigate.ui.theme.BgColor
import ir.urmia.unigate.ui.theme.BorderColor
import ir.urmia.unigate.ui.theme.CardColor
import ir.urmia.unigate.ui.theme.ChipTextColor
import ir.urmia.unigate.ui.theme.FieldColor
import ir.urmia.unigate.ui.theme.InkColor
import ir.urmia.unigate.ui.theme.RowActiveColor
import ir.urmia.unigate.ui.theme.RowColor
import ir.urmia.unigate.ui.theme.TextColor
import ir.urmia.unigate.ui.theme.TextMutedColor

private const val MIT_LICENSE = """MIT License

Copyright (c) 2026 Karo

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE."""

private const val THIRD_PARTY_NOTICES = """UniGate (by Karo) uses the following open-source libraries:

• Jetpack Compose & Material 3 (AndroidX)
  Apache License 2.0 — The Android Open Source Project

• AndroidX Security Crypto
  Apache License 2.0 — The Android Open Source Project

• Kotlin & Kotlinx Coroutines
  Apache License 2.0 — JetBrains s.r.o.

• OkHttp
  Apache License 2.0 — Square, Inc.

• JUnit 4 (Unit Tests)
  Eclipse Public License 1.0"""

@Composable
fun KaroLogoBadge(modifier: Modifier = Modifier) {
    Canvas(modifier = modifier) {
        val s = size.minDimension / 24f
        drawRoundRect(
            color = BgColor,
            topLeft = Offset(1f * s, 1f * s),
            size = Size(22f * s, 22f * s),
            cornerRadius = CornerRadius(5.6f * s, 5.6f * s)
        )
        drawRoundRect(
            color = AccentColor.copy(alpha = 0.6f),
            topLeft = Offset(1f * s, 1f * s),
            size = Size(22f * s, 22f * s),
            cornerRadius = CornerRadius(5.6f * s, 5.6f * s),
            style = Stroke(width = 0.8f * s)
        )
        // Karo 'K'
        drawLine(TextColor, Offset(6.4f * s, 6.3f * s), Offset(6.4f * s, 17.7f * s), strokeWidth = 1.9f * s, cap = StrokeCap.Round)
        drawLine(TextColor, Offset(7.1f * s, 12f * s), Offset(12.5f * s, 6.5f * s), strokeWidth = 1.8f * s, cap = StrokeCap.Round)
        drawLine(TextColor, Offset(7.1f * s, 12f * s), Offset(12.5f * s, 17.5f * s), strokeWidth = 1.8f * s, cap = StrokeCap.Round)
        // Transmitter node
        drawCircle(AccentHotColor, radius = 1.05f * s, center = Offset(12f * s, 12f * s))
        // Signal waves
        drawArc(
            color = AccentColor,
            startAngle = -42f,
            sweepAngle = 84f,
            useCenter = false,
            topLeft = Offset(7.8f * s, 8.6f * s),
            size = Size(6.8f * s, 6.8f * s),
            style = Stroke(width = 1.3f * s, cap = StrokeCap.Round)
        )
        drawArc(
            color = AccentColor,
            startAngle = -42f,
            sweepAngle = 84f,
            useCenter = false,
            topLeft = Offset(5.4f * s, 6.2f * s),
            size = Size(11.6f * s, 11.6f * s),
            style = Stroke(width = 1.3f * s, cap = StrokeCap.Round)
        )
    }
}

@Composable
fun AboutDialog(
    versionName: String,
    onDismiss: () -> Unit
) {
    var selectedTab by remember { mutableIntStateOf(0) }
    val uriHandler = LocalUriHandler.current
    val tabs = listOf("Overview", "MIT License", "Third-Party")

    Dialog(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(20.dp))
                .background(CardColor)
                .border(1.dp, BorderColor, RoundedCornerShape(20.dp))
                .padding(20.dp)
        ) {
            // Hero header
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(14.dp))
                    .background(RowColor)
                    .border(1.dp, BorderColor, RoundedCornerShape(14.dp))
                    .padding(14.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                KaroLogoBadge(modifier = Modifier.size(52.dp))
                Spacer(modifier = Modifier.width(14.dp))
                Column {
                    Text(
                        text = "UniGate",
                        fontSize = 18.sp,
                        fontWeight = FontWeight.Bold,
                        color = TextColor
                    )
                    Spacer(modifier = Modifier.height(4.dp))
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(99.dp))
                            .background(AccentSoftColor)
                            .padding(horizontal = 10.dp, vertical = 2.dp)
                    ) {
                        Text(
                            text = "v$versionName · by Karo",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = AccentColor
                        )
                    }
                }
            }

            Spacer(modifier = Modifier.height(14.dp))

            // Tabs
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                tabs.forEachIndexed { index, title ->
                    val active = selectedTab == index
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(8.dp))
                            .background(if (active) RowActiveColor else FieldColor)
                            .border(1.dp, if (active) AccentColor else BorderColor, RoundedCornerShape(8.dp))
                            .clickable { selectedTab = index }
                            .padding(vertical = 8.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = title,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = if (active) AccentColor else TextMutedColor
                        )
                    }
                }
            }

            Spacer(modifier = Modifier.height(12.dp))

            // Content body
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .heightIn(min = 180.dp, max = 240.dp)
                    .clip(RoundedCornerShape(12.dp))
                    .background(FieldColor)
                    .border(1.dp, BorderColor, RoundedCornerShape(12.dp))
                    .padding(14.dp)
                    .verticalScroll(rememberScrollState())
            ) {
                when (selectedTab) {
                    0 -> Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Text(
                            text = "Campus Wi-Fi & quota manager for Urmia University, designed and built by Karo.",
                            fontSize = 13.sp,
                            color = TextColor
                        )
                        InfoLine("Creator", "Karo")
                        InfoLine("License", "MIT License (Open Source)")
                        InfoLine("Security", "Android Keystore EncryptedPrefs")
                        TextButton(
                            onClick = { uriHandler.openUri("https://github.com/Its-Karo/UniGate") }
                        ) {
                            Text("View on GitHub", color = AccentColor, fontWeight = FontWeight.SemiBold)
                        }
                    }
                    1 -> Text(
                        text = MIT_LICENSE,
                        fontSize = 11.sp,
                        fontFamily = FontFamily.Monospace,
                        color = ChipTextColor
                    )
                    else -> Text(
                        text = THIRD_PARTY_NOTICES,
                        fontSize = 11.sp,
                        fontFamily = FontFamily.Monospace,
                        color = ChipTextColor
                    )
                }
            }

            Spacer(modifier = Modifier.height(16.dp))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.End
            ) {
                Button(
                    onClick = onDismiss,
                    shape = RoundedCornerShape(10.dp),
                    colors = ButtonDefaults.buttonColors(containerColor = AccentColor, contentColor = InkColor)
                ) {
                    Text("Close", fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}

@Composable
private fun InfoLine(label: String, value: String) {
    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
        Text(text = label, fontSize = 12.sp, color = TextMutedColor)
        Text(text = value, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, color = TextColor)
    }
}
