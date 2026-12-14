package ir.urmia.unigate.storage

import android.content.Context
import android.content.SharedPreferences
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import ir.urmia.unigate.model.Account

class EncryptedAccountRepository(context: Context) {

    private val prefs: SharedPreferences? = try {
        val masterKey = MasterKey.Builder(context)
            .setKeyScheme(MasterKey.KeyScheme.AES256_GCM)
            .build()

        EncryptedSharedPreferences.create(
            context,
            "unigate_secure_prefs",
            masterKey,
            EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
            EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
        )
    } catch (_: Exception) {
        null
    }

    val available get() = prefs != null

    init {
        if (prefs != null) {
            val legacy = context.getSharedPreferences("unigate_prefs_fallback", Context.MODE_PRIVATE)
            val previous = legacy.getString(KEY_ACCOUNTS, null)
            if (previous != null && !prefs.contains(KEY_ACCOUNTS)) {
                if (prefs.edit().putString(KEY_ACCOUNTS, previous).commit()) {
                    legacy.edit().remove(KEY_ACCOUNTS).apply()
                }
            }
        }
    }

    companion object {
        private const val KEY_ACCOUNTS = "key_accounts"
        private const val KEY_THRESHOLD = "key_threshold"
        private const val KEY_AUTO_START = "key_auto_start"
    }

    var thresholdMB: Int
        get() = prefs?.getInt(KEY_THRESHOLD, 300) ?: 300
        set(value) { prefs?.edit()?.putInt(KEY_THRESHOLD, value.coerceIn(50, 3000))?.apply() }

    var isAutoStartEnabled: Boolean
        get() = prefs?.getBoolean(KEY_AUTO_START, false) ?: false
        set(value) { prefs?.edit()?.putBoolean(KEY_AUTO_START, value)?.apply() }

    fun loadAccounts(): MutableList<Account> {
        val raw = prefs?.getString(KEY_ACCOUNTS, null) ?: return mutableListOf()
        val list = mutableListOf<Account>()

        for (line in raw.split("\n")) {
            val trimmed = line.trimEnd('\r')
            if (trimmed.isEmpty()) continue
            val parts = trimmed.split("\t", limit = 2)
            if (parts.size >= 2) {
                val user = parts[0].trim()
                val pass = parts[1]
                if (user.isNotEmpty()) {
                    list.add(Account(user = user, pass = pass))
                }
            }
        }
        return list
    }

    fun saveAccounts(accounts: List<Account>) {
        val sb = StringBuilder()
        for (a in accounts) {
            if (a.user.isNotBlank()) {
                if (sb.isNotEmpty()) sb.append("\n")
                sb.append(a.user).append("\t").append(a.pass)
            }
        }
        prefs?.edit()?.putString(KEY_ACCOUNTS, sb.toString())?.apply()
    }
}
