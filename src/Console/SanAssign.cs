using System.Text.Json;
using Il2Cpp;

namespace RackPilot;

public static partial class GameBridge
{
    public sealed record SanServerRow(string Id, long AssignedGB, long MaxGB, int SpeedGbit, int Paths, bool Reachable);
    public sealed record SanBoxRow(long CapacityGB, long AssignedGB, List<SanServerRow> Servers);

    static string BoxId(StorageBox box) => "object:" + box.GetInstanceID();

    // Same limit as the game's storage dialog: effective capacity minus storage assigned to other servers.
    static long MaxAssignableGB(StorageBox box, string serverId) => Math.Max(0, box.totalCapacityGB - box.GetAssignedTotalGB(serverId));

    static SanBoxRow SanBox(StorageBox box)
    {
        var rows = new List<SanServerRow>(); var seen = new HashSet<string>();
        var reachable = SanNetwork.GetServersForBox(box);
        if (reachable != null) foreach (var s in reachable)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.ServerID) || !seen.Add(s.ServerID)) continue;
            box.TryGetAssignedGB(s.ServerID, out var gb);
            rows.Add(new(s.ServerID, gb, MaxAssignableGB(box, s.ServerID), SanNetwork.GetServerSpeedToBox(box, s), SanNetwork.GetPathCount(box, s), true));
        }
        var map = box.assignedGB;
        if (map != null) foreach (var e in map)
            if (seen.Add(e.Key)) rows.Add(new(e.Key, e.Value, MaxAssignableGB(box, e.Key), 0, 0, false));
        return new(box.totalCapacityGB, box.GetAssignedTotalGB(null), rows);
    }

    public static object AssignSan(JsonElement body)
    {
        RequireWrite();
        var boxId = Text(body, "boxId");
        var box = Need(InventoryRegistry.Items.Select(i => Placed(i.Native) ? i.Native.TryCast<StorageBox>() : null)
            .FirstOrDefault(b => b != null && BoxId(b) == boxId));
        if (box.currentRackPosition == null) throw new InvalidOperationException("Place this storage box in a rack first.");
        if (!body.TryGetProperty("assignments", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
            throw new ArgumentException("At least one storage assignment is required.");
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var servers = SanNetwork.GetServersForBox(box);
        if (servers != null) foreach (var s in servers) if (s != null && !string.IsNullOrWhiteSpace(s.ServerID)) reachable.Add(s.ServerID);
        var requested = new List<Domain.SanAssignment>();
        foreach (var a in list.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Object) throw new ArgumentException("Each storage assignment must be a JSON object.");
            var id = Text(a, "serverId");
            if (!a.TryGetProperty("gb", out var g) || !g.TryGetInt64(out var gb)) throw new ArgumentException("Storage size must be a whole number of GB, zero or more.");
            requested.Add(new(id, gb));
        }
        var before = new Dictionary<string, long>(StringComparer.Ordinal);
        var map = box.assignedGB;
        if (map != null) foreach (var e in map) before[e.Key] = e.Value;
        var ordered = Domain.PlanSanAssignments(box.totalCapacityGB, before, requested, reachable);

        var auditDir = Path.Combine(DataDirectory, "changes"); Directory.CreateDirectory(auditDir);
        var audit = Path.Combine(auditDir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-san-" + Guid.NewGuid().ToString("N")[..8]);
        File.WriteAllText(audit + ".before.json", JsonSerializer.Serialize(new { utc = DateTime.UtcNow, operation = "san.assign", boxId, capacityGB = box.totalCapacityGB, before, requested = ordered }, Mod.Json));
        try
        {
            foreach (var item in ordered)
            {
                SanSync.AssignStorage(box, item.ServerId, item.Gb);
                box.TryGetAssignedGB(item.ServerId, out var actual);
                if (actual != item.Gb) throw new InvalidOperationException($"The game kept {actual} GB for {item.ServerId} instead of {item.Gb} GB.");
            }
        }
        catch (Exception ex)
        {
            try { SanNetwork.MarkDirty(); } catch { }
            InventoryCache.Invalidate();
            try { File.WriteAllText(audit + ".error.json", JsonSerializer.Serialize(new { error = ex.Message }, Mod.Json)); } catch { }
            throw;
        }
        SanNetwork.MarkDirty();
        InventoryCache.Invalidate();
        string? auditWarning = null;
        var final = new Dictionary<string, long>(StringComparer.Ordinal);
        if (box.assignedGB != null) foreach (var e in box.assignedGB) final[e.Key] = e.Value;
        try { File.WriteAllText(audit + ".after.json", JsonSerializer.Serialize(new { utc = DateTime.UtcNow, boxId, after = final }, Mod.Json)); }
        catch (Exception ex) { auditWarning = "Storage assigned, but the final journal entry could not be written: " + ex.Message; }
        return new { ok = true, san = SanBox(box), message = ordered.Length == 1 ? "Storage assignment updated." : $"Storage updated for {ordered.Length} servers.", auditWarning };
    }
}
