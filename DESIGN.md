# DESIGN.md — AirCroft Cyberpunk Kiroshi UI (v2)

> Single source of truth for AirCroft's interface values. Read this file before any UI work.
> Use values by role/token name from `Assets/UI/Styles/CyberpunkTokens_v2.uss`.
> Add any new role here and in `CyberpunkTokens_v2.uss` in the same change.

Updated: 2026-12-13

## Direction

- **Concept:** High-altitude cyberpunk interceptor cockpit optics (Kiroshi helmet HUD + Netrunner deployment deck) built from chamfered carbon-plum plates, sharp neon slot signals, and tabular flight telemetry over Victoria Bay.
- **Qualities:** Tactile-mechanical, slot-color-coded at a glance, legible over glowing night-city skyline at gameplay speed.
- **Avoid:** Muddy semi-transparent yellow ("olive") fills, screaming crimson borders on every idle widget, unreadable 9–10px micro labels, and redundant box-inside-box chrome.
- **Motion:** Crisp cybernetic detent — immediate 75ms press compression (`scale 0.97`), clean 110ms hover edge illumination, 160ms stateful transitions, zero idle pulsing or jitter on static text. Reduced-motion mode (`.reduced-motion`) replaces spatial travel with instant color/border transitions while retaining full feedback.
- **Signature details:** 45° chamfered frames (`ChamferFrameElement`) with vertical accent rails; segmented slanted telemetry bars (`SlantedBarElement`); uniform slot-color key badges across Hangar, HUD, Respawn, and Pause.

## Code tokens

| Platform | File | Naming |
| --- | --- | --- |
| Unity UI Toolkit (v2) | `Assets/UI/Styles/CyberpunkTokens_v2.uss` | `--bg-panel`, `--slot-secondary`, `--space-12` |
| Unity UI Toolkit (v2 screens) | `Assets/UI/Styles/AirCroftScreens_v2.uss` | Semantic component & layout classes |

Units: Unity UI Toolkit reference pixels at `1920×1080` (`PanelSettings.asset` Scale With Screen Size, match `0.5`). Tested at `1920×1080` (16:9), `1280×800` (16:10), and `2560×1080` (21:9).

## Fonts

| Role | Family | Weights | Loading | Notes |
| --- | --- | --- | --- | --- |
| Display / Headings | Orbitron | SemiBold (600), Bold (700) | Bundled SDF (`Assets/UI/Fonts/Orbitron-*.asset`) | Titles, section headers, buttons, HUD big readouts |
| UI / Body | Chakra Petch | Regular (400), SemiBold (600), Bold (700) | Bundled SDF (`Assets/UI/Fonts/ChakraPetch-*.asset`) | Ability names, descriptions, roster rows, chat |
| Telemetry / Mono | JetBrains Mono | Medium (500), Bold (700) | Bundled SDF (`Assets/UI/Fonts/JetBrainsMono-*.asset`) | Key badges, stat values, timestamps, ports, tabular K/D |

No other font families permitted.

## Type scale

| Role | Class / Token | Size | Weight | Tracking | Usage |
| --- | --- | --- | --- | --- | --- |
| display | `.type-display` | 48px | Orbitron Bold | 5px | Main Menu `AIRCROFT` wordmark (once per screen) |
| title | `.type-title` | 26px | Orbitron Bold | 2.5px | Screen header title (`AIRCROFT // DEPLOYMENT BAY`) |
| h2 | `.type-h2` | 16px | Orbitron SemiBold | 1.5px | Section headings, modal titles, HUD hull readout |
| h3 | `.type-h3` | 15px | Chakra Petch Bold | 0.5px | Jet names, Inspector selected ability name, Respawn countdown |
| body | `.type-body` | 14px | Chakra Petch SemiBold | 0px | Ability card names, leaderboard rows, input text, roster callsigns |
| body-sm | `.type-body-sm` | 13px | Chakra Petch Regular | 0px | Ability descriptions, jet descriptions, comms feed lines |
| label | `.type-label` | 12px | JetBrains Mono Bold | 1px | Buttons, tabs, field labels, key badges, HUD slot status |
| micro | `.type-micro` | 11px | JetBrains Mono Medium/Bold | 0.8px | Stat chips, card key stat, metadata footer (**11px absolute floor**) |

## Color

### Surfaces & Neutrals

| Role | Token | Value | Usage |
| --- | --- | --- | --- |
| canvas | `--bg-canvas` | `#09060A` | Deep obsidian-plum backdrop & text on bright yellow CTA |
| panel | `--bg-panel` | `rgba(18, 9, 15, 0.94)` | Primary chamfered panels & modals |
| panel-glass | `--bg-panel-glass` | `rgba(14, 7, 12, 0.84)` | In-flight HUD corner wings & overlay scrim |
| card-idle | `--bg-card-idle` | `rgba(20, 12, 18, 0.92)` | Default ability/jet/stat card surface |
| card-hover | `--bg-card-hover` | `rgba(34, 21, 31, 0.96)` | Pointer hover card surface |
| card-selected | `--bg-card-selected` | `rgba(28, 22, 26, 0.98)` | Selected card surface (crisp dark base + bright 2px outline; never muddy olive) |
| input-bg | `--bg-input` | `rgba(10, 6, 10, 0.92)` | Text field fill |
| border-idle | `--border-idle` | `#3A2830` | Default hairline border for idle cards, inputs, dividers |
| border-subtle | `--border-subtle` | `rgba(198, 216, 228, 0.16)` | Hairline internal separators |
| text-primary | `--text-primary` | `#F2FAFF` | Primary copy & active titles |
| text-secondary | `--text-secondary` | `#C6D8E4` | Descriptions, secondary labels, field labels |
| text-muted | `--text-muted` | `#9AB0BE` | Metadata, inactive hints, open slots |
| text-on-accent | `--text-on-accent` | `#09060A` | Dark ink on solid yellow / cyan / crimson badges & primary CTAs |

### Semantic & Brand Accents

| Role | Token | Value | Usage |
| --- | --- | --- | --- |
| action-primary | `--accent-yellow` | `#FCEE09` | Solid primary CTA (Host, Start Match, Deploy, Resume), rank `#1`, SPC tactical slot |
| action-secondary | `--accent-cyan` | `#5EF6FF` | Secondary outlined actions, focus ring, RMB secondary slot, local pilot highlight |
| brand-danger | `--accent-crimson` | `#FF3B5C` | Brand outer panel edge rails, E ultimate slot, hull damage, destructive actions, errors |
| status-stealth | `--accent-teal` | `#14E6D2` | Spawn shield, stealth cloak banner |
| status-ready | `--status-ready` | `#2EE59D` | Ready/live indicators, positive confirmation |
| warning-amber | `--accent-amber` | `#FF9E2C` | Sunset sector swatch, heat warning |

### Unified Ability Slot Colors (Every Screen: Hangar, HUD, Respawn, Pause)

| Slot | Token | Color | Key |
| --- | --- | --- | --- |
| Basic Fire | `--slot-basic` | `#F2FAFF` (White) | `LMB` |
| Secondary Fire | `--slot-secondary` | `#5EF6FF` (Cyan) | `RMB` |
| Tactical Thrust | `--slot-tactical` | `#FCEE09` (Yellow) | `SPC` |
| Ultimate System | `--slot-ultimate` | `#FF3B5C` (Crimson) | `E` |

### Measured Contrast Pairs

| Pair | Ratio | Requirement |
| --- | --- | --- |
| `--text-primary` (`#F2FAFF`) on `--bg-card-idle` (`#140C12`) | 17.5:1 | ≥4.5:1 |
| `--text-secondary` (`#C6D8E4`) on `--bg-card-idle` (`#140C12`) | 12.6:1 | ≥4.5:1 |
| `--text-muted` (`#9AB0BE`) on `--bg-card-idle` (`#140C12`) | 8.4:1 | ≥4.5:1 |
| `--text-on-accent` (`#09060A`) on `--accent-yellow` (`#FCEE09`) | 17.2:1 | ≥4.5:1 |
| `--accent-cyan` (`#5EF6FF`) on `--bg-card-idle` (`#140C12`) | 14.8:1 | ≥4.5:1 |
| `--accent-crimson` (`#FF3B5C`) on `--bg-card-idle` (`#140C12`) | 5.6:1 | ≥4.5:1 |

State never relies on color alone: equipped/selected items pair a 2px slot-colored border with a top-left solid `✓ EQUIPPED` / `ACTIVE` badge; errors pair crimson border with explicit `[!]` prefix text; disabled buttons dim and explain why in copy.

## Spacing

Closed 4px scale: `0, 4, 8, 12, 16, 20, 24, 32, 48` (`--space-4` through `--space-48`).

- **Inside control (icon ↔ label, badge padding):** `8px` (`4px` compact)
- **Between sibling items in a group (ability cards, menu buttons, form fields):** `12px` (`10px` dense rows)
- **Between distinct sections / groups:** `20px`–`24px`
- **Container padding:** `24px` for primary panels/modals, `20px` for HUD corner wings (always ≥ inner gaps)
- **Screen-edge safe margin:** `24px` minimum on all sides at 16:9, 16:10, and 21:9

## Alignment and keylines

- All sibling groups use UI Toolkit flex layout containers (`flex-direction`, `margin` / gap rhythm); no hand-placed coordinates except HUD corner anchors and world-space markers.
- Buttons in a set share one height (`44px` standard, `48px` primary hero CTA, `36px` compact utility) and align to the container's left and right content edges.
- Form labels sit **above** inputs on the shared left keyline; inputs match the action button width.
- Leaderboard columns use fixed-width flex columns with right-aligned tabular numbers (`Kills`, `Deaths`, `K/D`).
- Text inside buttons/chips uses `-unity-text-align: middle-center` (or `middle-left` for stacked menus) with symmetric padding so cap height sits visually centered.

## Borders & Chamfers

- Primary panels/modals: `ChamferFrameElement` (`cut-size: 18–22`, `rail-width: 5–6`, `stroke-width: 1.5`).
- Idle cards/inputs: `1px solid --border-idle` (`#3A2830`) + subtle `3px` left accent rail when grouped.
- Selected / focused cards & controls: `2px solid <slot-or-accent-color>` + `5px` left rail.
- Corner radius: `0px` everywhere (sharp chamfered cyberpunk silhouette — intentional brand rule).

## Icons & Media

- **Ability glyphs:** `AbilityGlyphElement` (`Painter2D` vector set) at `24×24` in cards, `28×28` in HUD slots, `32×32` in telemetry inspector.
- **Jet chassis renders:** Studio-lit 3/4 top-view RGBA PNGs rendered from Blender (`Assets/UI/Sprites/Jets/jet_*.png`, `640×384`, 10% uniform internal margin, nose pointing right-forward).

## Components

### Buttons (`.btn-v2`)
- **Primary (`.btn-v2--primary`):** Solid `#FCEE09` fill, `#09060A` Orbitron Bold text, `48px` height (`44px` inside compact groups). One primary CTA per task region.
- **Secondary (`.btn-v2--secondary`):** Dark `#140C12` fill, `1px` `#5EF6FF` border, `5px` cyan left rail, `#5EF6FF` text, `44px` height.
- **Danger (`.btn-v2--danger`):** Dark fill, `1px` `#FF3B5C` border, `5px` crimson left rail, `#FF3B5C` text, `44px` height.
- **Ghost / Utility (`.btn-v2--ghost`):** Transparent dark surface, `#3A2830` hairline border, `#C6D8E4` text, `36px` height (Quit link, Back, Mute).
- **Disabled / Waiting (`.btn-v2--disabled`):** `#161015` fill, `#3A2830` border, `#7D8E9B` text, no hover scale.
- **Pending / Connecting (`.btn-v2--pending`):** Preserves button width, shows animated in-button progress bar + status label (`CONNECTING…`).

### Inputs (`.field-v2`)
- Label above in `.type-label` (`#C6D8E4`, never crimson unless error).
- Height `40px`, `#0A060A` fill, `1px` `#3A2830` border, `3px` `#5EF6FF` left accent on focus.
- Error state (`.field-v2--error`): crimson border + explicit inline error text below (`[!] PORT 7770 ALREADY IN USE`).

### Shared 4-Slot Deck Preview (`.deck-strip-v2`) & HUD Slot Range Footer (`.hud-slot-footer-v2`)
- Reusable 4-chip horizontal bar showing equipped `[LMB]`, `[RMB]`, `[SPC]`, `[E]` with unified slot color rails, `AbilityGlyphElement`, and ability name. Used in Hangar footer, Respawn modal, and Pause right column.
- In-Flight HUD cards (`118px` fixed height across all 4 slots) include a dedicated `20px` bottom telemetry footer (`.hud-slot-footer-v2`) for live target-lock range feedback matching `AirCroftUIController.UpdateAbilityDock`: `IN RANGE` (`--status-ready`), `ALIGN NOSE` (`--accent-yellow`), `OUT > <range>M` (`--accent-crimson`), `NO LOCK [MMB]` (`--text-muted`), and `NEXT LIFE: <ability>` (`--accent-cyan`).

## Motion

| Role | Duration | Easing | Properties |
| --- | --- | --- | --- |
| Press down | `75ms` | `ease-out-cubic` | `scale: 0.97`, fill step |
| Micro (hover/focus) | `110ms` | `ease-out-cubic` | `background-color`, `border-color`, `color`, `translate` |
| Small (selection/tab) | `160ms` | `ease-out-cubic` | `border-color`, `background-color`, `opacity` |
| Medium (modal/panel) | `220ms` | `ease-out-cubic` | `opacity`, `scale` (`0.97 → 1`) |

## Voice, Copy & Brand Exceptions

- **Tone:** Crisp tactical avionics — short uppercase headers, clear sentence-case descriptions.
- **Copy rule:** Remove redundant decoration that repeats nearby labels (no duplicate short codes on ability cards, no duplicate match-status banners, no duplicate K/D counters). Keep genuine operational hints (`[ESC] CHANGE LOADOUT`, `[T] TRANSMIT…`).
- **Intentional CP2077 brand exceptions:** `//` technical separators, Orbitron uppercase headers, chamfered edges, and subtle scanline/grid backdrop (`opacity ≤ 0.05`) are deliberate AirCroft art-direction choices, not generic template decoration.
