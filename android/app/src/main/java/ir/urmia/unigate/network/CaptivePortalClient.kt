package ir.urmia.unigate.network

import ir.urmia.unigate.model.Account
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.FormBody
import okhttp3.OkHttpClient
import okhttp3.Request
import java.net.Proxy
import java.net.URLEncoder
import java.util.concurrent.TimeUnit

class CaptivePortalClient {

    private val client: OkHttpClient by lazy {
        OkHttpClient.Builder()
            .proxy(Proxy.NO_PROXY)
            .connectTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .readTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .writeTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .followRedirects(false)
            .callTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .build()
    }

    private fun currentTimeMs(): Long = System.currentTimeMillis()

    suspend fun login(account: Account): Pair<Boolean, String?> = withContext(Dispatchers.IO) {
        try {
            val body = FormBody.Builder()
                .add("mode", "191")
                .add("username", account.user)
                .add("password", account.pass)
                .add("a", currentTimeMs().toString())
                .add("producttype", "0")
                .build()

            val request = Request.Builder()
                .url(GatewayEndpoints.CAPTIVE_BASE_URL + GatewayEndpoints.CAPTIVE_LOGIN_PATH)
                .header("User-Agent", "Mozilla/5.0 (Android; Mobile; rv:120.0)")
                .post(body)
                .build()

            client.newCall(request).execute().use { response ->
                check(response.isSuccessful)
                val xml = response.body?.string().orEmpty()
                val status = QuotaParser.extractXmlTag(xml, "status")
                val message = QuotaParser.extractXmlTag(xml, "message")

                if (status == "LIVE") {
                    account.status = "connected"
                    Pair(true, null)
                } else {
                    account.status = if (status.isEmpty()) "Invalid gateway reply" else "Login rejected"
                    Pair(false, account.status)
                }
            }
        } catch (e: Exception) {
            Pair(false, when (e) {
                is java.io.InterruptedIOException -> "Gateway timed out"
                is javax.net.ssl.SSLException -> "TLS check failed"
                else -> "Gateway unavailable"
            })
        }
    }

    suspend fun sendHeartbeat(account: Account): String? = withContext(Dispatchers.IO) {
        try {
            val encodedUser = URLEncoder.encode(account.user.lowercase(), "UTF-8")
            val url = "${GatewayEndpoints.CAPTIVE_BASE_URL}${GatewayEndpoints.CAPTIVE_HEARTBEAT_PATH}?mode=192&username=$encodedUser&a=${currentTimeMs()}&producttype=0"

            val request = Request.Builder()
                .url(url)
                .header("User-Agent", "Mozilla/5.0 (Android; Mobile; rv:120.0)")
                .get()
                .build()

            client.newCall(request).execute().use { response ->
                check(response.isSuccessful)
                val xml = response.body?.string().orEmpty()
                QuotaParser.extractXmlTag(xml, "ack")
            }
        } catch (e: Exception) {
            null
        }
    }

    suspend fun logout(account: Account): Boolean = withContext(Dispatchers.IO) {
        try {
            val body = FormBody.Builder()
                .add("mode", "193")
                .add("username", account.user)
                .add("a", currentTimeMs().toString())
                .add("producttype", "0")
                .build()

            val request = Request.Builder()
                .url(GatewayEndpoints.CAPTIVE_BASE_URL + GatewayEndpoints.CAPTIVE_LOGOUT_PATH)
                .header("User-Agent", "Mozilla/5.0 (Android; Mobile; rv:120.0)")
                .post(body)
                .build()

            client.newCall(request).execute().use {
                account.status = ""
                it.isSuccessful && QuotaParser.extractXmlTag(it.body?.string().orEmpty(), "status") == "LOGIN"
            }
        } catch (_: Exception) {
            false
        }
    }
}
