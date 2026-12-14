package ir.urmia.unigate.ui.components

import androidx.compose.foundation.background
import androidx.compose.foundation.border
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
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.urmia.unigate.model.LogEvent
import ir.urmia.unigate.ui.theme.AccentColor
import ir.urmia.unigate.ui.theme.AmberColor
import ir.urmia.unigate.ui.theme.BorderColor
import ir.urmia.unigate.ui.theme.CardColor
import ir.urmia.unigate.ui.theme.GreyColor
import ir.urmia.unigate.ui.theme.TextColor
import ir.urmia.unigate.ui.theme.TextMutedColor
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@Composable
fun LogListCard(
    events: List<LogEvent>,
    modifier: Modifier = Modifier
) {
    Box(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(16.dp))
            .background(CardColor)
            .border(1.dp, BorderColor, RoundedCornerShape(16.dp))
            .padding(18.dp)
    ) {
        Column {
            Text(
                text = "Activity",
                fontSize = 14.sp,
                color = TextColor
            )

            Spacer(modifier = Modifier.height(10.dp))

            if (events.isEmpty()) {
                Text(
                    text = "Nothing yet",
                    fontSize = 13.sp,
                    color = TextMutedColor
                )
            } else {
                for (ev in events.take(8)) {
                    val dotColor = when {
                        ev.message.startsWith("Connected") || ev.message.startsWith("Switched") -> AccentColor
                        ev.message.contains("low", ignoreCase = true) || ev.message.contains("failed", ignoreCase = true) -> AmberColor
                        else -> GreyColor
                    }

                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 4.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Box(
                            modifier = Modifier
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(dotColor)
                        )
                        Spacer(modifier = Modifier.width(8.dp))
                        val timeStr = SimpleDateFormat("HH:mm:ss", Locale.getDefault()).format(Date(ev.timestamp))
                        Text(
                            text = timeStr,
                            fontSize = 12.sp,
                            color = TextMutedColor,
                            modifier = Modifier.width(60.dp)
                        )
                        Spacer(modifier = Modifier.width(8.dp))
                        Text(
                            text = ev.message,
                            fontSize = 13.sp,
                            color = TextColor,
                            maxLines = 1
                        )
                    }
                }
            }
        }
    }
}
