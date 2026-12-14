namespace UniGate.Network;

public static class GatewayEndpoints
{
    public const string CaptiveBaseUrl = "https://gate1.urmia.ac.ir:8090/";
    public const string UserPortalBaseUrl = "https://gate1.urmia.ac.ir:8450/userportal/";

    public const string CaptiveLoginPath = "login.xml";
    public const string CaptiveHeartbeatPath = "live";
    public const string CaptiveLogoutPath = "logout.xml";

    public const string UserPortalController = "Controller";
    public const string UserPortalIndexPath = "webpages/myaccount/index.jsp";
    public const string UserPortalStatusPath = "webpages/myaccount/AccountStatus.jsp";

    public const int ActiveCheckIntervalSec = 15;
    public const int OtherCheckIntervalMin = 10;
    public const int HeartbeatIntervalSec = 120;
    public const int SafetyMarginSec = 45;
    public const int FailedCooldownMin = 5;
    public const int HttpTimeoutMs = 10000;
}
