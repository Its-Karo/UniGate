package ir.urmia.unigate.ui.components

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.urmia.unigate.model.Account
import ir.urmia.unigate.network.QuotaParser
import ir.urmia.unigate.ui.theme.AccentColor
import ir.urmia.unigate.ui.theme.AmberColor
import ir.urmia.unigate.ui.theme.AmberTextColor
import ir.urmia.unigate.ui.theme.BorderColor
import ir.urmia.unigate.ui.theme.CardColor
import ir.urmia.unigate.ui.theme.GreyColor
import ir.urmia.unigate.ui.theme.TextColor
import ir.urmia.unigate.ui.theme.TextMutedColor
import ir.urmia.unigate.ui.theme.TrackColor

@Composable
fun PoolBarCard(
    accounts: List<Account>,
    activeAccount: Account?,
    thresholdMB: Int,
    modifier: Modifier = Modifier
) {
    var totalRemaining = 0.0
    var totalQuotas = 0.0

    for (a in accounts) {
        if (a.quotaError) continue
        if (a.remainingMB > 0) totalRemaining += a.remainingMB
        if (a.quotaMB > 0 && !a.quotaMB.isInfinite()) totalQuotas += a.quotaMB
    }

    val now = System.currentTimeMillis()
    val readyBackupCount = accounts.count { it != activeAccount && it.isUsable(now) && !it.isLow(thresholdMB) }

    Box(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(16.dp))
            .background(CardColor)
            .border(1.dp, BorderColor, RoundedCornerShape(16.dp))
            .padding(18.dp)
    ) {
        Column {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = if (accounts.any { it.quotaError }) "Known quota left" else "Left this cycle, all accounts",
                    fontSize = 12.sp,
                    color = TextMutedColor
                )
                Text(
                    text = QuotaParser.formatSize(totalRemaining),
                    fontSize = 17.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = TextColor
                )
            }

            Spacer(modifier = Modifier.height(10.dp))

            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(8.dp)
                    .clip(RoundedCornerShape(4.dp))
                    .background(TrackColor)
            ) {
                if (totalQuotas > 0) {
                    Row(modifier = Modifier.fillMaxWidth()) {
                        var free = 1f
                        for (a in accounts) {
                            if (a.quotaError || a.remainingMB <= 0 || a.remainingMB.isInfinite()) continue
                            val weight = (a.remainingMB / totalQuotas).toFloat().coerceIn(0f, free)
                            if (weight <= 0f) continue
                            free -= weight
                            val segColor = when {
                                a == activeAccount -> AccentColor
                                a.isLow(thresholdMB) -> AmberColor
                                else -> GreyColor
                            }

                            Box(
                                modifier = Modifier
                                    .weight(weight)
                                    .fillMaxHeight()
                                    .background(segColor)
                            )
                        }
                        if (free > 0) Spacer(modifier = Modifier.weight(free))
                    }
                }
            }

            Spacer(modifier = Modifier.height(8.dp))

            val readyText = when (readyBackupCount) {
                0 -> "No backup account ready"
                1 -> "1 backup account ready"
                else -> "$readyBackupCount backup accounts ready"
            }

            Text(
                text = readyText,
                fontSize = 12.sp,
                color = if (readyBackupCount == 0) AmberTextColor else TextMutedColor
            )
        }
    }
}
