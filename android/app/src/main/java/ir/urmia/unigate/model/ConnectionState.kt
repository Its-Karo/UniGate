package ir.urmia.unigate.model

sealed interface ConnectionState {
    data object Offline : ConnectionState
    data class Connecting(val username: String) : ConnectionState
    data class Connected(
        val account: Account,
        val manual: Boolean = false,
        val connectedSince: Long = System.currentTimeMillis()
    ) : ConnectionState
    data class Error(val message: String) : ConnectionState
}

data class LogEvent(
    val timestamp: Long = System.currentTimeMillis(),
    val message: String
)
