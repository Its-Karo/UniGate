package ir.urmia.unigate.service

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import ir.urmia.unigate.storage.EncryptedAccountRepository

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (android.os.Build.VERSION.SDK_INT < 35 && intent.action == Intent.ACTION_BOOT_COMPLETED) {
            val repo = EncryptedAccountRepository(context)
            if (repo.isAutoStartEnabled && repo.loadAccounts().isNotEmpty()) {
                UniGateService.start(context)
            }
        }
    }
}
