using Il2Cpp;

namespace RackPilot;

public static partial class GameBridge
{
    static void WriteNativeAssignment(Server server, int customerId, string ip, int appId)
    {
        if (server.GetCustomerID() != customerId) server.UpdateCustomer(customerId);
        if (server.IP != ip) server.SetIP(ip);
        if (server.appID != appId) server.UpdateAppID(appId);
    }
}
