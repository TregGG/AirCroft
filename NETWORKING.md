# AirCroft Networking Decision Record

- **Unity Version:** `6000.3.11f1`
- **Chosen Netcode Stack:** **FishNet** (`com.firstgeargames.fishnet` `4.7.5`)
- **Transport (Current / Step 1):** **Tugboat** (FishNet built-in UDP/IP transport for local & LAN IP connections)
- **Planned Transport (Later):** **Steamworks.NET + FishySteamworks** (Steam Lobbies, friend invites, and NAT-traversed Steam P2P relay)
- **Testing Tooling:** **Unity Multiplayer Play Mode** (`com.unity.multiplayer.playmode` `2.0.2`)

## Why FishNet
1. **MonoBehaviour / GameObject workflow:** Keeps standard Unity `GameObject` and `MonoBehaviour` authoring instead of migrating the project to Unity ECS/Entities.
2. **Built-in prediction & reconciliation:** `[Replicate]` and `[Reconcile]` give instant local flight controls with server authority.
3. **Future PvP combat readiness:** FishNet's `RollbackManager` supports lag-compensated hit detection for cannons/weapons in later steps.
4. **Transport swappability:** Gameplay scripts (`NetworkAircraft`, future combat/abilities) sit above FishNet's transport layer, allowing `Tugboat` (IP) to be replaced by `FishySteamworks` (Steam) later without rewriting flight or combat logic.

## Authority & Topology
- **Step 1 Topology:** Client-hosted **Listen Server** (one player acts as Host = Server + Client; other players connect as Clients by IP).
- **Authority:** Server-authoritative simulation with client-side prediction and state forwarding (`EnablePrediction = true`, `EnableStateForwarding = true`). Clients send compact tick inputs (`aimDirection`, `throttleInput`, `rollInput`); server simulates and sends authoritative reconcile snapshots.

## Target Budgets (Step 1 Baseline)
- **Players:** 2–16 aircraft per match (2-client verification in Step 1).
- **Relevant Networked Objects:** ~2–32 initially.
- **Tick & Send Rate:** 60 Hz tick rate (`TimeManager`).
- **Bandwidth Target:** ~30–60 KB/s per client.
