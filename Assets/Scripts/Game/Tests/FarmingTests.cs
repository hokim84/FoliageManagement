using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PWTA.MapTool;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.Game
{
    public sealed class FarmingTests
    {
        private sealed class FakeAreaRule : IFarmAreaRule
        {
            private readonly Func<Vector3, FarmabilityReason> evaluate;
            public FakeAreaRule(Func<Vector3, FarmabilityReason> evaluate) => this.evaluate = evaluate;
            public FarmabilityReason Evaluate(Vector3 center, float tileSize) => evaluate(center);
        }

        private static void WithWorld(Action<GameWorld> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                world = GameWorld.Create();
                world.Characters.Anchor = new GameObject("Anchor").transform;
                test(world);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void WorldToCellAndCellToWorldSnapConsistently()
        {
            WithWorld(world =>
            {
                FarmManager farm = world.Farm;
                var cell = farm.WorldToCell(new Vector3(3.1f, 0f, -1.6f));
                Vector3 center = farm.CellToWorld(cell);
                Assert.That(farm.WorldToCell(center), Is.EqualTo(cell));
            });
        }

        [Test]
        public void AreaRuleBlocksNonFarmableCells()
        {
            WithWorld(world =>
            {
                FarmManager farm = world.Farm;
                farm.AreaRule = new FakeAreaRule(p => p.x < 0f ? FarmabilityReason.SteepSlope : FarmabilityReason.Farmable);

                Vector2Int blocked = farm.WorldToCell(new Vector3(-3f, 0f, 0f));
                Vector2Int open = farm.WorldToCell(new Vector3(3f, 0f, 0f));

                Assert.That(farm.EvaluateCell(blocked), Is.EqualTo(FarmabilityReason.SteepSlope));
                Assert.That(farm.ResolvePrimaryAction(blocked), Is.EqualTo(FarmActionKind.None));
                Assert.That(farm.TryPlant(blocked, farm.Crops[0]), Is.False);

                Assert.That(farm.EvaluateCell(open), Is.EqualTo(FarmabilityReason.Farmable));
                Assert.That(farm.ResolvePrimaryAction(open), Is.EqualTo(FarmActionKind.Clear));
                Assert.That(farm.TryClear(open), Is.True);
                Assert.That(farm.ResolvePrimaryAction(open), Is.EqualTo(FarmActionKind.Plant));
                Assert.That(farm.TryPlant(open, farm.Crops[0]), Is.True);
            });
        }

        [Test]
        public void CropLifecyclePlantWaterGrowHarvestAndPull()
        {
            WithWorld(world =>
            {
                FarmManager farm = world.Farm;
                CropDefinition crop = CropDefinition.CreateRuntime(
                    "FastRadish", growSeconds: 10f, harvestCount: 3, itemValue: 7,
                    Color.magenta, Color.magenta, PrimitiveType.Sphere, 0.5f,
                    dryGrowthRate: 0.2f, moistureDuration: 5f);
                try
                {
                    var cell = new Vector2Int(2, 3);
                    Assert.That(farm.TryPlant(cell, crop), Is.True);
                    Assert.That(farm.TileCount, Is.EqualTo(1));
                    Assert.That(farm.PlantedCount, Is.EqualTo(1));
                    Assert.That(farm.ResolvePrimaryAction(cell), Is.EqualTo(FarmActionKind.Water));

                    // Dry growth: 5s * 0.2 / 10s = 0.10 (still Seed)
                    world.Tick(5f);
                    Assert.That(farm.TryGetTile(cell, out IFarmTile tile), Is.True);
                    Assert.That(tile.GrowthProgress, Is.EqualTo(0.1f).Within(0.01f));
                    Assert.That(tile.Stage, Is.EqualTo(CropStage.Seed));
                    Assert.That(tile.Watered, Is.False);

                    // Water and advance 5s: grows by 0.5 -> total 0.6 (Growing), moisture expires at 5s
                    Assert.That(farm.TryWater(cell), Is.True);
                    Assert.That(tile.Watered, Is.True);
                    Assert.That(farm.ResolvePrimaryAction(cell), Is.EqualTo(FarmActionKind.None));
                    world.Tick(5f);
                    Assert.That(tile.GrowthProgress, Is.EqualTo(0.6f).Within(0.02f));
                    Assert.That(tile.Stage, Is.EqualTo(CropStage.Growing));
                    Assert.That(tile.Watered, Is.False);

                    // Water again and advance 4.5s -> Mature
                    Assert.That(farm.TryWater(cell), Is.True);
                    world.Tick(4.5f);
                    Assert.That(tile.IsMature, Is.True);
                    Assert.That(tile.Stage, Is.EqualTo(CropStage.Mature));
                    Assert.That(farm.MatureCount, Is.EqualTo(1));
                    Assert.That(farm.ResolvePrimaryAction(cell), Is.EqualTo(FarmActionKind.Harvest));

                    // Harvest drops items into ItemManager and leaves empty tilled soil
                    Assert.That(farm.TryHarvest(cell), Is.True);
                    Assert.That(farm.HarvestedCount, Is.EqualTo(1));
                    Assert.That(farm.PlantedCount, Is.EqualTo(0));
                    Assert.That(farm.MatureCount, Is.EqualTo(0));
                    Assert.That(world.Items.ItemsOnGround, Is.EqualTo(3));
                    Assert.That(tile.HasCrop, Is.False);
                    Assert.That(farm.ResolvePrimaryAction(cell), Is.EqualTo(FarmActionKind.Plant));

                    // Pull on empty tilled soil removes the plot
                    Assert.That(farm.TryPull(cell), Is.True);
                    Assert.That(farm.TileCount, Is.EqualTo(0));
                    Assert.That(farm.TryGetTile(cell, out _), Is.False);
                }
                finally
                {
                    GameWorld.Remove(crop);
                }
            });
        }

        [Test]
        public void PullUprootsImmatureCropFirstThenClearsSoil()
        {
            WithWorld(world =>
            {
                FarmManager farm = world.Farm;
                var cell = new Vector2Int(0, 0);
                Assert.That(farm.TryPlant(cell, farm.Crops[0]), Is.True);

                // First pull uproots the crop, keeping tilled soil
                Assert.That(farm.TryPull(cell), Is.True);
                Assert.That(farm.TryGetTile(cell, out IFarmTile tile), Is.True);
                Assert.That(tile.HasCrop, Is.False);
                Assert.That(farm.PlantedCount, Is.EqualTo(0));

                // Second pull clears the tilled soil
                Assert.That(farm.TryPull(cell), Is.True);
                Assert.That(farm.TileCount, Is.EqualTo(0));
            });
        }

        [Test]
        public void PlayerModeSwitchingBlocksShootingAndAllowsFarming()
        {
            WithWorld(world =>
            {
                var go = new GameObject("TestPlayer");
                var player = go.AddComponent<Player>();
                world.Characters.Add(player);
                try
                {
                    Assert.That(player.Mode, Is.EqualTo(PlayerMode.Combat));
                    Assert.That(player.Shoot(), Is.True, "can shoot in Combat mode");

                    player.SetMode(PlayerMode.Farming);
                    Assert.That(player.Mode, Is.EqualTo(PlayerMode.Farming));
                    Assert.That(player.Shoot(), Is.False, "shooting is disabled in Farming mode");

                    player.SetMode(PlayerMode.Combat);
                    Assert.That(player.Mode, Is.EqualTo(PlayerMode.Combat));
                }
                finally
                {
                    GameWorld.Remove(go);
                }
            });
        }

        [Test]
        public void MainCharacterControllerHasFarmingStatesAndTriggers()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(MainCharacterSetup.ControllerPath);
            Assert.That(controller, Is.Not.Null, "MainCharacter.controller exists");

            var paramNames = controller.parameters.Select(p => p.name).ToHashSet();
            Assert.That(paramNames, Does.Contain(PlayerBody.PlantTreeParameter));
            Assert.That(paramNames, Does.Contain(PlayerBody.WateringParameter));
            Assert.That(paramNames, Does.Contain(PlayerBody.PullPlantParameter));
            Assert.That(paramNames, Does.Contain(PlayerBody.CancelFarmActionParameter));

            AnimatorStateMachine locomotion = controller.layers
                .First(layer => layer.name == PlayerBody.LocomotionLayer).stateMachine;
            var stateNames = locomotion.states.Select(s => s.state.name).ToHashSet();
            Assert.That(stateNames, Does.Contain(PlayerBody.PlantTreeState));
            Assert.That(stateNames, Does.Contain(PlayerBody.WateringState));
            Assert.That(stateNames, Does.Contain(PlayerBody.PullPlantState));
        }

        [Test]
        public void FarmZoneRestrictsFarmabilityToZoneBounds()
        {
            WithWorld(world =>
            {
                var zoneGo = new GameObject("TestFarmZone");
                zoneGo.transform.position = new Vector3(10f, 0f, 10f);
                var zone = zoneGo.AddComponent<FarmZone>();
                zone.Size = new Vector2(6f, 6f);
                world.Farm.RegisterZone(zone);
                try
                {
                    Vector2Int inside = world.Farm.WorldToCell(new Vector3(10f, 0f, 10f));
                    Vector2Int outside = world.Farm.WorldToCell(new Vector3(25f, 0f, 25f));

                    Assert.That(world.Farm.EvaluateCell(inside), Is.EqualTo(FarmabilityReason.Farmable));
                    Assert.That(world.Farm.ResolvePrimaryAction(inside), Is.EqualTo(FarmActionKind.Clear));

                    Assert.That(world.Farm.EvaluateCell(outside), Is.EqualTo(FarmabilityReason.OutsideZone));
                    Assert.That(world.Farm.ResolvePrimaryAction(outside), Is.EqualTo(FarmActionKind.None));
                    Assert.That(world.Farm.TryClear(outside), Is.False);
                }
                finally
                {
                    GameWorld.Remove(zoneGo);
                }
            });
        }

        [Test]
        public void ClearingRemovesClearableGridPrefabObjectsAndPreservesBuildings()
        {
            WithWorld(world =>
            {
                var mapGo = new GameObject("TestMap");
                mapGo.AddComponent<MapTerrainRoot>();
                var objectRoot = mapGo.AddComponent<MapObjectRoot>();
                var index = ScriptableObject.CreateInstance<MapObjectIndex>();
                var propGo = new GameObject("CrateProp");
                var buildingGo = new GameObject("HouseBuilding");
                try
                {
                    Vector2Int propCell = new Vector2Int(2, 2);
                    Vector3 propPos = world.Farm.CellToWorld(propCell);
                    Vector2Int buildingCell = new Vector2Int(6, 6);
                    Vector3 buildingPos = world.Farm.CellToWorld(buildingCell);

                    var records = new List<MapObjectRecord>
                    {
                        new MapObjectRecord
                        {
                            sourceKey = "prop:crate-1", source = MapNavSource.Placement, kind = MapNavKind.Prop,
                            label = "Crate", position = propPos, partStart = 0, partCount = 1,
                        },
                        new MapObjectRecord
                        {
                            sourceKey = "bldg:house-1", source = MapNavSource.Placement, kind = MapNavKind.Building,
                            label = "House", position = buildingPos, partStart = 1, partCount = 1,
                        },
                    };
                    var parts = new List<MapNavOccupant>
                    {
                        new MapNavOccupant
                        {
                            kind = MapNavKind.Prop, shape = MapNavShape.Circle, source = MapNavSource.Placement,
                            blocks = true, center = new Vector2(propPos.x, propPos.z), halfExtents = new Vector2(0.4f, 0.4f),
                            sourceKey = "prop:crate-1",
                        },
                        new MapNavOccupant
                        {
                            kind = MapNavKind.Building, shape = MapNavShape.Circle, source = MapNavSource.Placement,
                            blocks = true, center = new Vector2(buildingPos.x, buildingPos.z), halfExtents = new Vector2(0.5f, 0.5f),
                            sourceKey = "bldg:house-1",
                        },
                    };
                    index.SetBakedData(records, parts, new Rect(-20, -20, 60, 60));
                    objectRoot.SetBakedData(index, new UnityEngine.Object[] { propGo, buildingGo });
                    world.Farm.ObjectRoot = objectRoot;

                    Assert.That(world.Farm.TryClear(propCell), Is.True);
                    Assert.That(index.IsActive(0), Is.False, "prop removed from navigation index");
                    Assert.That(propGo.activeSelf, Is.False, "prop scene GameObject deactivated");
                    Assert.That(world.Farm.RemovedObjectKeys, Does.Contain("prop:crate-1"));

                    // Building must remain active even if TryClear is called on its cell
                    world.Farm.TryClear(buildingCell);
                    Assert.That(index.IsActive(1), Is.True, "building stays active in index");
                    Assert.That(buildingGo.activeSelf, Is.True, "building GameObject stays active");

                    // ResetSavedState restores the deactivated prop in both index and scene
                    world.Farm.ResetSavedState();
                    Assert.That(index.IsActive(0), Is.True, "prop restored in index");
                    Assert.That(propGo.activeSelf, Is.True, "prop GameObject restored");
                }
                finally
                {
                    GameWorld.Remove(propGo);
                    GameWorld.Remove(buildingGo);
                    GameWorld.Remove(mapGo);
                    GameWorld.Remove(index);
                }
            });
        }

        [Test]
        public void TerrainVegetationClearerClearsDetailsAndGroundCoverAndRestores()
        {
            var terrainGo = new GameObject("TestTerrain");
            var terrain = terrainGo.AddComponent<Terrain>();
            var data = new TerrainData
            {
                heightmapResolution = 33,
                size = new Vector3(32f, 10f, 32f),
            };
            data.SetDetailResolution(32, 8);
            var grassTex = new Texture2D(2, 2);
            var bushPrefab = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            GameWorld.Remove(bushPrefab.GetComponent<Collider>());
            var tallTreePrefab = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tallTreePrefab.transform.localScale = new Vector3(1f, 5f, 1f);
            try
            {
                data.detailPrototypes = new[] { new DetailPrototype { prototypeTexture = grassTex } };
                var density = new int[32, 32];
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                        density[y, x] = 4;
                data.SetDetailLayer(0, 0, 0, density);

                data.treePrototypes = new[]
                {
                    new TreePrototype { prefab = bushPrefab },
                    new TreePrototype { prefab = tallTreePrefab },
                };
                data.SetTreeInstances(new[]
                {
                    // Ground-cover bush at (4.5, 4.5)
                    new TreeInstance { prototypeIndex = 0, position = new Vector3(4.5f / 32f, 0f, 4.5f / 32f), widthScale = 1, heightScale = 1 },
                    // Tall pine tree at (4.5, 4.5)
                    new TreeInstance { prototypeIndex = 1, position = new Vector3(4.5f / 32f, 0f, 4.5f / 32f), widthScale = 1, heightScale = 1 },
                    // Ground-cover bush outside cleared rect at (20, 20)
                    new TreeInstance { prototypeIndex = 0, position = new Vector3(20f / 32f, 0f, 20f / 32f), widthScale = 1, heightScale = 1 },
                }, false);
                terrain.terrainData = data;

                var clearer = new TerrainVegetationClearer(new[] { terrain });
                var clearRect = new Rect(3f, 3f, 3f, 3f);

                Assert.That(clearer.HasVegetation(clearRect), Is.True);
                VegetationClearResult result = clearer.ClearArea(clearRect);
                Assert.That(result.DetailCellsCleared, Is.GreaterThan(0));
                Assert.That(result.TreesRemoved, Is.EqualTo(1), "only the ground-cover bush inside the rect is removed");
                Assert.That(data.treeInstanceCount, Is.EqualTo(2));
                Assert.That(data.GetDetailLayer(4, 4, 1, 1, 0)[0, 0], Is.EqualTo(0));
                Assert.That(data.GetDetailLayer(20, 20, 1, 1, 0)[0, 0], Is.EqualTo(4), "outside detail grass untouched");

                // Explicit tree index removal uses the original snapshot index (1 = tall tree) without drift
                VegetationClearResult explicitResult = clearer.ClearArea(clearRect, new[] { 1 }, clearGroundCoverTrees: false);
                Assert.That(explicitResult.TreesRemoved, Is.EqualTo(1));
                Assert.That(data.treeInstanceCount, Is.EqualTo(1));

                // Restore puts back all details and trees
                clearer.Restore();
                Assert.That(data.treeInstanceCount, Is.EqualTo(3));
                Assert.That(data.GetDetailLayer(4, 4, 1, 1, 0)[0, 0], Is.EqualTo(4));
            }
            finally
            {
                GameWorld.Remove(terrainGo);
                GameWorld.Remove(data);
                GameWorld.Remove(grassTex);
                GameWorld.Remove(bushPrefab);
                GameWorld.Remove(tallTreePrefab);
            }
        }

        [Test]
        public void FarmStateSavesAndRestoresClearedCellsObjectsAndCrops()
        {
            var store = new InMemoryFarmSaveStore();
            var cell = new Vector2Int(3, 4);

            WithWorld(world =>
            {
                world.Farm.SaveStore = store;
                Assert.That(world.Farm.TryClear(cell), Is.True);
                Assert.That(world.Farm.TryPlant(cell, world.Farm.Crops[1]), Is.True);
                Assert.That(world.Farm.TryWater(cell), Is.True);
                world.Tick(5f);
                world.Farm.SaveState();
            });

            WithWorld(world =>
            {
                world.Farm.SaveStore = store;
                Assert.That(world.Farm.TryLoadSavedState(), Is.True);
                Assert.That(world.Farm.IsCleared(cell), Is.True);
                Assert.That(world.Farm.TryGetTile(cell, out IFarmTile restored), Is.True);
                Assert.That(restored.HasCrop, Is.True);
                Assert.That(restored.Crop.DisplayName, Is.EqualTo("Corn"));
                Assert.That(restored.GrowthProgress, Is.GreaterThan(0.2f));
                Assert.That(restored.Moisture, Is.GreaterThan(0.5f));
            });
        }

        [Test]
        public void DistantManualBlockWithWideBoundsDoesNotBlockFarmZone()
        {
            var index = ScriptableObject.CreateInstance<MapObjectIndex>();
            var grid = ScriptableObject.CreateInstance<MapNavigationGrid>();
            try
            {
                // One Manual block record with two parts at opposite corners (0,0) and (40,40),
                // giving it a huge AABB covering (20,20) even though neither part is near (20,20).
                var records = new List<MapObjectRecord>
                {
                    new MapObjectRecord
                    {
                        sourceKey = "manual:0,0", source = MapNavSource.Manual, kind = MapNavKind.Manual,
                        label = "Manual block", position = new Vector3(0, 0, 0), partStart = 0, partCount = 2,
                    },
                };
                var parts = new List<MapNavOccupant>
                {
                    new MapNavOccupant
                    {
                        kind = MapNavKind.Manual, shape = MapNavShape.Box, source = MapNavSource.Manual,
                        blocks = true, center = new Vector2(0, 0), halfExtents = new Vector2(0.5f, 0.5f),
                        sourceKey = "manual:0,0",
                    },
                    new MapNavOccupant
                    {
                        kind = MapNavKind.Manual, shape = MapNavShape.Box, source = MapNavSource.Manual,
                        blocks = true, center = new Vector2(40, 40), halfExtents = new Vector2(0.5f, 0.5f),
                        sourceKey = "manual:0,0",
                    },
                };
                index.SetBakedData(records, parts, new Rect(-5, -5, 50, 50));

                // Coarse QueryRect at (20,20) matches the wide AABB, while exact Distance is ~27.8 m.
                var hits = new List<int>();
                index.QueryRect(new Rect(19.25f, 19.25f, 1.5f, 1.5f), hits, MapNavKind.All);
                Assert.That(hits.Count, Is.EqualTo(1), "wide AABB matches QueryRect");
                Assert.That(index.Distance(hits[0], new Vector2(20f, 20f)), Is.GreaterThan(10f), "actual part distance is far");
            }
            finally
            {
                GameWorld.Remove(index);
                GameWorld.Remove(grid);
            }
        }

        [Test]
        public void EnemyWalkingOverPlantedTileDestroysCropAndKeepsSoil()
        {
            WithWorld(world =>
            {
                var cell = new Vector2Int(2, 2);
                Assert.That(world.Farm.TryClear(cell), Is.True);
                Assert.That(world.Farm.TryPlant(cell, world.Farm.Crops[0]), Is.True);
                Assert.That(world.Farm.PlantedCount, Is.EqualTo(1));

                CropDefinition destroyedCrop = null;
                Monster trampler = null;
                world.Farm.CropDestroyed += (_, crop, monster) =>
                {
                    destroyedCrop = crop;
                    trampler = monster;
                };

                TestMonsters.Spawn(world, 1, health: 10);
                Monster enemy = world.Monsters.All[world.Monsters.All.Count - 1];
                enemy.transform.position = world.Farm.CellToWorld(cell);

                world.Tick(0.05f);

                Assert.That(world.Farm.TrampledCount, Is.EqualTo(1));
                Assert.That(world.Farm.PlantedCount, Is.EqualTo(0));
                Assert.That(destroyedCrop, Is.EqualTo(world.Farm.Crops[0]));
                Assert.That(trampler, Is.SameAs(enemy));
                Assert.That(world.Farm.TryGetTile(cell, out IFarmTile tile), Is.True, "tilled soil remains for replanting");
                Assert.That(tile.HasCrop, Is.False);
                Assert.That(world.Farm.ResolvePrimaryAction(cell), Is.EqualTo(FarmActionKind.Plant));
            });
        }

        [Test]
        public void ReloadingSavedFarmStateClearsTerrainGrassAgain()
        {
            var store = new InMemoryFarmSaveStore();
            var terrainGo = new GameObject("ReloadTestTerrain");
            var terrain = terrainGo.AddComponent<Terrain>();
            var data = new TerrainData { heightmapResolution = 33, size = new Vector3(32f, 10f, 32f) };
            data.SetDetailResolution(32, 8);
            var grassTex = new Texture2D(2, 2);
            try
            {
                data.detailPrototypes = new[] { new DetailPrototype { prototypeTexture = grassTex } };
                var density = new int[32, 32];
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                        density[y, x] = 5;
                data.SetDetailLayer(0, 0, 0, density);
                terrain.terrainData = data;

                var cell = new Vector2Int(3, 3); // world center (5.25, 5.25)

                // Session 1: clear cell, save, and shut down (restoring terrain grass)
                WithWorld(world =>
                {
                    world.Farm.SaveStore = store;
                    world.Farm.VegetationClearer = new TerrainVegetationClearer(new[] { terrain });
                    Assert.That(world.Farm.TryClear(cell), Is.True);
                    Assert.That(data.GetDetailLayer(5, 5, 1, 1, 0)[0, 0], Is.EqualTo(0), "grass cleared in session 1");
                    world.Farm.SaveState();
                });

                // After Shutdown, source terrain grass is restored
                Assert.That(data.GetDetailLayer(5, 5, 1, 1, 0)[0, 0], Is.EqualTo(5), "source terrain restored after session 1");

                // Session 2: load saved state -> grass on cleared cell must be removed again
                WithWorld(world =>
                {
                    world.Farm.SaveStore = store;
                    world.Farm.VegetationClearer = new TerrainVegetationClearer(new[] { terrain });
                    Assert.That(world.Farm.TryLoadSavedState(), Is.True);
                    Assert.That(data.GetDetailLayer(5, 5, 1, 1, 0)[0, 0], Is.EqualTo(0), "grass cleared again on reload");
                    Assert.That(data.GetDetailLayer(20, 20, 1, 1, 0)[0, 0], Is.EqualTo(5), "uncleared grass untouched");
                });
            }
            finally
            {
                GameWorld.Remove(terrainGo);
                GameWorld.Remove(data);
                GameWorld.Remove(grassTex);
            }
        }

        [Test]
        public void ClearingMarksFarmlandSurfaceOnNavigationGridAndResetsCleanly()
        {
            var grid = ScriptableObject.CreateInstance<MapNavigationGrid>();
            const int w = 20, d = 20;
            int count = w * d;
            grid.SetBakedData(new MapNavBakeData
            {
                origin = Vector3.zero,
                cellSize = 0.5f,
                width = w,
                depth = d,
                terrainSize = new Vector2(w * 0.5f, d * 0.5f),
                heights = new float[count],
                slopes = new byte[count],
                edgeSlopeEast = new byte[count],
                edgeSlopeNorth = new byte[count],
                surfaces = new byte[count],
                cover = new byte[count],
                holes = new byte[count],
                profiles = new List<MapNavProfile> { MapNavProfile.Character() },
            });

            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                world = GameWorld.Create(new WorldGround(grid, grid.DefaultProfile, null));
                var cell = new Vector2Int(2, 2); // world [3.0..4.5] x [3.0..4.5]
                Vector3 center = world.Farm.CellToWorld(cell);
                Vector3 outside = new Vector3(8.25f, 0f, 8.25f);

                Assert.That(grid.SurfaceAt(center), Is.EqualTo(MapNavSurface.Ground));
                Assert.That(world.Farm.TryClear(cell), Is.True);
                Assert.That(grid.SurfaceAt(center), Is.EqualTo(MapNavSurface.Farmland));
                Assert.That(grid.SurfaceAt(outside), Is.EqualTo(MapNavSurface.Ground));

                // Lookup by navigation grid cell returns matching farmland info
                Assert.That(grid.TryGetCell(center, out int nx, out int nz), Is.True);
                Assert.That(world.Farm.TryGetCellInfoAtNavCell(nx, nz, out FarmCellInfo info), Is.True);
                Assert.That(info.Cell, Is.EqualTo(cell));
                Assert.That(info.IsCleared, Is.True);
                Assert.That(info.NeededAction, Is.EqualTo(FarmActionKind.Plant));

                // Reset reverts the runtime surface override back to baked Ground
                world.Farm.ResetSavedState();
                Assert.That(grid.SurfaceAt(center), Is.EqualTo(MapNavSurface.Ground));
            }
            finally
            {
                world?.Shutdown();
                GameWorld.Remove(grid);
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void FarmLookupProvidesCropStateAndNearestWorkForAI()
        {
            WithWorld(world =>
            {
                IFarmLookup lookup = world.Farm;
                var dryCell = new Vector2Int(1, 1);
                var matureCell = new Vector2Int(4, 1);
                var emptyPlotCell = new Vector2Int(2, 2);

                CropDefinition fastCrop = CropDefinition.CreateRuntime(
                    "AITestCrop", growSeconds: 2f, harvestCount: 1, itemValue: 5,
                    Color.yellow, Color.yellow, PrimitiveType.Sphere, 0.5f, dryGrowthRate: 0.5f, moistureDuration: 5f);
                try
                {
                    Assert.That(world.Farm.TryClear(emptyPlotCell), Is.True);
                    Assert.That(world.Farm.TryPlant(dryCell, fastCrop), Is.True);
                    Assert.That(world.Farm.TryPlant(matureCell, fastCrop), Is.True);
                    Assert.That(world.Farm.TryWater(matureCell), Is.True);
                    world.Tick(2.5f); // matureCell reaches Mature; dryCell is still growing & dry

                    FarmCellInfo dryInfo = lookup.GetCellInfoAtWorld(world.Farm.CellToWorld(dryCell));
                    Assert.That(dryInfo.HasCrop, Is.True);
                    Assert.That(dryInfo.NeedsWater, Is.True);
                    Assert.That(dryInfo.NeededAction, Is.EqualTo(FarmActionKind.Water));

                    // Default priority (None): Harvest wins over closer Water/Plant
                    Assert.That(lookup.TryFindNearestWork(Vector3.zero, FarmActionKind.None, out FarmCellInfo work, forAgentId: 1), Is.True);
                    Assert.That(work.Cell, Is.EqualTo(matureCell));
                    Assert.That(work.NeededAction, Is.EqualTo(FarmActionKind.Harvest));

                    // Agent 1 reserves matureCell -> Agent 2 skips it and gets dryCell (Water)
                    Assert.That(lookup.TryReserve(matureCell, agentId: 1), Is.True);
                    Assert.That(lookup.TryReserve(matureCell, agentId: 2), Is.False);
                    Assert.That(lookup.TryFindNearestWork(Vector3.zero, FarmActionKind.None, out FarmCellInfo work2, forAgentId: 2), Is.True);
                    Assert.That(work2.Cell, Is.EqualTo(dryCell));
                    Assert.That(work2.NeededAction, Is.EqualTo(FarmActionKind.Water));

                    // Releasing agent 1's reservations makes matureCell available again
                    lookup.ReleaseAllReservations(agentId: 1);
                    Assert.That(lookup.TryFindNearestWork(Vector3.zero, FarmActionKind.Harvest, out FarmCellInfo work3, forAgentId: 2), Is.True);
                    Assert.That(work3.Cell, Is.EqualTo(matureCell));

                    // Radius query finds all plots needing action
                    var found = new List<FarmCellInfo>();
                    int count = lookup.QueryPlotsNeedingAction(FarmActionKind.Plant, found);
                    Assert.That(count, Is.EqualTo(1));
                    Assert.That(found[0].Cell, Is.EqualTo(emptyPlotCell));
                }
                finally
                {
                    GameWorld.Remove(fastCrop);
                }
            });
        }
    }
}
