package ir.urmia.unigate.model

data class Account(
    val user: String,
    val pass: String,
    var remainingMB: Double = -1.0,
    var quotaMB: Double = -1.0,
    var rateMBps: Double = 0.0,
    var checkedAt: Long = 0L,
    var failedUntil: Long = 0L,
    var lastReadAt: Long = 0L,
    var quotaError: Boolean = false,
    var status: String = "",
    var token: String? = null
) {
    fun isUsable(now: Long = System.currentTimeMillis()): Boolean =
        !quotaError && remainingMB >= 0 && failedUntil < now

    fun isLow(thresholdMB: Int): Boolean =
        remainingMB >= 0 && !remainingMB.isInfinite() && remainingMB <= thresholdMB * 1.5

    fun resetSession() {
        token = null
    }
}
