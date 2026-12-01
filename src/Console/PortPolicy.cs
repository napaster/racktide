using System.Text.Json;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UObj = UnityEngine.Object;
using NativeSet = Il2CppSystem.Collections.Generic.HashSet<int>;
using NativeFilters = Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.HashSet<int>>;

namespace RackPilot;

public static partial class GameBridge
{
    public static class PortPolicy
    {
        public static bool Enabled = true;
        public static string? LastError;
        static Dictionary<string, bool> Overrides = new();
        static readonly Dictionary<string, Domain.Policy> Cached = new();
        static NativeSet? allVlans;
        static long nextTick;
        static bool checkNeeded = true;
        static IEnumerator<int>? reconcile;
        static long planRevision, checks;
        static double lastSliceMs, maxSliceMs;
        static string phase = "idle";
        public static object Performance() => new { checks, phase, lastSliceMs = Math.Round(lastSliceMs, 3), maxSliceMs = Math.Round(maxSliceMs, 3), budgetMs = 1.0 };
        public static void RequestCheck() => checkNeeded = true;
        static string Key(string id, int port) => id + "/" + port;
        static string FilePath => Path.Combine(DataDirectory, "port-policy.json");

        public static void Initialize()
        {
            if (!File.Exists(FilePath)) return;
            try { Overrides = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(FilePath)) ?? new(); }
            catch (Exception ex) { LastError = "Cannot read port-policy.json: " + ex.Message; Enabled = false; }
        }
        public static bool IsAutomatic(string id, int port) => Enabled && (!Overrides.TryGetValue(Key(id, port), out var automatic) || automatic);
        static void SaveOverrides()
        {
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Overrides, Mod.Json));
            File.Move(temp, FilePath, true);
        }

        public static Domain.Policy Read(NetworkSwitch sw, int port)
        {
            var native = sw.GetDisallowedVlans(port);
            var count = native?.Count ?? 0;
            var key = Key(sw.switchId, port);
            if (Cached.TryGetValue(key, out var cached) && cached.DeniedCount == count)
            {
                var match = cached.Mode == "allow"
                    ? cached.Vlans.All(v => native == null || !native.Contains(v))
                    : cached.Vlans.All(v => native != null && native.Contains(v));
                if (match) return cached;
            }
            var blocked = new List<int>();
            if (native != null) foreach (var v in native) if (v is >= 1 and <= 4094) blocked.Add(v);
            return Cached[key] = Domain.Compact(blocked);
        }

        static NativeSet Native(Domain.Policy policy)
        {
            if (policy.Mode == "deny")
            {
                var array = new Il2CppStructArray<int>(policy.Vlans);
                return new NativeSet(array.Cast<Il2CppSystem.Collections.Generic.IEnumerable<int>>());
            }
            if (allVlans == null)
            {
                var array = new Il2CppStructArray<int>(Enumerable.Range(1, 4094).ToArray());
                allVlans = new NativeSet(array.Cast<Il2CppSystem.Collections.Generic.IEnumerable<int>>());
            }
            var set = new NativeSet(allVlans.Cast<Il2CppSystem.Collections.Generic.IEnumerable<int>>());
            foreach (var vlan in policy.Vlans) set.Remove(vlan);
            return set;
        }

        static NativeFilters Copy(NetworkSwitch sw)
        {
            var result = new NativeFilters();
            var existing = sw.GetAllDisallowedVlans();
            if (existing != null) foreach (var pair in existing) result[pair.Key] = pair.Value;
            return result;
        }

        public sealed record Access(NetworkSwitch Switch, int Port, Server Server, int Vlan);
        public static List<Access> AccessPorts(string? onlyServer = null, string? candidateIp = null, int? candidateCustomer = null)
        {
            var result = new List<Access>(); var map = NetworkMap.instance;
            if (map?.cableConnections == null) return result;
            var servers = UObj.FindObjectsOfType<Server>().Where(Placed).Where(x => x.currentRackPosition != null)
                .GroupBy(x => x.ServerID).ToDictionary(x => x.Key, x => x.First());
            foreach (var sw in UObj.FindObjectsOfType<NetworkSwitch>().Where(Placed))
            {
                if (sw.currentRackPosition == null || sw.cableLinkSwitchPorts == null) continue;
                for (var index = 0; index < sw.cableLinkSwitchPorts.Length; index++)
                {
                    var cl = sw.cableLinkSwitchPorts[index];
                    if (cl == null || cl.cableIDsOnLink <= 0 || !map.cableConnections.ContainsKey(cl.cableIDsOnLink)) continue;
                    var ends = map.cableConnections[cl.cableIDsOnLink];
                    var peer = ends.Item1 == sw.switchId ? ends.Item2 : ends.Item2 == sw.switchId ? ends.Item1 : "";
                    if (map.IsPatchPanelPort(peer)) peer = map.ResolveThroughPatchPanel(peer, sw.switchId);
                    if (string.IsNullOrEmpty(peer) || (onlyServer != null && peer != onlyServer) || !servers.TryGetValue(peer, out var server)) continue;
                    var vlan = ServerVlan(server, candidateIp, candidateCustomer);
                    if (vlan.HasValue) result.Add(new(sw, index, server, vlan.Value));
                }
            }
            return result;
        }

        static IEnumerable<int> Reconcile()
        {
            phase = "check access ports";
            var changes = new List<(Access Access, Domain.Policy Before)>();
            foreach (var access in InventoryCache.AutomaticAccess())
            {
                if (access.Server.currentRackPosition == null || ServerVlan(access.Server) != access.Vlan) { InventoryCache.Invalidate(); yield break; }
                if (IsAutomatic(access.Switch.switchId, access.Port))
                {
                    var before = Read(access.Switch, access.Port);
                    if (before.Mode != "allow" || before.Vlans.Length != 1 || before.Vlans[0] != access.Vlan) changes.Add((access, before));
                }
                yield return 0;
            }
            checks++;
            if (!InventoryCache.Stable || InventoryCache.Revision != planRevision) yield break;
            if (changes.Count == 0) { LastError = null; yield break; }
            var summary = changes.Select(x => new { device = x.Access.Switch.switchId, port = x.Access.Port, server = x.Access.Server.ServerID,
                before = x.Before, after = new Domain.Policy("allow", new[] { x.Access.Vlan }) }).ToArray();
            var dir = Path.Combine(DataDirectory, "changes");
            var audit = Path.Combine(dir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-auto-access");
            phase = "write audit";
            var beforeWrite = Task.Run(() => { Directory.CreateDirectory(dir); File.WriteAllText(audit + ".before.json", JsonSerializer.Serialize(new { type = "automatic access VLAN", changes = summary }, Mod.Json)); });
            while (!beforeWrite.IsCompleted) yield return 0;
            beforeWrite.GetAwaiter().GetResult();
            var backups = new List<(NetworkSwitch Sw, NativeFilters Before)>(); var committed = false;
            try
            {
                phase = "stage access policies";
                foreach (var group in changes.GroupBy(x => x.Access.Switch.switchId))
                {
                    var sw = group.First().Access.Switch; var updated = Copy(sw);
                    foreach (var change in group)
                    {
                        var access = change.Access; var policy = new Domain.Policy("allow", new[] { access.Vlan });
                        if (!InventoryCache.Stable || InventoryCache.Revision != planRevision || access.Server == null || access.Server.currentRackPosition == null || ServerVlan(access.Server) != access.Vlan) yield break;
                        updated[access.Port] = Native(policy); yield return 0;
                    }
                    if (!InventoryCache.Stable || InventoryCache.Revision != planRevision) yield break;
                    backups.Add((sw, sw.GetAllDisallowedVlans()));
                    sw.SetDisallowedVlansPerPort(updated);
                    foreach (var change in group) Cached[Key(sw.switchId, change.Access.Port)] = new("allow", new[] { change.Access.Vlan });
                    yield return 0;
                }
                WaypointInitializationSystem.Instance.RequestRouteEvaluation(); committed = true; InventoryCache.Invalidate();
                _ = Task.Run(() => { try { File.WriteAllText(audit + ".after.json", JsonSerializer.Serialize(new { applied = summary.Length }, Mod.Json)); } catch (Exception ex) { MelonLogger.Warning("Access policy audit: " + ex.Message); } });
                LastError = null;
            }
            finally
            {
                if (!committed) { foreach (var b in backups) if (b.Sw != null) b.Sw.SetDisallowedVlansPerPort(b.Before); Cached.Clear(); }
            }
        }
        public static void Tick()
        {
            try
            {
                if (!Enabled || LoadGuard.Waiting || !InventoryCache.Stable || IsReadOnly || (reconcile != null && planRevision != InventoryCache.Revision))
                {
                    if (reconcile != null) { reconcile.Dispose(); reconcile = null; checkNeeded = true; phase = "idle"; }
                    return;
                }
                if (reconcile == null)
                {
                    if (!checkNeeded || Environment.TickCount64 < nextTick) return;
                    checkNeeded = false; planRevision = InventoryCache.Revision; reconcile = Reconcile().GetEnumerator();
                }
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var done = FrameBudget.Advance(reconcile, () => timer.Elapsed.TotalMilliseconds, maxSteps: 32);
                lastSliceMs = timer.Elapsed.TotalMilliseconds; maxSliceMs = Math.Max(maxSliceMs, lastSliceMs);
                if (done) { reconcile.Dispose(); reconcile = null; phase = "idle"; nextTick = Environment.TickCount64 + 2000; }
            }
            catch (Exception ex)
            {
                try { reconcile?.Dispose(); } catch { } reconcile = null; checkNeeded = true; nextTick = Environment.TickCount64 + 10000; phase = "idle";
                var message = "Automatic access VLAN: " + ex.GetBaseException().Message;
                if (LastError != message) MelonLogger.Warning(message); LastError = message;
            }
        }

        public static void Set(NetworkSwitch sw, int[] ports, Domain.Policy policy, bool automatic)
        {
            var before = sw.GetAllDisallowedVlans(); var oldOverrides = new Dictionary<string, bool>(Overrides);
            var updated = Copy(sw);
            try
            {
                foreach (var port in ports)
                {
                    updated[port] = Native(policy);
                    Overrides[Key(sw.switchId, port)] = automatic;
                }
                SaveOverrides();
                sw.SetDisallowedVlansPerPort(updated);
                InventoryCache.Invalidate();
                foreach (var port in ports)
                {
                    Cached.Remove(Key(sw.switchId, port));
                    var observed = Read(sw, port);
                    if (observed.Mode != policy.Mode || !observed.Vlans.SequenceEqual(policy.Vlans))
                    {
                        // Compact representations can differ while carrying exactly the same membership.
                        if (Enumerable.Range(1, 4094).Any(v => observed.Allows(v) != policy.Allows(v)))
                            throw new InvalidOperationException("The game did not accept the port VLAN policy.");
                    }
                }
            }
            catch { Overrides = oldOverrides; SaveOverrides(); sw.SetDisallowedVlansPerPort(before); Cached.Clear(); throw; }
        }

        public static Action ApplyForServer(Server server)
        {
            var backups = AccessPorts(server.ServerID).Where(x => IsAutomatic(x.Switch.switchId, x.Port)).GroupBy(x => x.Switch.switchId)
                .Select(g => (Sw: g.First().Switch, Before: g.First().Switch.GetAllDisallowedVlans(), Ports: g.ToArray())).ToArray();
            try
            {
                foreach (var group in backups)
                {
                    var updated = Copy(group.Sw);
                    foreach (var p in group.Ports) { var policy = new Domain.Policy("allow", new[] { p.Vlan }); updated[p.Port] = Native(policy); Cached[Key(group.Sw.switchId, p.Port)] = policy; }
                    group.Sw.SetDisallowedVlansPerPort(updated);
                }
            }
            catch { foreach (var b in backups) b.Sw.SetDisallowedVlansPerPort(b.Before); Cached.Clear(); throw; }
            return () => { foreach (var b in backups) b.Sw.SetDisallowedVlansPerPort(b.Before); Cached.Clear(); };
        }
        public static Action BlockForUnassignment(Server server, State state)
        {
            var backups = state.Ports.Where(p => p.PeerId == server.ServerID && p.Role == "access" && IsAutomatic(p.DeviceId, p.Port)).GroupBy(p => p.DeviceId)
                .Select(g => { var sw = Need(InventoryRegistry.Items.Select(i => i.Switch).FirstOrDefault(s => s != null && s.switchId == g.Key)); return (Sw: sw, Before: sw.GetAllDisallowedVlans(), Ports: g.Select(p => p.Port).ToArray()); }).ToArray();
            try
            {
                foreach (var group in backups)
                {
                    var updated = Copy(group.Sw);
                    foreach (var port in group.Ports) { var policy = new Domain.Policy("allow", Array.Empty<int>()); updated[port] = Native(policy); Cached[Key(group.Sw.switchId, port)] = policy; }
                    group.Sw.SetDisallowedVlansPerPort(updated);
                }
            }
            catch { foreach (var b in backups) b.Sw.SetDisallowedVlansPerPort(b.Before); Cached.Clear(); throw; }
            return () => { foreach (var b in backups) b.Sw.SetDisallowedVlansPerPort(b.Before); Cached.Clear(); };
        }
    }

    static Il2CppSystem.Collections.Generic.List<string> VlanCheckPath(Il2CppSystem.Collections.Generic.List<string> path, string serverId, string candidateIp, int customerId)
    {
        if (!PortPolicy.Enabled || path.Count < 2) return path;
        var target = path[path.Count - 1];
        // The last access port will be staged to the candidate server VLAN in the same assignment transaction.
        if (target != serverId) return path;
        var access = PortPolicy.AccessPorts(target, candidateIp, customerId);
        for (var index = path.Count - 2; index >= 0; index--)
        {
            var node = path[index];
            if (!access.Any(x => x.Switch.switchId == node && PortPolicy.IsAutomatic(node, x.Port))) continue;
            var prefix = new Il2CppSystem.Collections.Generic.List<string>();
            for (var i = 0; i <= index; i++) prefix.Add(path[i]);
            return prefix;
        }
        return path;
    }

    static object PortPolicyPreview(JsonElement body)
    {
        RequireWrite();
        var state = (State)Snapshot(); var id = Text(body, "deviceId");
        var sw = Need(UObj.FindObjectsOfType<NetworkSwitch>().FirstOrDefault(x => x.switchId == id));
        var ports = body.GetProperty("ports").EnumerateArray().Select(x => Guard.Range(x.GetInt32(), 0, sw.PortCount - 1, "Port")).Distinct().OrderBy(x => x).ToArray();
        if (ports.Length == 0) throw new ArgumentException("Select at least one port.");
        var automatic = Boolean(body, "automatic");
        Domain.Policy policy;
        if (automatic)
        {
            var rows = state.Ports.Where(x => x.DeviceId == id && ports.Contains(x.Port)).ToArray();
            var vlans = rows.Select(x => x.ExpectedVlan).Distinct().ToArray();
            if (rows.Length != ports.Length || rows.Any(x => x.Role != "access") || vlans.Length != 1 || !vlans[0].HasValue)
                throw new ArgumentException("Automatic access policy requires server ports with one assigned VLAN. Uplinks must retain their trunk policies.");
            policy = new("allow", new[] { vlans[0]!.Value });
        }
        else policy = Domain.MakePolicy(Text(body, "mode"), body.GetProperty("vlans").EnumerateArray().Select(x => x.GetInt32()));
        var before = state.Ports.Where(x => x.DeviceId == id && ports.Contains(x.Port)).Select(x => new { port = x.Port + 1, x.Mode, x.Vlans, x.Automatic }).ToArray();
        var summary = new { type = "port-policy", title = "Port VLAN policy", device = Name(id), before,
            after = new { ports = ports.Select(x => x + 1), policy.Mode, policy.Vlans, automatic, deniedCount = policy.DeniedCount } };
        return Remember(state.Stamp, summary, () => PortPolicy.Set(sw, ports, policy, automatic));
    }
}
