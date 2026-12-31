# Assets

`Assets/Build/`, `Assets/Raw/`, and `Assets/Source/` are derived from Stationeers' vanilla meshes and gitignored.

- Run `./build.sh --assets` to convert `Assets/Source/` into runtime assets under `Assets/Build/`.
- Any `.glb.gz`/`.glb`, `.dds.gz`/`.dds`/`.png`, or `.wav` files under `Assets/Build/` auto-embed into `SprayerMkII.dll` as `SprayerMkII.Assets.<RelativePath>` and load via `EmbeddedAssetPack`.

## Built Assets (`Assets/Build/`)

- `SprayerMkII.glb.gz` and `colours.dds.gz`: Dual-can Spray Gun MkII body mesh and colour atlas. If absent, the build still succeeds and Spray Gun MkII falls back to the vanilla Spray Gun mesh with twin paint can slots.
- `Doors/*.glb.gz` (12 readable door meshes loaded by `DoorMeshAssetLoader` only when a vanilla door renderer's mesh has `isReadable == false`, preserving custom frames from mods such as Delightful Diegetics and Cozy Living):
  - `StructureAirlockGate.glb.gz`
  - `StructureAirlockWide.glb.gz`
  - `StructureFuselageDoorsDual.glb.gz`
  - `StructureInteriorDoorGlass.glb.gz`
  - `StructureInteriorDoorPadded.glb.gz`
  - `StructureInteriorDoorPaddedThin.glb.gz`
  - `StructureInteriorDoorTriangle.glb.gz`
  - `StructureLargeHangerDoor.glb.gz`
  - `StructureManualFloorHatch.glb.gz`
  - `StructureManualHatch.glb.gz`
  - `StructureMediumHangerDoor.glb.gz`
  - `StructureRobotArmDoor.glb.gz`
- `Furniture/*.glb.gz` (24 readable seat, bed, and table meshes loaded by `FurnitureMeshAssetLoader` when a vanilla furniture mesh has `isReadable == false`):
  - Seats: `StructureChairRectangleDouble`, `StructureChairRectangleSingle`, `StructureChairBoothMiddle`, `StructureChairBoothCornerLeft`, `StructureChairThickDouble`, `StructureChairThickSingle`, `StructureChairBacklessDouble`, `StructureChairBacklessSingle`, `StructureFlatBench`, `StructureAngledBench`, `StructureCrewModuleChair`
  - Beds: `StructureSingleBed`, `StructureBlockBed`
  - Tables: `KitchenTableShort`, `KitchenTableTall`, `KitchenTableSimpleShort`, `KitchenTableSimpleTall`, `StructureSmallTableBacklessDouble`, `StructureSmallTableBacklessSingle`, `StructureSmallTableDinnerSingle`, `StructureSmallTableRectangleDouble`, `StructureSmallTableRectangleSingle`, `StructureSmallTableThickDouble`, `StructureSmallTableThickSingle`
