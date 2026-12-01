# Sprayer MkII

Adds whole-network painting for pipes, cables, and chutes in Stationeers, plus a craftable two-can Spray Gun MkII.

## Features

- **Whole-network painting:** Spraying a pipe (including inline tanks), cable, or chute paints the connected network. Standalone tanks and attached devices are left alone. Hold **Shift** (configurable) for a single segment.
- **Spray Gun MkII:** Tier 2 Tool Manufactory (10 Steel, 10 Silicon, 5 Electrum). Holds primary and secondary cans side by side to paint repeating stripes. Body is paintable.
- **Bigger paint cans:** Scales spray paint can capacity (default `5x`, 100 sprays by hand).
- **Fixed Spray Gun efficiency:** Fixes vanilla double-division and makes efficiency configurable (default `6x`, 600 sprays per `5x` can).
- **Modded networks:** Supports LibConstruct networks (e.g. ReVolt cable trays).
- **Save safe:** Safe to add or remove mid-save.

## Requirements

- [StationeersLaunchPad](https://github.com/StationeersLaunchPad/StationeersLaunchPad) and BepInEx 5.

## Configuration

Editable in StationeersLaunchPad's mod config menu or `stationeers-sprayer-mkii.cfg`:

| Section | Key | Default | Description |
| --- | --- | --- | --- |
| `Paint Cans` | `CapacityMultiplier` | `5` | Paint can capacity multiplier (`1`-`100`). |
| `Spray Gun` | `Efficiency` | `6` | Spray Gun efficiency multiplier over hand spraying (`1`-`32`). |
| `Spray Gun` | `SinglePaintModifierKey` | `LeftShift` | Hold while spraying to paint a single segment. |
| `Spray Gun` | `StripePattern` | `PPS` | Dual-can stripe pattern (`P`/`1` primary, `S`/`2` secondary; max 16 steps). |

## Building

Auto-detects Stationeers in standard Steam directories. Override via `STATIONEERS_DIR`, `-p:StationeersDirectory=...`, or `<StationeersDirectory>` in `SprayerMkII.props`.

```bash
dotnet build -c Release
./deploy.sh
```

`Assets/sprayermkii.assets` and `Assets/Source/` are derived from vanilla meshes and gitignored. Without the bundle, Spray Gun MkII falls back to the vanilla mesh with twin slots.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). AI tools are used for C# coding assistance only; design, review, and in-game testing are human-led. No AI-generated art, models, or audio.

## Credits & Licence

Based on [stationeers-example-mod](https://github.com/aproposmath/stationeers-example-mod) by aproposmath. [MIT License](LICENSE).
