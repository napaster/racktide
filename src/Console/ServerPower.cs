using System.Text.Json;
using Il2Cpp;

namespace RackPilot;

public static partial class GameBridge
{
    public static object SetServerPower(JsonElement body) => SetDevicePower(body);
    public static object SetDevicePower(JsonElement body)
    {
        RequireWrite();
        var id = Text(body, "deviceId");
        if (!body.TryGetProperty("on", out var requested) || requested.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new ArgumentException("A boolean power state is required.");
        var on = requested.GetBoolean();
        // SAN storage boxes and storage switches are addressed as object:<instance id>.
        var san = id.StartsWith("object:", StringComparison.Ordinal)
            ? InventoryRegistry.Items.Select(i => Placed(i.Native) ? i.Native.TryCast<SanDevice>() : null)
                .FirstOrDefault(x => x != null && "object:" + x.GetInstanceID() == id) : null;
        var target = san != null ? null : Need(InventoryRegistry.Items.FirstOrDefault(i => Placed(i.Native) &&
            (i.Server != null && i.Server.ServerID == id || i.Switch != null && i.Switch.switchId == id)));
        if (san != null ? san.currentRackPosition == null : target!.Native.currentRackPosition == null) throw new InvalidOperationException("Place this device in a rack first.");
        var server = target?.Server; var network = target?.Switch;
        var kind = san != null ? (san.TryCast<StorageBox>() != null ? "Storage box" : "Storage switch") : server != null ? "Server" : network?.TryCast<Firewall>() != null ? "Firewall" : network?.TryCast<Router>() != null ? "Router" : "Switch";
        bool IsOn() => san != null ? san.isOn : server != null ? server.isOn : network!.isOn;
        bool IsBroken() => san != null ? false : server != null ? server.isBroken : network!.isBroken;
        string Status() => IsBroken() ? "broken" : IsOn() ? "on" : "off";
        var before = IsOn();
        if (!Domain.NeedsPowerChange(before, IsBroken(), on)) return new { ok = true, status = Status(), changed = false, message = kind + (on ? " is already on." : " is already off.") };
        var auditDir = Path.Combine(DataDirectory, "changes");Directory.CreateDirectory(auditDir);
        var audit = Path.Combine(auditDir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-power-" + Guid.NewGuid().ToString("N")[..8]);
        File.WriteAllText(audit + ".before.json", JsonSerializer.Serialize(new { utc = DateTime.UtcNow, operation = server != null ? "server.power" : san != null ? "san.power" : "device.power", deviceId = id, kind, before, requested = on }, Mod.Json));
        try
        {
            if (san != null) san.PowerButton(false); else if (server != null) server.PowerButton(); else network!.PowerButton();
            if (IsOn() != on) throw new InvalidOperationException("The game did not accept the power change. Check the device and rack power supply.");
        }
        catch (Exception ex)
        {
            InventoryCache.Invalidate();
            try { File.WriteAllText(audit + ".error.json", JsonSerializer.Serialize(new { error = ex.Message, deviceId = id, actual = IsOn() }, Mod.Json)); } catch { }
            throw;
        }
        InventoryCache.PublishPower(id, IsOn(), IsBroken());
        string? auditWarning = null;
        try { File.WriteAllText(audit + ".after.json", JsonSerializer.Serialize(new { utc = DateTime.UtcNow, deviceId = id, actual = IsOn() }, Mod.Json)); }
        catch (Exception ex) { auditWarning = "Power changed, but the final journal entry could not be written: " + ex.Message; }
        return new { ok = true, status = Status(), changed = true, message = kind + (on ? " turned on." : " turned off."), auditWarning };
    }
}
