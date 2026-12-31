# Sprayer MkII

Whole-network Spray Gun painting for pipes, cables, and chutes in Stationeers, plus a craftable dual-can Spray Gun MkII.

## Features

- **Whole-network painting:** Spraying a pipe (including inline tanks), cable, or chute paints the connected network. Standalone tanks and attached devices are left alone. Hold **Shift** (configurable) for one segment.
- **Door painting:** Spraying a door paints the side you face. With two cans in Spray Gun MkII, primary paints the frame and secondary paints the door leaves. Supports vanilla, Delightful Diegetics, and Cozy Living doors.
- **Two-tone furniture:** With two cans in Spray Gun MkII, primary paints cushions, tabletops, or bedding and secondary paints the outer frame, shell, or base on vanilla chairs, sofas, booths, benches, tables, and beds. Single-can spraying acts as vanilla. Tabletops and seat/bed frames also support Cozy Living wood finishes alongside painted cushions, bedding, and frames.
- **Spray Gun MkII:** Tier 2 Tool Manufactory (10 Steel, 10 Silicon, 5 Electrum). Holds two cans side by side for striped runs. Body is paintable.
- **Can capacity and efficiency:** Scales paint can capacity (default `5x`, 100 hand sprays), fixes vanilla double-division on Spray Guns, and makes efficiency configurable (default `6x`, 600 sprays per `5x` can).
- **Modded networks:** Supports LibConstruct networks (e.g. ReVolt cable trays).
- **Save safe:** Safe to add or remove mid-save.

## Requirements

- [StationeersLaunchPad](https://github.com/StationeersLaunchPad/StationeersLaunchPad) and BepInEx 5.

## Configuration

Set in StationeersLaunchPad's mod config menu or `stationeers-sprayer-mkii.cfg`:

| Section | Key | Default | Description |
| --- | --- | --- | --- |
| `Paint Cans` | `CapacityMultiplier` | `5` | Paint can capacity multiplier (`1`-`100`). |
| `Spray Gun` | `Efficiency` | `6` | Spray Gun efficiency over hand spraying (`1`-`32`). |
| `Spray Gun` | `SinglePaintModifierKey` | `LeftShift` | Hold to paint one segment. |
| `Spray Gun` | `StripePattern` | `PPS` | Dual-can stripe pattern (`P`/`1` primary, `S`/`2` secondary; max 16 steps). |

## Building

Auto-detects Stationeers in standard Steam paths. Override with `STATIONEERS_DIR`, `-p:StationeersDirectory=...`, or `<StationeersDirectory>` in `SprayerMkII.props`.

```bash
dotnet build -c Release
./build.sh
```

`Assets/Build/`, `Assets/Raw/`, and `Assets/Source/` are derived from vanilla meshes and gitignored. Convert `Assets/Source/` into `Assets/Build/` (`.glb.gz`/`.dds.gz`) with `./build.sh --assets`; built assets auto-embed into the DLL and load via `EmbeddedAssetPack`. Without them, Spray Gun MkII falls back to the vanilla mesh with twin slots.

## Cross-Mod API

`SprayerMkII.SprayerMkIIApi` (`ApiVersion = 4`) exposes `IsMkII`, `GetSecondarySprayCan`, `TryGetSprayCans`, `GetEffectiveEfficiency`, `IsSinglePaintModifierHeld`, `GetSinglePaintModifierKey`, `TryConsumeSprayCan`, `RegisterCanValidator`/`UnregisterCanValidator`, `RegisterFurniturePrimaryOverride`/`UnregisterFurniturePrimaryOverride`, `RegisterFurnitureSecondaryOverride`/`UnregisterFurnitureSecondaryOverride`, `RegisterFurniturePaintListener`/`UnregisterFurniturePaintListener`, `RegisterFurnitureSecondaryPaintListener`/`UnregisterFurnitureSecondaryPaintListener`, and `NotifyFurnitureVisualsChanged` using standard BCL, Unity, and game types for direct or reflection-based integration.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). AI tools are used for C# coding assistance only; design, review, and in-game testing are human-led. No AI-generated art, models, or audio.

## Credits & Licence

Based on [stationeers-example-mod](https://github.com/aproposmath/stationeers-example-mod) by aproposmath. [MIT License](LICENSE).
