# Architecture

## Console

`Mod.cs` hosts a loopback HTTP listener and dispatches native operations to the Unity thread. `InventoryRegistry` caches native object references. `InventoryCache` slices capture/live checks and publishes immutable JSON outside the game thread. Physical port pairs and customer wall sockets define the topology; an active traffic map alone is insufficient for offline equipment.

The dependency-free web UI lives in `Web/`. `ui.js` contains pure presentation/graph transformations; `columns.js` handles faceted filtering/sorting; `layout.js` and `topology.js` handle placement and interaction. Forms remain open across automatic snapshot updates. Configuration changes require single-use reviewed previews; power requests specify a state and remain idempotent.

`Window/` launches an owned Chromium profile, sets its window/taskbar identity and watches the game PID. It closes only that owned browser process after the game exits. The favicon is served by Console; the helper's EXE icon and the browser's window icon use the same multi-resolution ICO.

## Swap

`SwapTransaction.cs` owns eligibility and rollback decisions without game dependencies. `GameSwap.cs` verifies a native replacement transaction, payment or spare consumption, port/module/VLAN/LACP state and rollback. `Mod.cs` provides the F8 review UI. It has no background topology scanner or timer reset.

## CableFlow

`SfpSelection.cs` and `OnePerFrame.cs` are portable. `Mod.cs` patches the installed RackAutoCable target using reflection, validates target signatures, caches catalog choices per plan and performs at most one SFP preparation step per update. It delegates purchasing and cable placement to the original mod.

## Compatibility boundaries

The public brands differ from assembly names deliberately. The existing DLL, namespaces, preference categories, HTTP token header and data folders are stable migration boundaries. No game, third-party mod or MelonLoader runtime is vendored.
