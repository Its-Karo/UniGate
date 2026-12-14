package ir.urmia.unigate.network

import ir.urmia.unigate.model.Account
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.Cookie
import okhttp3.CookieJar
import okhttp3.FormBody
import okhttp3.HttpUrl
import okhttp3.OkHttpClient
import okhttp3.Request
import java.net.Proxy
import java.util.concurrent.TimeUnit
import java.util.regex.Pattern

class UserPortalClient {

    private class MemoryCookieJar : CookieJar {
        private val cookieStore = mutableListOf<Cookie>()

        @Synchronized
        override fun saveFromResponse(url: HttpUrl, cookies: List<Cookie>) {
            cookieStore.removeAll { existing ->
                cookies.any { it.name == existing.name && it.domain == existing.domain }
            }
            cookieStore.addAll(cookies)
        }

        @Synchronized
        override fun loadForRequest(url: HttpUrl): List<Cookie> {
            val now = System.currentTimeMillis()
            cookieStore.removeAll { it.expiresAt < now }
            return cookieStore.filter { it.matches(url) }
        }

        @Synchronized
        fun clear() {
            cookieStore.clear()
        }
    }

    private val cookieJar = MemoryCookieJar()

    private val client: OkHttpClient by lazy {
        OkHttpClient.Builder()
            .proxy(Proxy.NO_PROXY)
            .cookieJar(cookieJar)
            .connectTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .readTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .writeTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .followRedirects(false)
            .callTimeout(GatewayEndpoints.HTTP_TIMEOUT_MS, TimeUnit.MILLISECONDS)
            .build()
    }

    private val tokenPattern = Pattern.compile("c\\\$rFt0k3n\\s*=\\s*'([^']+)'")
    private val statusPattern = Pattern.compile("\"status\"\\s*:\\s*\"?(-?\\d+)")

    private fun currentTimeMs(): Long = System.currentTimeMillis()

    suspend fun fetchQuota(
        account: Account,
        onLog: ((String) -> Unit)? = null
    ): Boolean = withContext(Dispatchers.IO) {
        account.quotaError = true
        account.checkedAt = System.currentTimeMillis()

        try {
            val statusUrl = "${GatewayEndpoints.USER_PORTAL_BASE_URL}${GatewayEndpoints.USER_PORTAL_STATUS_PATH}?popup=0&t=${currentTimeMs()}"
            val indexUrl = GatewayEndpoints.USER_PORTAL_BASE_URL + GatewayEndpoints.USER_PORTAL_INDEX_PATH

            if (!account.token.isNullOrEmpty()) {
                val req = Request.Builder()
                    .url(statusUrl)
                    .header("User-Agent", "Mozilla/5.0 (Android; Mobile; rv:120.0)")
                    .header("Referer", indexUrl)
                    .header("X-Requested-With", "XMLHttpRequest")
                    .header("X-CSRF-Token", account.token!!)
                    .get()
                    .build()

                client.newCall(req).execute().use { response ->
                    if (response.isSuccessful) {
                        val html = response.body?.string().orEmpty()
                        if (applyQuotaHtml(account, html)) {
                            return@withContext true
                        }
                    }
                }
            }

            cookieJar.clear()
            account.resetSession()

            val jsonPayload = org.json.JSONObject()
                .put("username", account.user)
                .put("password", account.pass)
                .put("languageid", "1")
                .toString()

            val authBody = FormBody.Builder()
                .add("mode", "451")
                .add("json", jsonPayload)
                .add("__RequestType", "ajax")
                .add("t", currentTimeMs().toString())
                .build()

            val authReq = Request.Builder()
                .url(GatewayEndpoints.USER_PORTAL_BASE_URL + GatewayEndpoints.USER_PORTAL_CONTROLLER)
                .header("User-Agent", "Mozilla/5.0 (Android; Mobile; rv:120.0)")
                .header("X-Requested-With", "XMLHttpRequest")
                .header("Referer", indexUrl)
                .post(authBody)
                .build()

            val authResult = client.newCall(authReq).execute().use { response ->
                check(response.isSuccessful)
                response.body?.string().orEmpty()
            }

            val statusMatcher = statusPattern.matcher(authResult)
            val status = if (statusMatcher.find()) statusMatcher.group(1) else null
            if (status != "200") {
                account.status = if (status == null) "Invalid portal reply" else "Portal login rejected"
                onLog?.invoke("Quota login failed")
                return@withContext false
            }

            val indexReq = Request.Builder()
                .url(indexUrl)
                .header("User-Agent", "Mozilla/5.0 (Android; Mobile; rv:120.0)")
                .get()
                .build()

            val indexHtml = client.newCall(indexReq).execute().use { response ->
                check(response.isSuccessful)
                response.body?.string().orEmpty()
            }
            val tokenMatcher = tokenPattern.matcher(indexHtml)
            if (!tokenMatcher.find()) {
                account.status = "portal: no token"
                onLog?.invoke("${account.user}: ${account.status}")
                return@withContext false
            }

            account.token = tokenMatcher.group(1)

            val dataReq = Request.Builder()
                .url(statusUrl)
                .header("User-Agent", "Mozilla/5.0 (Android; Mobile; rv:120.0)")
                .header("Referer", indexUrl)
                .header("X-Requested-With", "XMLHttpRequest")
                .header("X-CSRF-Token", account.token!!)
                .get()
                .build()

            val dataHtml = client.newCall(dataReq).execute().use { response ->
                check(response.isSuccessful)
                response.body?.string().orEmpty()
            }
            if (applyQuotaHtml(account, dataHtml)) {
                return@withContext true
            }

            account.status = "portal: quota not found"
            onLog?.invoke("${account.user}: ${account.status}")
            false
        } catch (e: Exception) {
            account.status = when (e) {
                is java.io.InterruptedIOException -> "Portal timed out"
                is javax.net.ssl.SSLException -> "TLS check failed"
                else -> "Portal unavailable"
            }
            onLog?.invoke(account.status)
            false
        }
    }

    private fun applyQuotaHtml(account: Account, html: String): Boolean {
        val parsed = QuotaParser.parseQuota(html) ?: return false
        val (quota, rem) = parsed

        val now = System.currentTimeMillis()
        if (account.remainingMB.isFinite() && account.remainingMB >= 0 && account.remainingMB >= rem && account.lastReadAt > now - 120_000) {
            val elapsedSec = (now - account.lastReadAt) / 1000.0
            if (elapsedSec > 1.0) {
                val currentRate = (account.remainingMB - rem) / elapsedSec
                account.rateMBps = account.rateMBps * 0.5 + currentRate * 0.5
            }
        }

        account.quotaError = false
        account.status = ""
        account.lastReadAt = now
        account.quotaMB = quota
        account.remainingMB = rem
        return true
    }
}
