package ir.urmia.unigate.ui.components

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Bolt
import androidx.compose.material.icons.filled.PowerSettingsNew
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.urmia.unigate.model.Account
import ir.urmia.unigate.model.ConnectionState
import ir.urmia.unigate.network.GatewayEndpoints
import ir.urmia.unigate.network.QuotaParser
import ir.urmia.unigate.ui.theme.AccentColor
import ir.urmia.unigate.ui.theme.AccentSoftColor
import ir.urmia.unigate.ui.theme.AmberColor
import ir.urmia.unigate.ui.theme.BorderColor
import ir.urmia.unigate.ui.theme.CardColor
import ir.urmia.unigate.ui.theme.ChipBgColor
import ir.urmia.unigate.ui.theme.ChipTextColor
import ir.urmia.unigate.ui.theme.GhostColor
import ir.urmia.unigate.ui.theme.GhostLineColor
import ir.urmia.unigate.ui.theme.GreyColor
import ir.urmia.unigate.ui.theme.InkColor
import ir.urmia.unigate.ui.theme.TextColor
import ir.urmia.unigate.ui.theme.TextMutedColor
import ir.urmia.unigate.ui.theme.TrackColor
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.roundToInt

@Composable
fun QuotaRingCard(
    state: ConnectionState,
    enabled: Boolean,
    thresholdMB: Int,
    onSmartConnect: () -> Unit,
    onDisconnect: () -> Unit,
    modifier: Modifier = Modifier
) {
    val isOnline = state is ConnectionState.Connected
    val activeAcc = (state as? ConnectionState.Connected)?.account

    Box(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(16.dp))
            .background(CardColor)
            .border(1.dp, BorderColor, RoundedCornerShape(16.dp))
            .padding(20.dp)
    ) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                val pillText = when (state) {
                    is ConnectionState.Connected -> when {
                        state.account.quotaError -> "Connected · Quota stale"
                        state.manual -> "Connected · Manual"
                        else -> "Connected"
                    }
                    is ConnectionState.Connecting -> "Connecting…"
                    is ConnectionState.Error -> "Error"
                    ConnectionState.Offline -> "Offline"
                }

                Row(
                    modifier = Modifier
                        .clip(RoundedCornerShape(13.dp))
                        .background(if (isOnline) AccentSoftColor else ChipBgColor)
                        .padding(horizontal = 12.dp, vertical = 5.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .size(8.dp)
                            .clip(CircleShape)
                            .background(if (isOnline) AccentColor else GreyColor)
                    )
                    Spacer(modifier = Modifier.width(6.dp))
                    Text(
                        text = pillText,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = if (isOnline) AccentColor else ChipTextColor
                    )
                }

                if (state is ConnectionState.Connected) {
                    val timeStr = SimpleDateFormat("HH:mm", Locale.getDefault()).format(Date(state.connectedSince))
                    Text(
                        text = "since $timeStr",
                        fontSize = 12.sp,
                        color = TextMutedColor
                    )
                }
            }

            Spacer(modifier = Modifier.height(16.dp))

            if (isOnline && activeAcc != null) {
                val rem = activeAcc.remainingMB
                val quota = activeAcc.quotaMB
                val pct = if (rem.isInfinite()) 1f else if (rem < 0 || quota <= 0) 0f else (rem / quota).toFloat().coerceIn(0f, 1f)
                val isLow = activeAcc.isLow(thresholdMB)
                val animatedProgress by animateFloatAsState(targetValue = pct, animationSpec = tween(600), label = "ringProgress")

                Box(
                    modifier = Modifier.size(170.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Canvas(modifier = Modifier.size(150.dp)) {
                        drawCircle(
                            color = TrackColor,
                            style = Stroke(width = 12.dp.toPx())
                        )
                        if (animatedProgress > 0.001f) {
                            drawArc(
                                color = if (isLow) AmberColor else AccentColor,
                                startAngle = -90f,
                                sweepAngle = 360f * animatedProgress,
                                useCenter = false,
                                style = Stroke(width = 12.dp.toPx(), cap = StrokeCap.Round)
                            )
                        }
                    }

                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(
                            text = if (rem < 0) "…" else QuotaParser.formatSize(rem),
                            fontSize = 26.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = TextColor
                        )
                        Text(
                            text = if (rem < 0) "reading quota" else "left of ${QuotaParser.formatSize(quota)}",
                            fontSize = 12.sp,
                            color = TextMutedColor
                        )
                    }
                }

                Spacer(modifier = Modifier.height(16.dp))

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceEvenly
                ) {
                    StatItem(label = "Account", value = activeAcc.user)
                    StatItem(
                        label = "Speed",
                        value = if (activeAcc.rateMBps > 0.05) String.format(Locale.US, "%.1f MB/s", activeAcc.rateMBps) else "idle"
                    )
                    StatItem(label = "Auto-switch", value = if ((state as? ConnectionState.Connected)?.manual == true) "Off" else calculateEta(activeAcc, thresholdMB))
                }
            } else {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(vertical = 24.dp),
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    Text(
                        text = when (state) {
                            is ConnectionState.Error -> state.message
                            is ConnectionState.Connecting -> "Connecting to ${state.username}"
                            else -> "Disconnected"
                        },
                        fontSize = 20.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = TextColor
                    )
                    Spacer(modifier = Modifier.height(8.dp))
                    Text(
                        text = if (state is ConnectionState.Error) "Check campus Wi-Fi and retry" else "Smart connect picks the account with the most data left",
                        fontSize = 13.sp,
                        color = TextMutedColor,
                        textAlign = TextAlign.Center
                    )
                }
            }

            Spacer(modifier = Modifier.height(20.dp))

            Row(modifier = Modifier.fillMaxWidth()) {
                Button(
                    contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 8.dp),
                    onClick = onSmartConnect,
                    enabled = enabled,
                    modifier = Modifier
                        .weight(1f)
                        .height(46.dp),
                    shape = RoundedCornerShape(12.dp),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = AccentColor,
                        contentColor = InkColor
                    )
                ) {
                    Icon(imageVector = Icons.Default.Bolt, contentDescription = null, modifier = Modifier.size(18.dp))
                    Spacer(modifier = Modifier.width(6.dp))
                    Text(text = "Smart connect", fontWeight = FontWeight.SemiBold)
                }

                if (isOnline) {
                    Spacer(modifier = Modifier.width(10.dp))
                    OutlinedButton(
                        contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 8.dp),
                        onClick = onDisconnect,
                        enabled = enabled,
                        modifier = Modifier
                            .height(46.dp),
                        shape = RoundedCornerShape(12.dp),
                        colors = ButtonDefaults.outlinedButtonColors(
                            containerColor = GhostColor,
                            contentColor = TextColor
                        ),
                        border = ButtonDefaults.outlinedButtonBorder(enabled).copy(width = 1.dp, brush = androidx.compose.ui.graphics.SolidColor(GhostLineColor))
                    ) {
                        Icon(imageVector = Icons.Default.PowerSettingsNew, contentDescription = null, modifier = Modifier.size(18.dp))
                        Spacer(modifier = Modifier.width(6.dp))
                        Text(text = "Disconnect")
                    }
                }
            }
        }
    }
}

@Composable
private fun StatItem(label: String, value: String) {
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Text(text = label, fontSize = 11.sp, color = TextMutedColor)
        Spacer(modifier = Modifier.height(4.dp))
        Text(text = value, fontSize = 14.sp, fontWeight = FontWeight.SemiBold, color = TextColor)
    }
}

private fun calculateEta(a: Account, thresholdMB: Int): String {
    if (a.remainingMB.isInfinite()) return "never"
    if (a.remainingMB < 0 || a.rateMBps <= 0.05) return "—"
    val remainingSec = (a.remainingMB - thresholdMB) / a.rateMBps - GatewayEndpoints.SAFETY_MARGIN_SEC
    val minutes = remainingSec / 60.0
    if (minutes <= 0) return "now"
    return if (minutes >= 90) String.format(Locale.US, "%.1f h", minutes / 60.0) else "~${minutes.roundToInt()} min"
}
