# Assets

`sprayermkii.assets`, `Assets/Build/` (`SprayerMkII.fbx`, `colours.png`), `Assets/Raw/`, and `Assets/Source/` are derived from Stationeers' vanilla Spray Gun mesh and gitignored.

- Run `./build.sh --assets` to pack `Assets/Build/` into `Assets/sprayermkii.assets`.
- If `Assets/sprayermkii.assets` is present at build time, it is embedded into the DLL.
- If absent, the build still succeeds and Spray Gun MkII falls back to the vanilla mesh with twin paint can slots.
