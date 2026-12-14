package ir.urmia.unigate.ui.dialogs

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material3.BasicAlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.urmia.unigate.ui.theme.AccentColor
import ir.urmia.unigate.ui.theme.AmberColor
import ir.urmia.unigate.ui.theme.CardColor
import ir.urmia.unigate.ui.theme.FieldColor
import ir.urmia.unigate.ui.theme.GhostColor
import ir.urmia.unigate.ui.theme.GhostLineColor
import ir.urmia.unigate.ui.theme.InkColor
import ir.urmia.unigate.ui.theme.RedColor
import ir.urmia.unigate.ui.theme.TextColor
import ir.urmia.unigate.ui.theme.TextMutedColor
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AddAccountDialog(
    initialUsername: String? = null,
    onDismiss: () -> Unit,
    onVerify: suspend (String, String) -> Pair<Boolean, String>,
    onSave: (String, String) -> Unit
) {
    var username by remember { mutableStateOf(initialUsername.orEmpty()) }
    var password by remember { mutableStateOf("") }
    var passwordVisible by remember { mutableStateOf(false) }

    var isBusy by remember { mutableStateOf(false) }
    var statusText by remember { mutableStateOf("") }
    var statusColor by remember { mutableStateOf(TextMutedColor) }
    var verified by remember { mutableStateOf(false) }
    var saveAnyway by remember { mutableStateOf(false) }

    val scope = rememberCoroutineScope()

    BasicAlertDialog(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(16.dp))
                .background(CardColor)
                .padding(22.dp)
        ) {
            Text(
                text = if (initialUsername == null) "Add account" else "Update account",
                fontSize = 18.sp,
                fontWeight = FontWeight.SemiBold,
                color = TextColor
            )

            Spacer(modifier = Modifier.height(6.dp))

            Text(
                text = "Your university Wi-Fi login. UniGate checks it with the gateway and reads the quota before saving.",
                fontSize = 12.sp,
                color = TextMutedColor
            )

            Spacer(modifier = Modifier.height(16.dp))

            Text(text = "Username", fontSize = 12.sp, color = TextColor, fontWeight = FontWeight.Medium)
            Spacer(modifier = Modifier.height(4.dp))
            OutlinedTextField(
                enabled = !isBusy,
                value = username,
                onValueChange = {
                    username = it
                    verified = false
                    saveAnyway = false
                    statusText = ""
                },
                modifier = Modifier.fillMaxWidth(),
                singleLine = true,
                colors = OutlinedTextFieldDefaults.colors(
                    focusedContainerColor = FieldColor,
                    unfocusedContainerColor = FieldColor,
                    focusedBorderColor = AccentColor,
                    unfocusedBorderColor = GhostLineColor,
                    focusedTextColor = TextColor,
                    unfocusedTextColor = TextColor
                )
            )

            Spacer(modifier = Modifier.height(12.dp))

            Text(text = "Password", fontSize = 12.sp, color = TextColor, fontWeight = FontWeight.Medium)
            Spacer(modifier = Modifier.height(4.dp))
            OutlinedTextField(
                enabled = !isBusy,
                value = password,
                onValueChange = {
                    password = it
                    verified = false
                    saveAnyway = false
                    statusText = ""
                },
                modifier = Modifier.fillMaxWidth(),
                singleLine = true,
                visualTransformation = if (passwordVisible) VisualTransformation.None else PasswordVisualTransformation(),
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
                trailingIcon = {
                    IconButton(onClick = { passwordVisible = !passwordVisible }) {
                        Icon(
                            imageVector = if (passwordVisible) Icons.Filled.VisibilityOff else Icons.Filled.Visibility,
                            contentDescription = if (passwordVisible) "Hide password" else "Show password",
                            tint = TextMutedColor
                        )
                    }
                },
                colors = OutlinedTextFieldDefaults.colors(
                    focusedContainerColor = FieldColor,
                    unfocusedContainerColor = FieldColor,
                    focusedBorderColor = AccentColor,
                    unfocusedBorderColor = GhostLineColor,
                    focusedTextColor = TextColor,
                    unfocusedTextColor = TextColor
                )
            )

            Spacer(modifier = Modifier.height(10.dp))

            if (statusText.isNotEmpty() || isBusy) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    if (isBusy) {
                        CircularProgressIndicator(
                            modifier = Modifier.size(16.dp),
                            color = AccentColor,
                            strokeWidth = 2.dp
                        )
                        Spacer(modifier = Modifier.width(8.dp))
                    }
                    Text(text = statusText, fontSize = 12.sp, color = statusColor)
                }
                Spacer(modifier = Modifier.height(10.dp))
            }

            Text(
                text = "Encrypted with Android Keystore / AES-256-GCM. Stored securely on this device.",
                fontSize = 11.sp,
                color = TextMutedColor
            )

            Spacer(modifier = Modifier.height(20.dp))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.End
            ) {
                OutlinedButton(
                    onClick = onDismiss,
                    shape = RoundedCornerShape(10.dp),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = GhostColor,
                        contentColor = TextColor
                    )
                ) {
                    Text(text = "Cancel")
                }

                Spacer(modifier = Modifier.width(10.dp))

                Button(
                    onClick = {
                        val u = username.trim()
                        val p = password
                        if (u.isEmpty() || p.isEmpty()) {
                            statusText = "Enter both username and password."
                            statusColor = RedColor
                            return@Button
                        }

                        if (verified || saveAnyway) {
                            onSave(u, p)
                            onDismiss()
                            return@Button
                        }

                        isBusy = true
                        statusText = "Checking credentials on gateway…"
                        statusColor = TextMutedColor

                        scope.launch {
                            val (ok, info) = onVerify(u, p)
                            isBusy = false
                            if (ok) {
                                verified = true
                                statusText = "✓ Login works · $info"
                                statusColor = AccentColor
                                onSave(u, p)
                                onDismiss()
                            } else if (info.contains("login rejected", ignoreCase = true)) {
                                statusText = "Login rejected. Check your username and password."
                                statusColor = RedColor
                            } else {
                                saveAnyway = true
                                statusText = "Couldn't verify ($info). Are you on the university Wi-Fi?"
                                statusColor = AmberColor
                            }
                        }
                    },
                    shape = RoundedCornerShape(10.dp),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = AccentColor,
                        contentColor = InkColor
                    ),
                    enabled = !isBusy
                ) {
                    val btnLabel = when {
                        isBusy -> "Checking…"
                        verified -> "Done"
                        saveAnyway -> "Save anyway"
                        else -> "Check and save"
                    }
                    Text(text = btnLabel, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}
