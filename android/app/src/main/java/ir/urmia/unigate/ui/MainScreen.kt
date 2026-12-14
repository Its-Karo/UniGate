package ir.urmia.unigate.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.urmia.unigate.model.Account
import ir.urmia.unigate.model.ConnectionState
import ir.urmia.unigate.model.LogEvent
import ir.urmia.unigate.ui.components.AccountRow
import ir.urmia.unigate.ui.components.LogListCard
import ir.urmia.unigate.ui.components.PoolBarCard
import ir.urmia.unigate.ui.components.QuotaRingCard
import ir.urmia.unigate.ui.dialogs.AboutDialog
import ir.urmia.unigate.ui.dialogs.AddAccountDialog
import ir.urmia.unigate.ui.dialogs.KaroLogoBadge
import ir.urmia.unigate.ui.theme.AccentColor
import ir.urmia.unigate.ui.theme.BgColor
import ir.urmia.unigate.ui.theme.BorderColor
import ir.urmia.unigate.ui.theme.CardColor
import ir.urmia.unigate.ui.theme.ChipBgColor
import ir.urmia.unigate.ui.theme.ChipTextColor
import ir.urmia.unigate.ui.theme.GhostColor
import ir.urmia.unigate.ui.theme.InkColor
import ir.urmia.unigate.ui.theme.TextColor
import ir.urmia.unigate.ui.theme.TextMutedColor
import ir.urmia.unigate.ui.theme.TrackColor
import kotlin.math.roundToInt

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MainScreen(
    connectionState: ConnectionState,
    operation: String?,
    accounts: List<Account>,
    events: List<LogEvent>,
    thresholdMB: Int,
    isAutoStart: Boolean,
    onSmartConnect: () -> Unit,
    onDisconnect: () -> Unit,
    onManualConnect: (Account) -> Unit,
    onRefreshAll: () -> Unit,
    onAddOrUpdateAccount: (String, String) -> Unit,
    onRemoveAccount: (Account) -> Unit,
    onVerifyAccount: suspend (String, String) -> Pair<Boolean, String>,
    onThresholdChange: (Int) -> Unit,
    onAutoStartChange: (Boolean) -> Unit
) {
    var showAddDialog by remember { mutableStateOf(false) }
    var showAboutDialog by remember { mutableStateOf(false) }
    var editUsername by remember { mutableStateOf<String?>(null) }

    var pendingDelete by remember { mutableStateOf<Account?>(null) }
    val activeAccount = (connectionState as? ConnectionState.Connected)?.account

    pendingDelete?.let { account ->
        androidx.compose.material3.AlertDialog(
            onDismissRequest = { pendingDelete = null },
            title = { Text("Remove ${account.user}?") },
            confirmButton = {
                Button(onClick = {
                    onRemoveAccount(account)
                    pendingDelete = null
                }) { Text("Remove") }
            },
            dismissButton = {
                androidx.compose.material3.TextButton(onClick = { pendingDelete = null }) { Text("Cancel") }
            }
        )
    }

    val snackbar = remember { androidx.compose.material3.SnackbarHostState() }
    var lastEvent by remember { mutableStateOf(events.firstOrNull()) }
    androidx.compose.runtime.LaunchedEffect(events.firstOrNull()) {
        val latest = events.firstOrNull()
        if (latest != null && latest != lastEvent) {
            lastEvent = latest
            snackbar.currentSnackbarData?.dismiss()
            snackbar.showSnackbar(latest.message)
        }
    }

    Scaffold(
        snackbarHost = { androidx.compose.material3.SnackbarHost(snackbar) },
        bottomBar = {
            if (operation != null) {
                androidx.compose.material3.Surface(color = CardColor) {
                    Column(modifier = Modifier.fillMaxWidth().padding(16.dp)) {
                        Text(operation, color = TextColor, modifier = Modifier.padding(vertical = 8.dp))
                        androidx.compose.material3.LinearProgressIndicator(
                            modifier = Modifier.fillMaxWidth(), color = AccentColor
                        )
                    }
                }
            }
        },
        topBar = {
            TopAppBar(
                title = {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        KaroLogoBadge(modifier = Modifier.size(26.dp))
                        Spacer(modifier = Modifier.width(8.dp))
                        Text(
                            text = "UniGate",
                            fontSize = 20.sp,
                            fontWeight = FontWeight.Bold,
                            color = TextColor
                        )
                        Spacer(modifier = Modifier.width(8.dp))
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(6.dp))
                                .background(ChipBgColor)
                                .padding(horizontal = 8.dp, vertical = 2.dp)
                        ) {
                            Text(
                                text = "${accounts.size}",
                                fontSize = 11.sp,
                                color = ChipTextColor
                            )
                        }
                    }
                },
                actions = {
                    IconButton(onClick = { showAboutDialog = true }) {
                        Icon(imageVector = Icons.Outlined.Info, contentDescription = "About", tint = TextMutedColor)
                    }
                    IconButton(enabled = operation == null && accounts.isNotEmpty(), onClick = onRefreshAll) {
                        Icon(imageVector = Icons.Default.Refresh, contentDescription = "Refresh", tint = TextColor)
                    }
                    Button(
                        enabled = operation == null,
                        onClick = {
                            editUsername = null
                            showAddDialog = true
                        },
                        shape = RoundedCornerShape(10.dp),
                        colors = ButtonDefaults.buttonColors(containerColor = GhostColor, contentColor = TextColor),
                        modifier = Modifier.padding(end = 12.dp)
                    ) {
                        Icon(imageVector = Icons.Default.Add, contentDescription = null, modifier = Modifier.size(16.dp))
                        Spacer(modifier = Modifier.width(4.dp))
                        Text(text = "Add account", fontSize = 12.sp)
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(containerColor = BgColor)
            )
        },
        containerColor = BgColor
    ) { padding ->
        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding)
                .padding(horizontal = 16.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp)
        ) {
            if (accounts.isNotEmpty()) {
                item {
                    QuotaRingCard(
                        state = connectionState,
                        enabled = operation == null,
                        thresholdMB = thresholdMB,
                        onSmartConnect = onSmartConnect,
                        onDisconnect = onDisconnect
                    )
                }

                item {
                    PoolBarCard(
                        accounts = accounts,
                        activeAccount = activeAccount,
                        thresholdMB = thresholdMB
                    )
                }

                item {
                    Text(
                        text = "Accounts",
                        fontSize = 15.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = TextColor,
                        modifier = Modifier.padding(top = 4.dp)
                    )
                }

                items(accounts, key = { it.user }) { account ->
                    AccountRow(
                        account = account,
                        isActive = account.user == activeAccount?.user,
                        enabled = operation == null,
                        thresholdMB = thresholdMB,
                        onConnect = { onManualConnect(account) },
                        onEdit = {
                            editUsername = account.user
                            showAddDialog = true
                        },
                        onDelete = { pendingDelete = account }
                    )
                }

                item {
                    SettingsCard(
                        thresholdMB = thresholdMB,
                        isAutoStart = isAutoStart,
                        onThresholdChange = onThresholdChange,
                        onAutoStartChange = onAutoStartChange
                    )
                }
            } else {
                item {
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(16.dp))
                            .background(CardColor)
                            .border(1.dp, BorderColor, RoundedCornerShape(16.dp))
                            .padding(24.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            Text(
                                text = "No accounts yet",
                                fontSize = 16.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = TextColor
                            )
                            Spacer(modifier = Modifier.height(6.dp))
                            Text(
                                text = "Add your campus login to check your quota and connect.",
                                fontSize = 13.sp,
                                color = TextMutedColor,
                                textAlign = androidx.compose.ui.text.style.TextAlign.Center
                            )
                            Spacer(modifier = Modifier.height(16.dp))
                            Button(
                                enabled = operation == null,
                                onClick = { showAddDialog = true },
                                shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(containerColor = AccentColor, contentColor = InkColor)
                            ) {
                                Icon(imageVector = Icons.Default.Add, contentDescription = null)
                                Spacer(modifier = Modifier.width(6.dp))
                                Text(text = "Add your first account")
                            }
                        }
                    }
                }
            }

            item {
                LogListCard(events = events)
            }

            item {
                Spacer(modifier = Modifier.height(24.dp))
            }
        }
    }

    if (showAddDialog) {
        AddAccountDialog(
            initialUsername = editUsername,
            onDismiss = { showAddDialog = false },
            onVerify = onVerifyAccount,
            onSave = { u, p ->
                onAddOrUpdateAccount(u, p)
            }
        )
    }

    if (showAboutDialog) {
        AboutDialog(
            versionName = "2.0.0",
            onDismiss = { showAboutDialog = false }
        )
    }
}

@Composable
private fun SettingsCard(
    thresholdMB: Int,
    isAutoStart: Boolean,
    onThresholdChange: (Int) -> Unit,
    onAutoStartChange: (Boolean) -> Unit
) {
    var sliderPos by remember(thresholdMB) { mutableFloatStateOf(thresholdMB.toFloat()) }

    Box(
        modifier = Modifier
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
                    text = "Auto-switch below",
                    fontSize = 14.sp,
                    fontWeight = FontWeight.Medium,
                    color = TextColor
                )
                Text(
                    text = "${sliderPos.roundToInt()} MB",
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = AccentColor
                )
            }

            Spacer(modifier = Modifier.height(6.dp))

            Slider(
                value = sliderPos,
                onValueChange = { sliderPos = it },
                onValueChangeFinished = {
                    val stepVal = ((sliderPos / 50).roundToInt() * 50).coerceIn(50, 3000)
                    onThresholdChange(stepVal)
                },
                valueRange = 50f..3000f,
                steps = 58,
                colors = SliderDefaults.colors(
                    thumbColor = TextColor,
                    activeTrackColor = AccentColor,
                    inactiveTrackColor = TrackColor
                )
            )

            Text(
                text = "Switches early enough to cover 45 s of download at current speed.",
                fontSize = 12.sp,
                color = TextMutedColor
            )

            Spacer(modifier = Modifier.height(16.dp))
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(1.dp)
                    .background(BorderColor)
            )
            Spacer(modifier = Modifier.height(12.dp))

            if (android.os.Build.VERSION.SDK_INT < 35) Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = "Start automatically on boot",
                    fontSize = 13.sp,
                    color = TextColor
                )
                Switch(
                    checked = isAutoStart,
                    onCheckedChange = onAutoStartChange,
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = TextColor,
                        checkedTrackColor = AccentColor,
                        uncheckedThumbColor = TextMutedColor,
                        uncheckedTrackColor = TrackColor
                    )
                )
            }
        }
    }
}
