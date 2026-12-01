using System.Text.Json;

namespace RackPilot;

public static partial class GameBridge
{
    static object UnassignPreview(JsonElement body)
    {
        RequireWrite();
        var id = Text(body, "deviceId"); var server = Server(id);
        var oldIp = server.IP; var oldCustomer = server.GetCustomerID(); var oldApp = server.appID;
        if (!Domain.HasAssignment(oldCustomer, oldApp, oldIp)) throw new InvalidOperationException("This server has no assignment to remove.");
        var state = (State)Snapshot();
        var automaticPorts = state.Ports.Where(p => p.PeerId == id && p.Role == "access" && PortPolicy.IsAutomatic(p.DeviceId, p.Port)).Select(p => new { device = p.DeviceId, port = p.Port + 1 }).ToArray();
        var summary = new { type = "unassignment", title = "Remove assignment", device = Name(id, server),
            before = new { customerId = oldCustomer, ip = oldIp, appId = oldApp },
            after = new { customer = "Unassigned", ip = "No IP assigned", appId = -1, automaticAccessPorts = automaticPorts, policy = "Block all VLANs until reassigned" } };
        return Remember(state.Stamp, summary, () =>
        {
            Action? restorePorts = null;
            try
            {
                restorePorts = PortPolicy.BlockForUnassignment(server, state);
                WriteNativeAssignment(server, -1, "", -1);
                if (Domain.HasAssignment(server.GetCustomerID(), server.appID, server.IP)) throw new InvalidOperationException("The game did not accept the removal.");
                InventoryCache.Invalidate();
            }
            catch
            {
                restorePorts?.Invoke(); WriteNativeAssignment(server, oldCustomer, oldIp, oldApp); InventoryCache.Invalidate(); throw;
            }
        });
    }
}
