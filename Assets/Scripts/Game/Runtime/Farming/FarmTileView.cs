using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Dummy procedural visuals for one <see cref="FarmTile"/>: a soil plot quad/slab (dry vs wet) and
    /// primitive-based crop stages (Seed → Sprout → Growing → Mature). Shares materials owned by <see cref="FarmManager"/>.
    /// </summary>
    internal sealed class FarmTileView
    {
        private readonly Transform root;
        private readonly MeshRenderer soilRenderer;
        private readonly Transform cropRoot;
        private readonly EffectManager effects;

        private CropDefinition shownCrop;
        private CropStage shownStage = (CropStage)(-1);
        private bool shownWatered;

        public FarmTileView(Transform parent, Vector3 center, float tileSize, Material drySoil, EffectManager effects)
        {
            this.effects = effects;
            root = new GameObject("FarmTile").transform;
            root.SetParent(parent, false);
            root.position = center;

            float plotWidth = Mathf.Max(0.3f, tileSize * 0.88f);
            Transform soil = effects.MakeShape("Soil", PrimitiveType.Cube, drySoil, root);
            soil.localPosition = new Vector3(0f, 0.02f, 0f);
            soil.localScale = new Vector3(plotWidth, 0.05f, plotWidth);
            soilRenderer = soil.GetComponent<MeshRenderer>();

            cropRoot = new GameObject("Crop").transform;
            cropRoot.SetParent(root, false);
            cropRoot.localPosition = new Vector3(0f, 0.045f, 0f);
        }

        public void Sync(FarmTile tile, Material drySoil, Material wetSoil, Material seedMat, Material sproutMat, Material matureMat)
        {
            root.position = tile.Center;

            if (tile.Watered != shownWatered)
            {
                shownWatered = tile.Watered;
                soilRenderer.sharedMaterial = shownWatered ? wetSoil : drySoil;
            }

            if (!tile.HasCrop)
            {
                if (shownCrop != null)
                {
                    ClearCropVisual();
                    shownCrop = null;
                    shownStage = (CropStage)(-1);
                }
                return;
            }

            CropStage stage = tile.Stage;
            if (shownCrop == tile.Crop && shownStage == stage)
                return;

            shownCrop = tile.Crop;
            shownStage = stage;
            RebuildCropVisual(tile.Crop, stage, seedMat, sproutMat, matureMat);
        }

        public void Destroy()
        {
            if (root != null)
                GameWorld.Remove(root.gameObject);
        }

        private void ClearCropVisual()
        {
            for (int i = cropRoot.childCount - 1; i >= 0; i--)
                GameWorld.Remove(cropRoot.GetChild(i).gameObject);
        }

        private void RebuildCropVisual(CropDefinition crop, CropStage stage, Material seedMat, Material sproutMat, Material matureMat)
        {
            ClearCropVisual();
            switch (stage)
            {
                case CropStage.Seed:
                    BuildSeeds(seedMat);
                    break;
                case CropStage.Sprout:
                    BuildSprout(sproutMat);
                    break;
                case CropStage.Growing:
                    BuildGrowing(sproutMat);
                    break;
                case CropStage.Mature:
                    BuildMature(crop, sproutMat, matureMat);
                    break;
            }
        }

        private void BuildSeeds(Material seedMat)
        {
            Vector3[] offsets =
            {
                new Vector3(-0.18f, 0.04f, -0.12f),
                new Vector3(0.16f, 0.04f, -0.06f),
                new Vector3(0.02f, 0.04f, 0.18f),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                Transform mound = effects.MakeShape("Seed", PrimitiveType.Sphere, seedMat, cropRoot);
                mound.localPosition = offsets[i];
                mound.localScale = new Vector3(0.16f, 0.09f, 0.16f);
            }
        }

        private void BuildSprout(Material sproutMat)
        {
            Transform stem = effects.MakeShape("Stem", PrimitiveType.Cylinder, sproutMat, cropRoot);
            stem.localPosition = new Vector3(0f, 0.14f, 0f);
            stem.localScale = new Vector3(0.07f, 0.14f, 0.07f);

            Transform leafA = effects.MakeShape("LeafA", PrimitiveType.Cube, sproutMat, cropRoot);
            leafA.localPosition = new Vector3(0.09f, 0.24f, 0f);
            leafA.localRotation = Quaternion.Euler(0f, 0f, -25f);
            leafA.localScale = new Vector3(0.18f, 0.04f, 0.1f);

            Transform leafB = effects.MakeShape("LeafB", PrimitiveType.Cube, sproutMat, cropRoot);
            leafB.localPosition = new Vector3(-0.09f, 0.22f, 0f);
            leafB.localRotation = Quaternion.Euler(0f, 0f, 25f);
            leafB.localScale = new Vector3(0.18f, 0.04f, 0.1f);
        }

        private void BuildGrowing(Material sproutMat)
        {
            Transform stem = effects.MakeShape("Stem", PrimitiveType.Cylinder, sproutMat, cropRoot);
            stem.localPosition = new Vector3(0f, 0.3f, 0f);
            stem.localScale = new Vector3(0.12f, 0.3f, 0.12f);

            Transform canopy = effects.MakeShape("Foliage", PrimitiveType.Sphere, sproutMat, cropRoot);
            canopy.localPosition = new Vector3(0f, 0.56f, 0f);
            canopy.localScale = new Vector3(0.45f, 0.35f, 0.45f);
        }

        private void BuildMature(CropDefinition crop, Material sproutMat, Material matureMat)
        {
            float scale = crop.MatureScale;
            Transform stem = effects.MakeShape("Stem", PrimitiveType.Cylinder, sproutMat, cropRoot);
            stem.localPosition = new Vector3(0f, scale * 0.45f, 0f);
            stem.localScale = new Vector3(0.14f, scale * 0.45f, 0.14f);

            Transform body = effects.MakeShape("MatureCrop", crop.MatureShape, matureMat, cropRoot);
            body.localPosition = new Vector3(0f, scale * 0.95f, 0f);
            body.localScale = crop.MatureShape == PrimitiveType.Cylinder
                ? new Vector3(scale * 0.55f, scale * 0.7f, scale * 0.55f)
                : Vector3.one * scale;
        }
    }
}
