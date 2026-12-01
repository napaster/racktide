# Compatibility and validation

Tested runtime baseline: Windows x64, Data Center 1.1.12b, MelonLoader 0.7.3, .NET SDK 8, Chrome/Edge for Console.

| Area | Evidence before public branding |
| --- | --- |
| Console portable logic | 72 C# checks and 34 JavaScript tests passed. |
| Console customer links | Five actual wall connections, including two to an off switch; one node per customer; 47 rack labels and reversed floor-plan row order verified. |
| Console power | Server, switch, router and firewall idempotent requests verified on 0.2.9. An isolated switch completed a native power cycle; original states were restored and server assignments stayed unchanged. |
| Console assignment editor | Current customer IDs 0 and 2 retained; unassigned server blank; optional IP blank, checked in the live browser. |
| Console duplicate notification | Reproduced on 0.2.8 with automatic search. On 0.2.9, automatic preview and a real IP change/restore completed without the false notification. Another server's occupied address was rejected; every server's IP, customer, application and power state matched the initial snapshot afterward. |
| Swap | 29 portable checks and 15 earlier native checks; paid and owned-spare replacements, wear/power/payment rollback and cable/module/VLAN/LACP preservation; saved result reloaded. |
| CableFlow | 11 portable checks and 3 installed-target signature checks. Earlier native cabling test completed 12 cables without freezing, confirmed by the player. |

Portable CI and compilation do not establish native game behavior. The final rebranded local build passed 149 checks (72 Console C#, 34 JavaScript, 29 Swap, 14 CableFlow including three installed-target checks) and all three native builds had zero warnings/errors. The new mark appeared in the live Console page, window title bar and Windows taskbar. No user save or operation journal is published.

The rebranded window helper also passed the isolated ownership test: its browser stayed open while the fixture process ran and closed when that process exited, with helper exit code 0.

## Known limits

- Console firewall/router edits have review/apply support, but live rule writes have not been exercised on the user's production save. Previews have been checked. Use a disposable save for further integration testing.
- Some legacy cables lack both module and reel metadata. Console reports that uncertainty rather than inventing a medium.
- Co-op writes, unattended DHCP, IPv6 and native Mac/Linux support are outside this release.
- One indivisible native game call can exceed the capture frame target; sliced capture does not guarantee every game's frame time.
