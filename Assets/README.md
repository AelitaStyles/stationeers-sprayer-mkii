# Assets

`Assets/Build/` (`SprayerMkII.glb.gz`, `colours.dds.gz`), `Assets/Raw/`, and `Assets/Source/` are derived from Stationeers' vanilla Spray Gun mesh and gitignored.

- Run `./build.sh --assets` to convert `Assets/Source/` into runtime assets under `Assets/Build/`.
- Any `.glb.gz`/`.glb`, `.dds.gz`/`.dds`/`.png`, or `.wav` files under `Assets/Build/` auto-embed into `SprayerMkII.dll` as `SprayerMkII.Assets.<RelativePath>` and load via `EmbeddedAssetPack`.
- If absent, the build still succeeds and Spray Gun MkII falls back to the vanilla mesh with twin paint can slots.
