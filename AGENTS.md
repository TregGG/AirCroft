# AirCroft Project Workflow Rules

- **Plan first, always:** Before editing code, prefabs, assets, or scenes, align on a clear plan with the user first.
- **One phase at a time:** Implement one agreed phase, verify it cleanly, and then plan the next phase before doing any implementation work for it.
- **Modularity:** Keep flight physics, networking (`FishNet`), aircraft stats (`ScriptableObject`), and abilities/weapons cleanly decoupled.
- **Cross-Platform Release Packaging:** Whenever packaging a release from `Builds/Windows/`, always produce **both** a POSIX-compliant `.zip` (forward slashes `/` only via `.NET ZipArchive`, never PowerShell `Compress-Archive` which writes `\` and breaks Linux/Arch extraction; wrapped in an `AirCroft/` folder) **and** a `.tar.gz` (`tar.exe -czf`), excluding `*_DoNotShip*` folders and verifying `0` backslash entries.
