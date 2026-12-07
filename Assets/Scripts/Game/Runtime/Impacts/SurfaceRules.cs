using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Tells what a round hit is made of. A round that lands on something other than a target asks it (<see cref="Bullet"/>).</summary>
    public interface ISurfaceProbe
    {
        /// <summary>The surface at <paramref name="hit"/>, or null when nothing tells.</summary>
        SurfaceDefinition SurfaceAt(in RaycastHit hit);
    }

    /// <summary>One way of telling a hit's surface. <see cref="WorldSurfaces"/> asks its rules in order; a new way is a new rule.</summary>
    public interface ISurfaceRule
    {
        bool TryGet(in RaycastHit hit, out SurfaceDefinition surface);
    }

    /// <summary>A <see cref="SurfaceMarker"/> on the hit collider or above it.</summary>
    public sealed class MarkerRule : ISurfaceRule
    {
        public bool TryGet(in RaycastHit hit, out SurfaceDefinition surface)
        {
            var marker = hit.collider != null ? hit.collider.GetComponentInParent<SurfaceMarker>() : null;
            surface = marker != null ? marker.Surface : null;
            return surface != null;
        }
    }

    /// <summary>The hit collider's physics material, through the catalog.</summary>
    public sealed class PhysicsMaterialRule : ISurfaceRule
    {
        private readonly SurfaceCatalog catalog;

        public PhysicsMaterialRule(SurfaceCatalog catalog) => this.catalog = catalog;

        public bool TryGet(in RaycastHit hit, out SurfaceDefinition surface)
        {
            surface = hit.collider != null ? catalog.Of(hit.collider.sharedMaterial) : null;
            return surface != null;
        }
    }

    /// <summary>A road's surface layer when the hit collider is a road's, through the catalog.</summary>
    public sealed class RoadRule : ISurfaceRule
    {
        private readonly SurfaceCatalog catalog;

        public RoadRule(SurfaceCatalog catalog) => this.catalog = catalog;

        public bool TryGet(in RaycastHit hit, out SurfaceDefinition surface)
        {
            var road = hit.collider != null ? hit.collider.GetComponentInParent<MapRoad>() : null;
            surface = road != null ? catalog.Of(road.Surface) : null;
            return surface != null;
        }
    }

    /// <summary>
    /// A terrain: its trees when the hit is well above the ground (tree colliders report as the terrain's), else its
    /// strongest layer at the hit, through the catalog.
    /// </summary>
    public sealed class TerrainRule : ISurfaceRule
    {
        /// <summary>Meters above the ground from which a hit on the terrain's collider is one of its trees.</summary>
        public const float TreeClearance = 0.3f;

        private readonly SurfaceCatalog catalog;

        public TerrainRule(SurfaceCatalog catalog) => this.catalog = catalog;

        public bool TryGet(in RaycastHit hit, out SurfaceDefinition surface)
        {
            surface = null;
            var terrain = hit.collider is TerrainCollider ? hit.collider.GetComponent<Terrain>() : null;
            if (terrain == null)
                return false;
            float ground = terrain.SampleHeight(hit.point) + terrain.GetPosition().y;
            surface = hit.point.y - ground > TreeClearance && catalog.TerrainTrees != null
                ? catalog.TerrainTrees
                : catalog.Of(GroundProbe.DominantLayer(terrain, hit.point, out _));
            return surface != null;
        }
    }

    /// <summary>
    /// The world's <see cref="ISurfaceProbe"/>: a marker, then a physics material, then a road, then a terrain; the
    /// catalog's fallback when none tells. <see cref="GameWorld.Surfaces"/> makes one from
    /// <see cref="EffectSettings.Surfaces"/>.
    /// </summary>
    public sealed class WorldSurfaces : ISurfaceProbe
    {
        private readonly ISurfaceRule[] rules;

        /// <param name="catalog">Null: markers only.</param>
        public WorldSurfaces(SurfaceCatalog catalog)
        {
            Catalog = catalog;
            rules = catalog != null
                ? new ISurfaceRule[] { new MarkerRule(), new PhysicsMaterialRule(catalog), new RoadRule(catalog), new TerrainRule(catalog) }
                : new ISurfaceRule[] { new MarkerRule() };
        }

        public SurfaceCatalog Catalog { get; }

        public SurfaceDefinition SurfaceAt(in RaycastHit hit)
        {
            foreach (ISurfaceRule rule in rules)
                if (rule.TryGet(hit, out SurfaceDefinition surface))
                    return surface;
            return Catalog != null ? Catalog.Fallback : null;
        }
    }
}
