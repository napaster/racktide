# Changelog

## First RackTide release — 2026-12-01

### Console 0.2.9

- Publishes the former RackPilot console under RackTide, preserving existing preferences, journals, policies and DLL names.
- Adds a shared logo, favicon, executable icon and managed browser-window/taskbar identity.
- Filters subnet-reserved candidates before invoking the game's duplicate-IP validator. The validator itself emits a notification for a reserved gateway, even when automatic allocation proceeds to another address.
- Keeps the current customer selected when editing an assigned server. New assignments start with an empty customer field.
- Supports native power controls for servers, switches, routers and firewalls in General details and device-table status cells. Topology shows power icons; only On pulses.

### Swap 1.0.1

- Publishes QuickSwap as RackTide Swap. The F8 shortcut, existing preferences, journals and native replacement operation are retained.

### CableFlow 1.0.1

- Publishes RackAutoCable Fix as RackTide CableFlow. The original RackAutoCable mod remains a required separate dependency.

### Maintenance

- Adds a shared source repository, issue forms, pull-request template, code ownership, automated portable checks, dependency updates, build/package scripts, release instructions and third-party notices.
