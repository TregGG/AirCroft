# AirCroft

Cyberpunk multiplayer aerial combat over **Victoria Bay**, built with **Unity 6 (`6000.3.11f1`)**, **URP**, **UI Toolkit**, and **FishNet (`4.7.5`)**.

---

## Key Features
- **3 Playable Jets:** **CyberJet Mk.I**, **CyberJet Mk-II**, and **Stealth Wing** with baked 4-socket thruster plumes and wingtip ribbon trails (cosmetic chassis variants sharing a balanced flight envelope).
- **19 Modular Cyberdeck Abilities:** 4-slot loadout (`Basic [LMB]`, `Secondary [RMB]`, `Tactical [Space]`, `Ultimate [E]`) with live Hangar & Pause Menu telemetry stat bars and respawn-queued mid-match swapping.
- **3 Victoria Bay Arenas:** Host-selectable **Neon Night**, **Coastal Noon Day**, and **Golden Hour Sunset** synced across all connected clients via FishNet global scene loading, complete with full skyscraper/bridge/terrain collision physics and smart homing missile obstacle avoidance.
- **Kiroshi Cyberpunk UI & Visor:** High-visibility enemy diamonds with dark contrast halos, off-screen directional chevrons, weapon-in-range gauges, kill confirmations, Hold `TAB` leaderboard, and an `ESC` Pause Menu with a 5-channel persistent Audio Mixer.
- **Procedural Cyberpunk Audio:** 37 synthesized weapons, ability, RWR radar, and 4-layer dynamic jet/Doppler flyby sounds generated in-engine with zero external audio asset dependencies.

---

## Quick Start (Standalone Build)
1. Download and extract the latest `AirCroft-Win64-*.zip` from **GitHub Releases**.
2. Launch `AirCroft/AirCroft.exe` (starts in resizable `1280×720` windowed mode; press `Alt + Enter` to toggle fullscreen).
3. Click **HOST** to start a server (select Night / Day / Sunset arena, pick your jet & Cyberdeck abilities, then click **START MATCH** and **SPAWN**), or click **JOIN** and enter the host's IP address (default UDP port `7770`).

---

## Controls
| Input | Action |
|---|---|
| **Mouse** | Steer aircraft toward cursor |
| **`W` / `S`** | Throttle up / down |
| **`A` / `D`** | Roll left / right |
| **`LMB` / `RMB`** | Basic Fire / Secondary Fire (hold & release for `360 Rail Gun`) |
| **`Space` / `E`** | Tactical Ability / Ultimate (`100%` charge) |
| **`MMB`** | Target lock / unlock |
| **Hold `C`** | 360° Free-Look camera (`MMB` locks while looking around) |
| **Scroll Wheel** | Camera zoom |
| **Hold `Tab`** | Scoreboard |
| **`T` / `Enter`** | Match Chat |
| **`Esc`** | Pause Menu (queue respawn loadout swaps, Audio Mixer, Return to Hangar, Quit) |

---

## Building From Source (Unity Editor)
1. Open the repository in **Unity `6000.3.11f1`**.
2. Open `Assets/Scenes/SampleScene.unity`.
3. Run **`AirCroft > Build > Build Windows 64-bit (Release)`** to output `Builds/Windows/AirCroft.exe` (automatically runs `BuildVfxShaderEnsurer` to verify VFX shaders and building `MeshCollider` Read/Write flags).

---

## Documentation Index
- **[PROJECT_ARCHITECTURE.md](PROJECT_ARCHITECTURE.md)** — **Start here for development:** Quick "Where Is Feature X?" lookup table, complete map of all 56 runtime scripts, 19 ability assets, 16 URP shaders, 24 3D models, 11 prefabs, 6 scenes, and 11 Editor tools.
- **[DESIGN.md](DESIGN.md)** — Cyberpunk UI Toolkit visual design system, typography, color tokens, and layout spec.
- **[NETWORKING.md](NETWORKING.md)** — FishNet listen-server topology, Hangar Lobby sync, global scene switching, and transport notes.
- **[AGENTS.md](AGENTS.md)** — Collaboration workflow and modularity rules.
