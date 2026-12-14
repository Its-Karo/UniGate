package ir.urmia.unigate.service

import kotlinx.coroutines.MainScope
import kotlinx.coroutines.cancel
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
import android.os.Build
import android.os.IBinder
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import androidx.annotation.RequiresApi
import ir.urmia.unigate.model.ConnectionState

@RequiresApi(Build.VERSION_CODES.N)
class UniGateQuickTileService : TileService() {

    private val scope = MainScope()
    private var observer: Job? = null
    private var boundService: UniGateService? = null
    private var isBound = false

    private val connection = object : ServiceConnection {
        override fun onServiceConnected(name: ComponentName?, service: IBinder?) {
            val binder = service as? UniGateService.LocalBinder
            boundService = binder?.service
            observer?.cancel()
            observer = scope.launch {
                boundService?.connectionState?.collect { updateTileState() }
            }
        }

        override fun onServiceDisconnected(name: ComponentName?) {
            boundService = null
            isBound = false
            updateTileState()
        }
    }

    override fun onStartListening() {
        super.onStartListening()
        val intent = Intent(this, UniGateService::class.java)
        isBound = bindService(intent, connection, Context.BIND_AUTO_CREATE)
        updateTileState()
    }

    override fun onStopListening() {
        super.onStopListening()
        observer?.cancel()
        boundService = null
        if (isBound) {
            unbindService(connection)
            isBound = false
        }
    }

    override fun onDestroy() {
        scope.cancel()
        super.onDestroy()
    }

    override fun onClick() {
        super.onClick()
        val connected = boundService?.connectionState?.value is ConnectionState.Connected
        val intent = Intent(this, UniGateService::class.java).apply {
            action = if (connected) UniGateService.ACTION_DISCONNECT else UniGateService.ACTION_SMART_CONNECT
        }
        startForegroundService(intent)
        updateTileState()
    }

    private fun updateTileState() {
        val tile = qsTile ?: return
        val state = boundService?.connectionState?.value

        if (state is ConnectionState.Connected) {
            val cur = state.account
            tile.state = Tile.STATE_ACTIVE
            tile.label = cur.user
            tile.contentDescription = "UniGate connected: ${cur.user}"
        } else {
            tile.state = Tile.STATE_INACTIVE
            tile.label = "UniGate"
            tile.contentDescription = "UniGate disconnected"
        }
        tile.updateTile()
    }
}
