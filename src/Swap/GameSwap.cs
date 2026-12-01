using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UObj = UnityEngine.Object;

namespace QuickSwap;

static class GameSwap
{
    internal sealed record Spare(NetworkSwitch Item, string Name, int Remaining);
    internal sealed record Offer(NetworkSwitch Target, string Name, string Model, int Price, int RatedLife, Spare[] Spares, string? PurchaseError);
    internal sealed record Plan(Offer Offer, NetworkSwitch? Spare, int Price, bool PowerOn, string Configuration, string SpareConfiguration, DateTime Expires);
    sealed record Wear(int Remaining, int UntilFailure, bool Broken, bool On, bool WarningCleared);
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    internal static void RequireWorld()
    {
        var system = WaypointInitializationSystem.Instance;
        if (NetworkMap.instance == null || system == null || system.isLoading || !system.HasCompletedPostLoadEvaluation)
            throw new InvalidOperationException("Load a saved game first.");
        if (CoopSession.Instance != null && CoopSession.Instance.IsActive)
            throw new InvalidOperationException("QuickSwap is available in single-player.");
    }

    static bool InScene(NetworkSwitch sw) => sw != null && sw.gameObject.scene.IsValid() && sw.gameObject.scene.isLoaded && sw.gameObject.activeInHierarchy;
    internal static bool IsSwitch(NetworkSwitch sw) => InScene(sw) && sw.TryCast<Router>() == null && sw.TryCast<Firewall>() == null;
    static void CheckTarget(NetworkSwitch sw)
    {
        RequireWorld();
        if (!IsSwitch(sw) || sw.currentRackPosition == null || sw.objectInHands || sw.isOnTrolley || string.IsNullOrWhiteSpace(sw.switchId))
            throw new InvalidOperationException("Aim at a switch installed in a rack.");
        if (NetworkMap.instance.GetSwitchById(sw.switchId)?.Pointer != sw.Pointer)
            throw new InvalidOperationException("The switch is not registered in the current network.");
        if (TechnicianManager.instance != null && TechnicianManager.instance.IsDeviceAlreadyAssigned(sw, null))
            throw new InvalidOperationException("A technician is already assigned to this switch.");
    }

    internal static string DisplayName(NetworkSwitch sw)
    {
        if (!string.IsNullOrWhiteSpace(sw.labelText)) return sw.labelText;
        var name = string.IsNullOrWhiteSpace(sw.switchId) ? null : NetworkMap.instance?.GetDisplayName(sw.switchId);
        return string.IsNullOrWhiteSpace(name) ? sw.name.Replace("(Clone)", "").Trim() : name;
    }
    // isFibrePort is the installed module's current medium, not a cage capability.
    static string Layout(NetworkSwitch sw) => string.Join(";", sw.cableLinkSwitchPorts.Select((p, index) => p == null ? $"{index}:missing" : $"{index}:{p.isSFPPort}:{p.sfpTypeSupported}"));
    static bool SameModel(NetworkSwitch target, NetworkSwitch spare) => IsSwitch(spare)
        && target.Pointer != spare.Pointer && target.prefabID == spare.prefabID && target.switchType == spare.switchType
        && target.shopItemSO != null && spare.shopItemSO != null && spare.shopItemSO.itemID == target.shopItemSO.itemID
        && spare.shopItemSO.itemType == target.shopItemSO.itemType && Layout(target) == Layout(spare);
    static void CheckSpare(NetworkSwitch target, NetworkSwitch spare)
    {
        if (!IsSwitch(spare)) throw new InvalidOperationException("The spare no longer exists.");
        var ports = spare.cableLinkSwitchPorts;
        SwapTransaction.ValidateSpare(SameModel(target, spare), spare.currentRackPosition != null || spare.rackPositionUID != 0,
            spare.objectInHands || spare.isOnTrolley || spare.storageUID != 0,
            ports.Any(p => p != null && p.cableIDsOnLink >= 0), ports.Any(p => p != null && p.insertedSFP != null), spare.isBroken, spare.eolTime, spare.timeToBrake);
        if (!string.IsNullOrEmpty(spare.switchId) && spare.switchId == target.switchId)
            throw new InvalidOperationException("The spare has a duplicate network ID.");
        if (TechnicianManager.instance != null && TechnicianManager.instance.IsDeviceAlreadyAssigned(spare, null))
            throw new InvalidOperationException("A technician is using this spare.");
    }

    static Player Player() => PlayerManager.instance?.playerClass ?? throw new InvalidOperationException("The player is unavailable.");
    static void CheckPurchase(Offer offer)
    {
        var shop = offer.Target.shopItemSO ?? throw new InvalidOperationException("The model is missing from the game catalog.");
        if (shop.price <= 0 || shop.price != offer.Price || SwapTransaction.RatedSeconds(shop.eol) != offer.RatedLife)
            throw new InvalidOperationException("The model's catalog price or service life changed. Reopen QuickSwap.");
        var player = Player();
        if (player.xp < shop.xpToUnlock) throw new InvalidOperationException("Unlock this model in the game shop first.");
        if (!float.IsFinite(player.money) || player.money < offer.Price) throw new InvalidOperationException("Not enough money for this replacement.");
    }

    internal static Offer Inspect(NetworkSwitch target)
    {
        CheckTarget(target);
        var shop = target.shopItemSO ?? throw new InvalidOperationException("The switch model is missing from the game catalog.");
        var rated = SwapTransaction.RatedSeconds(shop.eol);
        // The only scene-wide query runs on demand, when the player opens this window.
        var spares = new List<Spare>();
        foreach (var spare in UObj.FindObjectsOfType<NetworkSwitch>())
        {
            if (!SameModel(target, spare)) continue;
            try { CheckSpare(target, spare); spares.Add(new(spare, DisplayName(spare), spare.eolTime)); }
            catch (InvalidOperationException) { }
        }
        var model = string.IsNullOrWhiteSpace(shop.itemName) ? target.name.Replace("(Clone)", "").Trim() : shop.itemName;
        var offer = new Offer(target, DisplayName(target), model, shop.price, rated, spares.OrderByDescending(s => s.Remaining).ToArray(), null);
        try { CheckPurchase(offer); } catch (InvalidOperationException ex) { offer = offer with { PurchaseError = ex.Message }; }
        return offer;
    }

    static string Configuration(NetworkSwitch sw)
    {
        var policies = new SortedDictionary<int, int[]>();
        var denied = sw.GetAllDisallowedVlans();
        if (denied != null) foreach (var entry in denied)
        {
            var vlans = new List<int>(); if (entry.Value != null) foreach (var vlan in entry.Value) vlans.Add(vlan);
            policies[entry.Key] = vlans.OrderBy(v => v).ToArray();
        }
        var lacp = new SortedDictionary<int, object>();
        var groups = NetworkMap.instance.GetAllLACPGroups();
        if (groups != null) foreach (var group in groups)
            if (group.Value != null && (group.Value.deviceA == sw.switchId || group.Value.deviceB == sw.switchId))
            {
                var ids = new List<int>(); if (group.Value.cableIds != null) foreach (var id in group.Value.cableIds) ids.Add(id);
                lacp[group.Key] = new { group.Value.deviceA, group.Value.deviceB, cables = ids.OrderBy(id => id).ToArray() };
            }
        var value = new {
            pointer = sw.Pointer.ToInt64(), sw.switchId, sw.prefabID, sw.rackPositionUID, sw.storageUID, sw.objectInHands, sw.isOnTrolley,
            mount = sw.currentRackPosition?.Pointer.ToInt64(), label = sw.labelText, layout = Layout(sw),
            position = new { sw.transform.position.x, sw.transform.position.y, sw.transform.position.z },
            ports = sw.cableLinkSwitchPorts.Select((p, index) => new { index, pointer = p?.Pointer.ToInt64(), cable = p?.cableIDsOnLink, module = p?.insertedSFP?.Pointer.ToInt64() }).ToArray(), policies, lacp
        };
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    }

    internal static Plan Review(Offer offer, int? spareIndex, bool powerOn)
    {
        CheckTarget(offer.Target); NetworkSwitch? spare = null;
        if (spareIndex.HasValue)
        {
            if (spareIndex < 0 || spareIndex >= offer.Spares.Length) throw new InvalidOperationException("Select a spare.");
            spare = offer.Spares[spareIndex.Value].Item; CheckSpare(offer.Target, spare);
        }
        else CheckPurchase(offer);
        return new(offer, spare, spare == null ? offer.Price : 0, powerOn, Configuration(offer.Target), spare == null ? "" : Configuration(spare), DateTime.UtcNow.AddSeconds(60));
    }

    internal static void Apply(Plan plan, string directory)
    {
        var target = plan.Offer.Target; CheckTarget(target);
        if (plan.Expires < DateTime.UtcNow || Configuration(target) != plan.Configuration)
            throw new InvalidOperationException("The preview expired or the switch configuration changed. Review the swap again.");
        if (plan.Spare != null)
        {
            CheckSpare(target, plan.Spare);
            if (Configuration(plan.Spare) != plan.SpareConfiguration) throw new InvalidOperationException("The spare changed. Review the swap again.");
        }
        else CheckPurchase(plan.Offer);
        var old = new Wear(target.eolTime, target.timeToBrake, target.isBroken, target.isOn, target.isWarningCleared);
        var oldPolicies = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.HashSet<int>>();
        var nativePolicies = target.GetAllDisallowedVlans();
        if (nativePolicies != null) foreach (var entry in nativePolicies)
        {
            var values = new Il2CppSystem.Collections.Generic.HashSet<int>();
            if (entry.Value != null) foreach (var value in entry.Value) values.Add(value);
            oldPolicies[entry.Key] = values;
        }
        var life = plan.Spare?.eolTime ?? plan.Offer.RatedLife;
        var untilFailure = plan.Spare?.timeToBrake;
        Directory.CreateDirectory(directory);
        var journal = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..8]);
        File.WriteAllText(journal + ".before.json", JsonSerializer.Serialize(new {
            operation = "switch.quick-swap", device = target.switchId, name = plan.Offer.Name, model = plan.Offer.Model,
            spare = plan.Spare?.GetInstanceID(), plan.Price, plan.PowerOn, life, configuration = plan.Configuration, before = old, balance = Player().money
        }, Json));
        try
        {
            SwapTransaction.Run(plan.Price, amount => Player().UpdateCoin(amount, false, false), () => {
                // This is the same in-place replacement used by the native technician.
                // It repairs map state and warning/error signs without moving a single port anchor.
                target.RepairDevice();
                var failureMargin = Math.Max(1L, (long)target.timeToBrake - target.eolTime);
                target.eolTime = life;
                target.timeToBrake = untilFailure ?? (int)Math.Min(int.MaxValue, life + failureMargin);
                SetPower(target, plan.PowerOn); target.UpdateScreenUI();
                if (target.isBroken || target.eolTime != life || target.isOn != plan.PowerOn || Configuration(target) != plan.Configuration)
                    throw new InvalidOperationException("The game did not preserve the switch configuration.");
            }, () => {
                target.eolTime = old.Remaining; target.timeToBrake = old.UntilFailure;
                target.isBroken = old.Broken; target.isWarningCleared = old.WarningCleared;
                target.SetDisallowedVlansPerPort(oldPolicies);
                if (old.Broken) target.ItIsBroken();
                SetPower(target, old.On); target.UpdateScreenUI();
                WaypointInitializationSystem.Instance.RequestRouteEvaluation();
            }, () => {
                // Consume only an unmounted, disconnected, bare spare after the target passes verification.
                // Native OnDestroy unregisters the loose unit; it never owns any target cables or rack slots.
                if (plan.Spare != null) UObj.Destroy(plan.Spare.gameObject);
            });
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(journal + ".error.json", JsonSerializer.Serialize(new { error = ex.ToString(), balance = Player().money }, Json)); } catch { }
            throw;
        }
        // The native repair/power methods already request route evaluation. No RackPilot dependency is needed.
        try { File.WriteAllText(journal + ".after.json", JsonSerializer.Serialize(new { device = target.switchId, target.eolTime, target.timeToBrake, target.isOn, balance = Player().money, configuration = Configuration(target) }, Json)); }
        catch (Exception ex) { MelonLogger.Warning("QuickSwap succeeded; final journal could not be written: " + ex.Message); }
    }

    static void SetPower(NetworkSwitch sw, bool on)
    {
        if (sw.isOn != on) sw.CoopApplyPower(on);
        else if (!on) { sw.DisconnectCables(); sw.TurnOffCommonFunctions(); }
    }
}
