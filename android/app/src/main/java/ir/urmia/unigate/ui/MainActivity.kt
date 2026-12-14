package ir.urmia.unigate.ui

import android.Manifest
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import android.os.IBinder
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.core.content.ContextCompat
import ir.urmia.unigate.model.Account
import ir.urmia.unigate.model.ConnectionState
import ir.urmia.unigate.service.UniGateService
import ir.urmia.unigate.storage.EncryptedAccountRepository
import ir.urmia.unigate.ui.theme.UniGateTheme

class MainActivity : ComponentActivity() {

    private var unigateService by mutableStateOf<UniGateService?>(null)
    private var isBound by mutableStateOf(false)
    private lateinit var repo: EncryptedAccountRepository

    private val requestNotificationPermission =
        registerForActivityResult(ActivityResultContracts.RequestPermission()) { _ -> }

    private val serviceConnection = object : ServiceConnection {
        override fun onServiceConnected(name: ComponentName?, service: IBinder?) {
            val binder = service as? UniGateService.LocalBinder
            unigateService = binder?.service
            isBound = true
        }

        override fun onServiceDisconnected(name: ComponentName?) {
            unigateService = null
            isBound = false
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        repo = EncryptedAccountRepository(this)

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            if (ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
                requestNotificationPermission.launch(Manifest.permission.POST_NOTIFICATIONS)
            }
        }

        UniGateService.start(this)

        setContent {
            UniGateTheme {
                val service = unigateService
                val connState = service?.connectionState?.collectAsState()?.value ?: ConnectionState.Offline
                val accounts = service?.accounts?.collectAsState()?.value ?: emptyList()
                val events = service?.events?.collectAsState()?.value ?: emptyList()
                val thresholdMB = service?.thresholdMB?.collectAsState()?.value ?: repo.thresholdMB

                var isAutoStart by remember { mutableStateOf(repo.isAutoStartEnabled) }

                MainScreen(
                    connectionState = connState,
                    operation = if (service == null) "Starting…" else service.operation.collectAsState().value,
                    accounts = accounts,
                    events = events,
                    thresholdMB = thresholdMB,
                    isAutoStart = isAutoStart,
                    onSmartConnect = { service?.smartConnect() },
                    onDisconnect = { service?.disconnect() },
                    onManualConnect = { service?.connect(it.user) },
                    onRefreshAll = { service?.refreshAll() },
                    onAddOrUpdateAccount = { user, pass ->
                        service?.addOrUpdateAccount(user, pass)
                    },
                    onRemoveAccount = { acc ->
                        service?.removeAccount(acc)
                    },
                    onVerifyAccount = { user, pass ->
                        service?.verifyAccountCredentials(user, pass) ?: Pair(false, "Service not connected")
                    },
                    onThresholdChange = { value ->
                        service?.setThreshold(value)
                    },
                    onAutoStartChange = { enabled ->
                        isAutoStart = enabled
                        repo.isAutoStartEnabled = enabled
                    }
                )
            }
        }
    }

    override fun onStart() {
        super.onStart()
        val intent = Intent(this, UniGateService::class.java)
        bindService(intent, serviceConnection, Context.BIND_AUTO_CREATE)
    }

    override fun onStop() {
        super.onStop()
        if (isBound) {
            unbindService(serviceConnection)
            isBound = false
        }
    }
}
