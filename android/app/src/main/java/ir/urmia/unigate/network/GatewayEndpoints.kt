package ir.urmia.unigate.network

object GatewayEndpoints {
    const val CAPTIVE_BASE_URL = "https://gate1.urmia.ac.ir:8090/"
    const val USER_PORTAL_BASE_URL = "https://gate1.urmia.ac.ir:8450/userportal/"

    const val CAPTIVE_LOGIN_PATH = "login.xml"
    const val CAPTIVE_HEARTBEAT_PATH = "live"
    const val CAPTIVE_LOGOUT_PATH = "logout.xml"

    const val USER_PORTAL_CONTROLLER = "Controller"
    const val USER_PORTAL_INDEX_PATH = "webpages/myaccount/index.jsp"
    const val USER_PORTAL_STATUS_PATH = "webpages/myaccount/AccountStatus.jsp"

    const val ACTIVE_CHECK_INTERVAL_SEC = 15
    const val OTHER_CHECK_INTERVAL_MIN = 10
    const val HEARTBEAT_INTERVAL_SEC = 120
    const val SAFETY_MARGIN_SEC = 45
    const val FAILED_COOLDOWN_MIN = 5
    const val HTTP_TIMEOUT_MS = 10000L
}
