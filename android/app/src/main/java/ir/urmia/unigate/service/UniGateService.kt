package ir.urmia.unigate.service

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.os.Binder
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationCompat
import ir.urmia.unigate.R
import ir.urmia.unigate.model.Account
import ir.urmia.unigate.model.ConnectionState
import ir.urmia.unigate.model.LogEvent
import ir.urmia.unigate.network.CaptivePortalClient
import ir.urmia.unigate.network.GatewayEndpoints
import ir.urmia.unigate.network.QuotaParser
import ir.urmia.unigate.network.UserPortalClient
import ir.urmia.unigate.storage.EncryptedAccountRepository
import ir.urmia.unigate.ui.MainActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.util.concurrent.TimeUnit

class UniGateService : Service() {

    inner class LocalBinder : Binder() {
        val service: UniGateService get() = this@UniGateService
    }

    private val binder = LocalBinder()
    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val actionMutex = Mutex()

    private lateinit var repo: EncryptedAccountRepository
    private val captiveClient = CaptivePortalClient()
    private val portals = mutableMapOf<String, UserPortalClient>()
    private val saved = mutableListOf<Account>()
    private val _operation = MutableStateFlow<String?>(null)
    val operation = _operation.asStateFlow()

    private suspend fun refresh(account: Account): Boolean {
        val portal = portals.getOrPut(account.user) { UserPortalClient() }
        val ok = portal.fetchQuota(account) { addLog(it) }
        publish()
        return ok
    }

    private fun publish() {
        _accounts.value = saved.map { it.copy() }
        val state = _connectionState.value
        if (state is ConnectionState.Connected) {
            activeAccount?.let { _connectionState.value = state.copy(account = it.copy(), manual = manual) }
        }
    }

    private fun runAction(label: String, action: suspend () -> Unit) {
        if (!_operation.compareAndSet(null, label)) return
        serviceScope.launch {
            actionMutex.withLock {
                try {
                    updateNotification()
                    action()
                } catch (e: kotlinx.coroutines.CancellationException) {
                    throw e
                } catch (e: Exception) {
                    addLog("Operation failed. Please retry.")
                } finally {
                    publish()
                    _operation.value = null
                    updateNotification()
                }
            }
        }
    }
    private lateinit var networkMonitor: NetworkStateMonitor

    private val _accounts = MutableStateFlow<List<Account>>(emptyList())
    val accounts = _accounts.asStateFlow()

    private val _connectionState = MutableStateFlow<ConnectionState>(ConnectionState.Offline)
    val connectionState = _connectionState.asStateFlow()

    private val _events = MutableStateFlow<List<LogEvent>>(emptyList())
    val events = _events.asStateFlow()

    private val _thresholdMB = MutableStateFlow(300)
    val thresholdMB = _thresholdMB.asStateFlow()

    private var manual = false
    private var lowWarning = false
    private var activeAccount: Account? = null
    private var lastHeartbeatTime = 0L
    private var loopJob: Job? = null

    companion object {
        const val CHANNEL_ID = "unigate_status_channel"
        const val NOTIFICATION_ID = 1001

        const val ACTION_START = "ir.urmia.unigate.ACTION_START"
        const val ACTION_SMART_CONNECT = "ir.urmia.unigate.ACTION_SMART_CONNECT"
        const val ACTION_DISCONNECT = "ir.urmia.unigate.ACTION_DISCONNECT"
        const val ACTION_REFRESH_ALL = "ir.urmia.unigate.ACTION_REFRESH_ALL"

        fun start(context: Context) {
            val intent = Intent(context, UniGateService::class.java).apply {
                action = ACTION_START
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                context.startForegroundService(intent)
            } else {
                context.startService(intent)
            }
        }
    }

    override fun onCreate() {
        super.onCreate()
        repo = EncryptedAccountRepository(this)
        _thresholdMB.value = repo.thresholdMB
        saved.addAll(repo.loadAccounts())
        publish()
        if (!repo.available) addLog("Secure storage unavailable · Accounts are temporary")

        createNotificationChannel()
        startForeground(NOTIFICATION_ID, buildNotification("UniGate Ready", "Offline"))

        networkMonitor = NetworkStateMonitor(this) {
            serviceScope.launch {
                actionMutex.withLock {
                    activeAccount?.let { checkSession(it) }
                }
            }
        }
        networkMonitor.start()

        startPeriodicLoop()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_SMART_CONNECT -> smartConnect()
            ACTION_DISCONNECT -> disconnect()
            ACTION_REFRESH_ALL -> refreshAll()
            ACTION_START -> {
                if (startId == 1 && _accounts.value.isNotEmpty()) {
                    smartConnect()
                }
            }
        }
        return START_STICKY
    }

    override fun onBind(intent: Intent?): IBinder = binder

    override fun onTimeout(startId: Int, fgsType: Int) {
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    override fun onDestroy() {
        super.onDestroy()
        loopJob?.cancel()
        serviceScope.cancel()
        networkMonitor.stop()
    }

    fun setThreshold(value: Int) {
        _thresholdMB.value = value
        repo.thresholdMB = value
    }

    fun addOrUpdateAccount(user: String, pass: String) {
        runAction("Checking quota…") {
            val current = saved.find { it.user.equals(user, true) }
            val account = Account(current?.user ?: user, pass)
            if (current != null) {
                saved.remove(current)
                if (activeAccount === current) activeAccount = account
            }
            saved.add(account)
            portals.remove(account.user)
            repo.saveAccounts(saved)
            refresh(account)
        }
    }

    fun removeAccount(account: Account) {
        runAction("Removing account…") {
            if (activeAccount?.user == account.user) return@runAction
            saved.removeAll { it.user == account.user }
            portals.remove(account.user)
            repo.saveAccounts(saved)
        }
    }

    suspend fun verifyAccountCredentials(user: String, pass: String): Pair<Boolean, String> {
        val testAcc = Account(user = user, pass = pass)
        val ok = UserPortalClient().fetchQuota(testAcc) { log -> addLog(log) }
        val info = if (ok) {
            "${QuotaParser.formatSize(testAcc.remainingMB)} left of ${QuotaParser.formatSize(testAcc.quotaMB)}"
        } else {
            testAcc.status.ifEmpty { "Authentication failed" }
        }
        return Pair(ok, info)
    }

    fun connect(user: String) {
        runAction("Connecting…") {
            saved.find { it.user == user }?.let { performSwitch(it, "manual") }
        }
    }

    fun smartConnect() {
        runAction("Finding account…") {
            manual = false
            activeAccount?.let { refresh(it) }
            val best = findBestAccount(null)
            if (best == null) {
                val issue = if (saved.any { it.quotaError }) "Quota check failed" else "No eligible account"
                if (activeAccount == null) _connectionState.value = ConnectionState.Error(issue)
                addLog(issue)
            } else if (best === activeAccount) {
                addLog("Best account already active")
            } else {
                performSwitch(best, "smart connect")
            }
        }
    }

    fun disconnect() {
        runAction("Disconnecting…") {
            val cur = activeAccount ?: return@runAction
            manual = false
            val confirmed = captiveClient.logout(cur)
            activeAccount = null
            _connectionState.value = if (confirmed) ConnectionState.Offline else ConnectionState.Error("Logout unconfirmed")
            addLog(if (confirmed) "Disconnected" else "Logout unconfirmed")
        }
    }

    fun refreshAll() {
        runAction("Refreshing quotas…") {
            val failed = saved.count { !refresh(it) }
            addLog(if (failed == 0) "Quotas updated" else "Quota unavailable for $failed account(s)")
        }
    }

    private suspend fun checkSession(account: Account) {
        lastHeartbeatTime = System.currentTimeMillis()
        val ack = captiveClient.sendHeartbeat(account)
        if (ack == "ack") return
        activeAccount = null
        addLog(if (ack == "nack" || ack == "login_again") "Session expired" else "Gateway unavailable")
        if (!performSwitch(account, "reconnect") && !manual && account.status == "Login rejected") {
            switchBestAccount(account, "session expired")
        }
    }

    private suspend fun performSwitch(to: Account, reason: String): Boolean {
        val from = activeAccount

        _connectionState.value = ConnectionState.Connecting(to.user)
        updateNotification()

        if (from != null && from != to && !captiveClient.logout(from)) {
            _connectionState.value = ConnectionState.Error("Logout unconfirmed")
            addLog("Switch stopped · Logout unconfirmed")
            activeAccount = null
            updateNotification()
            return false
        }

        val (success, msg) = captiveClient.login(to)
        if (success) {
            if (reason != "reconnect") manual = reason == "manual"
            lowWarning = false
            activeAccount = to
            lastHeartbeatTime = System.currentTimeMillis()
            to.failedUntil = 0L
            to.checkedAt = 0L
            to.rateMBps = from?.rateMBps ?: 0.0

            _connectionState.value = ConnectionState.Connected(to.copy(), manual)
            val actionName = if (from != null && from != to) "Switched to" else "Connected"
            addLog("$actionName: ${to.user}")

            updateNotification()
            publish()
            return true
        }

        if (msg == "Login rejected") {
            to.failedUntil = System.currentTimeMillis() + TimeUnit.MINUTES.toMillis(GatewayEndpoints.FAILED_COOLDOWN_MIN.toLong())
        }
        to.status = msg ?: "gateway unreachable"
        addLog("Login ${to.user} failed: ${to.status}")

        if (from != null && from != to) {
            val (relogOk, _) = captiveClient.login(from)
            if (relogOk) {
                activeAccount = from
                _connectionState.value = ConnectionState.Connected(from.copy(), manual)
                addLog("Switch failed · Restored ${from.user}")
            } else {
                activeAccount = null
                _connectionState.value = ConnectionState.Error(to.status)
            }
        } else {
            activeAccount = null
            _connectionState.value = ConnectionState.Error(to.status)
        }

        updateNotification()
        publish()
        return false
    }

    private suspend fun findBestAccount(exclude: Account?): Account? {
        val now = System.currentTimeMillis()
        val candidates = saved
            .filter { it != exclude && it.failedUntil < now }

        for (acc in candidates) {
            if (acc.quotaError || acc.remainingMB < 0 || now - acc.checkedAt > TimeUnit.MINUTES.toMillis(GatewayEndpoints.OTHER_CHECK_INTERVAL_MIN * 2L)) {
                refresh(acc)
            }
        }

        return candidates
            .filter { !it.quotaError && it.remainingMB > _thresholdMB.value * 1.5 }
            .maxByOrNull { it.remainingMB }
    }

    private suspend fun switchBestAccount(from: Account, reason: String): Boolean {
        for (i in 0 until 10) {
            val target = findBestAccount(from) ?: return false
            if (performSwitch(target, reason)) return true
            if (target.failedUntil <= System.currentTimeMillis()) return false
        }
        return false
    }

    private fun startPeriodicLoop() {
        loopJob = serviceScope.launch {
            while (isActive) {
                try {
                    actionMutex.withLock { periodicStep() }
                } catch (e: Exception) {
                    addLog("Periodic error: ${e.message}")
                }
                delay(3000)
            }
        }
    }

    private suspend fun periodicStep() {
        val now = System.currentTimeMillis()
        var cur = activeAccount

        if (cur != null) {
            if (now - cur.checkedAt >= TimeUnit.SECONDS.toMillis(GatewayEndpoints.ACTIVE_CHECK_INTERVAL_SEC.toLong())) {
                val stale = cur.quotaError
                if (refresh(cur)) checkLowQuota(cur)
                if (cur.quotaError != stale) addLog(if (cur.quotaError) "Quota unavailable" else "Quota restored")
                updateNotification()
            }

            cur = activeAccount
            if (cur != null && now - lastHeartbeatTime >= TimeUnit.SECONDS.toMillis(GatewayEndpoints.HEARTBEAT_INTERVAL_SEC.toLong())) {
                checkSession(cur)
            }
        }

        val inactive = saved.firstOrNull {
            it != activeAccount && now - it.checkedAt >= TimeUnit.MINUTES.toMillis(GatewayEndpoints.OTHER_CHECK_INTERVAL_MIN.toLong())
        }
        if (inactive != null) {
            refresh(inactive)
            publish()
        }
    }

    private suspend fun checkLowQuota(cur: Account) {
        if (cur.remainingMB.isInfinite()) return
        val margin = _thresholdMB.value + cur.rateMBps * GatewayEndpoints.SAFETY_MARGIN_SEC
        if (cur.remainingMB > margin) {
            lowWarning = false
            return
        }
        if (manual) {
            if (!lowWarning) addLog("Low quota · Manual mode")
            lowWarning = true
            updateNotification()
            return
        }

        if (!switchBestAccount(cur, "quota low (${QuotaParser.formatSize(cur.remainingMB)} left)")) {
            if (!lowWarning) addLog("Low quota · No backup ready")
            lowWarning = true
        }
    }

    private fun addLog(message: String) {
        val list = _events.value.toMutableList()
        list.add(0, LogEvent(message = message))
        if (list.size > 20) list.removeAt(list.size - 1)
        _events.value = list
    }

    private fun createNotificationChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val channel = NotificationChannel(
                CHANNEL_ID,
                getString(R.string.channel_name),
                NotificationManager.IMPORTANCE_LOW
            ).apply {
                description = getString(R.string.channel_description)
                setShowBadge(false)
            }
            val nm = getSystemService(NotificationManager::class.java)
            nm.createNotificationChannel(channel)
        }
    }

    private fun buildNotification(title: String, content: String): Notification {
        val openAppIntent = Intent(this, MainActivity::class.java)
        val openPending = PendingIntent.getActivity(
            this, 0, openAppIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val connectIntent = Intent(this, UniGateService::class.java).apply { action = ACTION_SMART_CONNECT }
        val connectPending = PendingIntent.getService(
            this, 1, connectIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val disconnectIntent = Intent(this, UniGateService::class.java).apply { action = ACTION_DISCONNECT }
        val disconnectPending = PendingIntent.getService(
            this, 2, disconnectIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val builder = NotificationCompat.Builder(this, CHANNEL_ID)
            .setContentTitle(title)
            .setContentText(content)
            .setSmallIcon(R.drawable.ic_notification)
            .setContentIntent(openPending)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setShowWhen(false)
            .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
            .setPriority(NotificationCompat.PRIORITY_LOW)

        if (_operation.value != null || _connectionState.value is ConnectionState.Connecting) return builder.build()
        if (activeAccount != null) {
            builder.addAction(R.drawable.ic_tile, getString(R.string.action_disconnect), disconnectPending)
        } else {
            builder.addAction(R.drawable.ic_tile, getString(R.string.action_smart_connect), connectPending)
        }

        return builder.build()
    }

    private fun updateNotification() {
        val cur = activeAccount
        val state = _connectionState.value
        val (title, content) = when {
            _operation.value != null -> Pair("UniGate", _operation.value.orEmpty())
            state is ConnectionState.Connecting -> Pair("UniGate", "Connecting…")
            state is ConnectionState.Error -> Pair("UniGate", state.message)
            cur?.quotaError == true -> Pair("Connected", "Quota unavailable")
            cur != null -> {
                val quotaStr = QuotaParser.formatSize(cur.remainingMB)
                val speedStr = if (cur.rateMBps > 0.05) " · ${String.format("%.1f", cur.rateMBps)} MB/s" else ""
                val label = if (lowWarning) "Low quota" else if (manual) "Manual" else "Connected"
                Pair("UniGate · $label", "$quotaStr remaining$speedStr")
            }
            else -> Pair("UniGate", "Disconnected")
        }

        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        nm.notify(NOTIFICATION_ID, buildNotification(title, content))
    }
}
