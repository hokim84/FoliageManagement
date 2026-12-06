using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// Ground-conforming farming tile overlay shown around the player while in <see cref="PlayerMode.Farming"/>,
    /// plus a highlighted frame around the tile currently under the cursor.
    /// </summary>
    internal sealed class FarmOverlay
    {
        private const float TileLift = 0.05f;
        private const float HoverLift = 0.09f;
        private const float CellInset = 0.07f;

        private static readonly Color FarmableTint = new Color(0.24f, 0.85f, 0.36f, 0.22f);
        private static readonly Color BlockedTint = new Color(0.92f, 0.24f, 0.20f, 0.14f);
        private static readonly Color TilledDryTint = new Color(0.95f, 0.72f, 0.28f, 0.20f);
        private static readonly Color TilledWetTint = new Color(0.24f, 0.72f, 0.96f, 0.22f);
        private static readonly Color MatureTint = new Color(1f, 0.88f, 0.22f, 0.36f);

        private readonly Material material;
        private readonly GameObject gridObject;
        private readonly Mesh mesh;
        private readonly MeshRenderer meshRenderer;
        private readonly LineRenderer hoverFrame;
        private readonly List<Vector3> vertices = new List<Vector3>(256);
        private readonly List<Color> colors = new List<Color>(256);
        private readonly List<int> triangles = new List<int>(384);
        private readonly HashSet<Vector2Int> visitedCells = new HashSet<Vector2Int>();

        private Vector2Int lastCenterCell = new Vector2Int(int.MinValue, int.MinValue);
        private bool lastUsedZones;
        private bool dirty = true;

        public FarmOverlay()
        {
            Shader unlit = Shader.Find("Sprites/Default");
            material = new Material(unlit != null ? unlit : Shader.Find("Universal Render Pipeline/Unlit"))
            {
                hideFlags = HideFlags.DontSave,
            };

            gridObject = new GameObject("Farm Area Overlay");
            var filter = gridObject.AddComponent<MeshFilter>();
            meshRenderer = gridObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.enabled = false;
            mesh = new Mesh { name = "Farm Area Overlay", hideFlags = HideFlags.DontSave };
            filter.sharedMesh = mesh;

            var hoverGo = new GameObject("Farm Hover Frame");
            hoverFrame = hoverGo.AddComponent<LineRenderer>();
            hoverFrame.useWorldSpace = true;
            hoverFrame.sharedMaterial = material;
            hoverFrame.widthMultiplier = 0.065f;
            hoverFrame.loop = true;
            hoverFrame.numCornerVertices = 2;
            hoverFrame.shadowCastingMode = ShadowCastingMode.Off;
            hoverFrame.receiveShadows = false;
            hoverFrame.positionCount = 0;
        }

        public bool Visible => meshRenderer != null && meshRenderer.enabled;

        public void MarkDirty() => dirty = true;

        public void Hide()
        {
            if (meshRenderer != null)
                meshRenderer.enabled = false;
            if (hoverFrame != null)
                hoverFrame.positionCount = 0;
        }

        public void Refresh(
            FarmManager farm,
            Vector3 playerPosition,
            Vector2Int? hoveredCell,
            FarmActionKind hoveredAction,
            FarmabilityReason hoveredReason)
        {
            if (farm == null || farm.World == null)
            {
                Hide();
                return;
            }

            meshRenderer.enabled = true;
            bool useZones = farm.HasZones;
            Vector2Int centerCell = farm.WorldToCell(playerPosition);
            if (dirty || useZones != lastUsedZones || (!useZones && centerCell != lastCenterCell))
            {
                dirty = false;
                lastUsedZones = useZones;
                lastCenterCell = centerCell;
                if (useZones)
                    RebuildZoneGridMesh(farm);
                else
                    RebuildRadiusGridMesh(farm, centerCell);
            }

            if (hoveredCell.HasValue)
                DrawHoverFrame(farm, hoveredCell.Value, HoverColor(hoveredAction, hoveredReason));
            else
                hoverFrame.positionCount = 0;
        }

        private void RebuildZoneGridMesh(FarmManager farm)
        {
            float size = farm.TileSize;
            WorldGround ground = farm.World.Ground;
            IReadOnlyList<FarmZone> zones = farm.Zones;

            vertices.Clear();
            colors.Clear();
            triangles.Clear();
            visitedCells.Clear();

            for (int zIdx = 0; zIdx < zones.Count; zIdx++)
            {
                FarmZone zone = zones[zIdx];
                if (zone == null || !zone.isActiveAndEnabled)
                    continue;
                SpawnArea area = zone.Area;
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 corner = area.Corner(c);
                    if (corner.x < minX) minX = corner.x;
                    if (corner.x > maxX) maxX = corner.x;
                    if (corner.z < minZ) minZ = corner.z;
                    if (corner.z > maxZ) maxZ = corner.z;
                }
                int cx0 = Mathf.FloorToInt(minX / size);
                int cx1 = Mathf.FloorToInt(maxX / size);
                int cz0 = Mathf.FloorToInt(minZ / size);
                int cz1 = Mathf.FloorToInt(maxZ / size);
                float fallbackY = zone.transform.position.y;

                for (int cz = cz0; cz <= cz1; cz++)
                {
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        var cell = new Vector2Int(cx, cz);
                        if (!visitedCells.Add(cell))
                            continue;
                        Vector3 center = farm.CellToWorld(cell);
                        if (!zone.Contains(center))
                            continue;
                        Color tint = CellTint(farm, cell);
                        if (tint.a <= 0.001f)
                            continue;
                        EmitCellQuad(ground, cell, size, fallbackY, tint);
                    }
                }
            }

            ApplyMesh();
        }

        private void RebuildRadiusGridMesh(FarmManager farm, Vector2Int centerCell)
        {
            float size = farm.TileSize;
            float radius = farm.OverlayRadius;
            float radiusSq = radius * radius;
            int reach = Mathf.CeilToInt(radius / size);
            Vector3 origin = farm.CellToWorld(centerCell);
            WorldGround ground = farm.World.Ground;

            vertices.Clear();
            colors.Clear();
            triangles.Clear();

            for (int dz = -reach; dz <= reach; dz++)
            {
                for (int dx = -reach; dx <= reach; dx++)
                {
                    var cell = new Vector2Int(centerCell.x + dx, centerCell.y + dz);
                    float cx = (cell.x + 0.5f) * size;
                    float cz = (cell.y + 0.5f) * size;
                    float distSq = (cx - origin.x) * (cx - origin.x) + (cz - origin.z) * (cz - origin.z);
                    if (distSq > radiusSq)
                        continue;

                    Color tint = CellTint(farm, cell);
                    if (tint.a <= 0.001f)
                        continue;

                    // Soft radial fade near the edge of the overlay.
                    float edge = Mathf.InverseLerp(radiusSq, radiusSq * 0.65f, distSq);
                    tint.a *= Mathf.Clamp01(edge);
                    EmitCellQuad(ground, cell, size, origin.y, tint);
                }
            }

            ApplyMesh();
        }

        private void EmitCellQuad(WorldGround ground, Vector2Int cell, float size, float fallbackY, Color tint)
        {
            float x0 = cell.x * size + CellInset;
            float x1 = (cell.x + 1) * size - CellInset;
            float z0 = cell.y * size + CellInset;
            float z1 = (cell.y + 1) * size - CellInset;
            int baseIndex = vertices.Count;
            vertices.Add(GroundPoint(ground, x0, z0, fallbackY, TileLift));
            vertices.Add(GroundPoint(ground, x1, z0, fallbackY, TileLift));
            vertices.Add(GroundPoint(ground, x1, z1, fallbackY, TileLift));
            vertices.Add(GroundPoint(ground, x0, z1, fallbackY, TileLift));
            colors.Add(tint);
            colors.Add(tint);
            colors.Add(tint);
            colors.Add(tint);
            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 2);
            triangles.Add(baseIndex + 1);
            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 3);
            triangles.Add(baseIndex + 2);
        }

        private void ApplyMesh()
        {
            mesh.Clear();
            if (vertices.Count > 0)
            {
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
            }
        }

        private void DrawHoverFrame(FarmManager farm, Vector2Int cell, Color color)
        {
            float size = farm.TileSize;
            float x0 = cell.x * size + CellInset * 0.5f;
            float x1 = (cell.x + 1) * size - CellInset * 0.5f;
            float z0 = cell.y * size + CellInset * 0.5f;
            float z1 = (cell.y + 1) * size - CellInset * 0.5f;
            WorldGround ground = farm.World.Ground;
            float fallbackY = farm.CellToWorld(cell).y;

            hoverFrame.positionCount = 4;
            hoverFrame.startColor = hoverFrame.endColor = color;
            hoverFrame.SetPosition(0, GroundPoint(ground, x0, z0, fallbackY, HoverLift));
            hoverFrame.SetPosition(1, GroundPoint(ground, x1, z0, fallbackY, HoverLift));
            hoverFrame.SetPosition(2, GroundPoint(ground, x1, z1, fallbackY, HoverLift));
            hoverFrame.SetPosition(3, GroundPoint(ground, x0, z1, fallbackY, HoverLift));
        }

        private static Vector3 GroundPoint(WorldGround ground, float x, float z, float fallbackY, float lift)
        {
            var point = new Vector3(x, fallbackY, z);
            point.y = (ground != null ? ground.Height(point, fallbackY) : fallbackY) + lift;
            return point;
        }

        private static Color CellTint(FarmManager farm, Vector2Int cell)
        {
            if (farm.TryGetTile(cell, out IFarmTile tile))
            {
                if (tile.IsMature)
                    return MatureTint;
                return tile.Watered ? TilledWetTint : TilledDryTint;
            }
            FarmabilityReason reason = farm.EvaluateCell(cell);
            if (reason == FarmabilityReason.Farmable)
                return FarmableTint;
            if (reason == FarmabilityReason.OutsideZone)
                return Color.clear;
            return BlockedTint;
        }

        private static Color HoverColor(FarmActionKind action, FarmabilityReason reason)
        {
            if (reason != FarmabilityReason.Farmable && action == FarmActionKind.None)
                return new Color(1f, 0.28f, 0.22f, 0.95f);
            switch (action)
            {
                case FarmActionKind.Clear: return new Color(0.75f, 1f, 0.28f, 1f);
                case FarmActionKind.Plant: return new Color(0.32f, 1f, 0.45f, 1f);
                case FarmActionKind.Water: return new Color(0.30f, 0.85f, 1f, 1f);
                case FarmActionKind.Harvest: return new Color(1f, 0.88f, 0.22f, 1f);
                case FarmActionKind.Pull: return new Color(1f, 0.55f, 0.22f, 1f);
                default: return new Color(0.9f, 0.92f, 0.95f, 0.7f);
            }
        }

        public void Dispose()
        {
            if (hoverFrame != null) GameWorld.Remove(hoverFrame.gameObject);
            if (mesh != null) GameWorld.Remove(mesh);
            if (gridObject != null) GameWorld.Remove(gridObject);
            if (material != null) GameWorld.Remove(material);
        }
    }
}
