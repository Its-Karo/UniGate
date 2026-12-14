package ir.urmia.unigate.ui.components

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
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Delete
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.urmia.unigate.model.Account
import ir.urmia.unigate.network.QuotaParser
import ir.urmia.unigate.ui.theme.AccentColor
import ir.urmia.unigate.ui.theme.AccentSoftColor
import ir.urmia.unigate.ui.theme.AmberBgColor
import ir.urmia.unigate.ui.theme.AmberColor
import ir.urmia.unigate.ui.theme.AmberTextColor
import ir.urmia.unigate.ui.theme.BorderColor
import ir.urmia.unigate.ui.theme.ChipBgColor
import ir.urmia.unigate.ui.theme.ChipTextColor
import ir.urmia.unigate.ui.theme.GhostColor
import ir.urmia.unigate.ui.theme.GhostLineColor
import ir.urmia.unigate.ui.theme.GreyColor
import ir.urmia.unigate.ui.theme.RedBgColor
import ir.urmia.unigate.ui.theme.RedColor
import ir.urmia.unigate.ui.theme.RedTextColor
import ir.urmia.unigate.ui.theme.RowActiveColor
import ir.urmia.unigate.ui.theme.RowColor
import ir.urmia.unigate.ui.theme.TextColor
import ir.urmia.unigate.ui.theme.TextMutedColor
import ir.urmia.unigate.ui.theme.TrackColor
import java.util.Locale

@Composable
fun AccountRow(
    account: Account,
    isActive: Boolean,
    enabled: Boolean,
    thresholdMB: Int,
    onConnect: () -> Unit,
    onEdit: () -> Unit,
    onDelete: () -> Unit,
    modifier: Modifier = Modifier
) {
    val isLow = account.isLow(thresholdMB)
    val hasLoginError = !isActive && account.status.contains("login rejected", ignoreCase = true)
    val isSkipped = !isActive && account.failedUntil > System.currentTimeMillis()

    val (chipText, chipBg, chipFg, barColor) = when {
        account.quotaError && !hasLoginError -> Quadruple("Quota stale", AmberBgColor, AmberTextColor, AmberColor)
        isActive -> {
            val speedText = if (account.rateMBps > 0.05) "Active · ${String.format(Locale.US, "%.1f", account.rateMBps)} MB/s" else "Active"
            Quadruple(speedText, AccentSoftColor, AccentColor, if (isLow) AmberColor else AccentColor)
        }
        hasLoginError -> Quadruple("Login failed", RedBgColor, RedTextColor, RedColor)
        isSkipped -> Quadruple("Skipped for now", AmberBgColor, AmberTextColor, AmberColor)
        account.status.contains("unreachable", ignoreCase = true) -> Quadruple("Unreachable", ChipBgColor, ChipTextColor, GreyColor)
        account.remainingMB < 0 -> Quadruple(if (account.status.isEmpty()) "Checking…" else "Error", ChipBgColor, ChipTextColor, GreyColor)
        isLow -> Quadruple("Low", AmberBgColor, AmberTextColor, AmberColor)
        else -> Quadruple("Ready", ChipBgColor, ChipTextColor, GreyColor)
    }

    Box(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .background(if (isActive) RowActiveColor else RowColor)
            .border(
                1.dp,
                if (isActive) AccentColor.copy(alpha = 0.4f) else BorderColor,
                RoundedCornerShape(14.dp)
            )
            .padding(14.dp)
    ) {
        Column {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically
            ) {
                val initials = if (account.user.length > 2) account.user.takeLast(2) else account.user
                Box(
                    modifier = Modifier
                        .size(36.dp)
                        .clip(RoundedCornerShape(10.dp))
                        .background(if (isActive) AccentSoftColor else ChipBgColor),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = initials,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = if (isActive) AccentColor else ChipTextColor
                    )
                }

                Spacer(modifier = Modifier.width(10.dp))

                Column(modifier = Modifier.weight(1f)) {
                    Column {
                        Text(
                            text = account.user,
                            maxLines = 1,
                            overflow = androidx.compose.ui.text.style.TextOverflow.Ellipsis,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = TextColor
                        )
                        Spacer(modifier = Modifier.height(4.dp))
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(8.dp))
                                .background(chipBg)
                                .padding(horizontal = 7.dp, vertical = 2.dp)
                        ) {
                            Text(
                                text = chipText,
                                fontSize = 11.sp,
                                color = chipFg
                            )
                        }
                    }

                    Spacer(modifier = Modifier.height(2.dp))

                    Text(
                        text = "${QuotaParser.formatSize(account.remainingMB)} / ${QuotaParser.formatSize(account.quotaMB)}",
                        fontSize = 12.sp,
                        color = TextMutedColor
                    )
                }

                if (!isActive) {
                    if (hasLoginError) {
                        OutlinedButton(
                            enabled = enabled,
                            onClick = onEdit,
                            shape = RoundedCornerShape(8.dp),
                            colors = ButtonDefaults.outlinedButtonColors(
                                containerColor = RedBgColor,
                                contentColor = RedTextColor
                            ),
                            border = ButtonDefaults.outlinedButtonBorder(enabled).copy(
                                width = 1.dp,
                                brush = SolidColor(RedColor.copy(alpha = 0.4f))
                            ),
                            contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 10.dp, vertical = 4.dp),
                            modifier = Modifier.height(44.dp)
                        ) {
                            Text(text = "Fix", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                        }
                    } else {
                        OutlinedButton(
                            enabled = enabled,
                            onClick = onConnect,
                            shape = RoundedCornerShape(8.dp),
                            colors = ButtonDefaults.outlinedButtonColors(
                                containerColor = GhostColor,
                                contentColor = TextColor
                            ),
                            border = ButtonDefaults.outlinedButtonBorder(enabled).copy(
                                width = 1.dp,
                                brush = SolidColor(GhostLineColor)
                            ),
                            contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 10.dp, vertical = 4.dp),
                            modifier = Modifier.height(44.dp)
                        ) {
                            Text(text = "Connect", fontSize = 12.sp)
                        }
                    }

                    Spacer(modifier = Modifier.width(6.dp))

                    IconButton(
                        enabled = enabled,
                        onClick = onDelete,
                        modifier = Modifier.size(44.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Outlined.Delete,
                            contentDescription = "Delete",
                            tint = GreyColor,
                            modifier = Modifier.size(16.dp)
                        )
                    }
                }
            }

            Spacer(modifier = Modifier.height(10.dp))

            val pct = when {
                account.remainingMB.isInfinite() -> 1f
                account.remainingMB < 0 || account.quotaMB <= 0 -> 0f
                else -> (account.remainingMB / account.quotaMB).toFloat().coerceIn(0f, 1f)
            }

            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(4.dp)
                    .clip(RoundedCornerShape(2.dp))
                    .background(TrackColor)
            ) {
                if (pct > 0f) {
                    Box(
                        modifier = Modifier
                            .fillMaxWidth(pct)
                            .height(4.dp)
                            .background(barColor)
                    )
                }
            }
        }
    }
}

private data class Quadruple<A, B, C, D>(val first: A, val second: B, val third: C, val fourth: D)
