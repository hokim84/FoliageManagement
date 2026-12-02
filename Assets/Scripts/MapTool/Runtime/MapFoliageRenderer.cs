using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.MapTool
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MapFoliageLayer))]
    public sealed class MapFoliageRenderer : MonoBehaviour
    {
        private sealed class RenderBatch : IDisposable
        {
            public Mesh mesh;
            public int submesh;
            public Material material;
            public Matrix4x4[] matrices;
            public Bounds bounds;
            public ComputeBuffer transforms;
            public ComputeBuffer arguments;
            public MaterialPropertyBlock properties;
            public ShadowCastingMode shadows;
            public bool receiveShadows;
            public bool Indirect => arguments != null;

            public void Dispose()
            {
                transforms?.Release();
                arguments?.Release();
                if (Application.isPlaying)
                    Destroy(material);
                else
                    DestroyImmediate(material);
            }
        }

        private readonly List<RenderBatch> batches = new List<RenderBatch>();
        private MapFoliageLayer layer;
        private int revision = -1;

        private void OnEnable()
        {
            layer = GetComponent<MapFoliageLayer>();
            RenderPipelineManager.beginCameraRendering += Render;
#if UNITY_EDITOR
            UnityEditor.Undo.undoRedoPerformed += Invalidate;
#endif
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Render;
#if UNITY_EDITOR
            UnityEditor.Undo.undoRedoPerformed -= Invalidate;
#endif
            Clear();
            Invalidate();
        }

        private void Invalidate() => revision = -1;

        private void Render(ScriptableRenderContext _, Camera camera)
        {
            if (layer == null || !gameObject.scene.isLoaded || camera.cameraType == CameraType.Preview)
                return;
            if (layer.TerrainBaked)
            {
                // The foliage is drawn as terrain trees; free the GPU buffers instead of drawing twice.
                if (batches.Count > 0)
                {
                    Clear();
                    Invalidate();
                }
                return;
            }
            if (revision != layer.Revision)
            {
                Rebuild();
                revision = layer.Revision;
            }
            foreach (RenderBatch batch in batches)
            {
                if (batch.Indirect)
                {
                    Graphics.DrawMeshInstancedIndirect(batch.mesh, batch.submesh, batch.material, batch.bounds,
                        batch.arguments, 0, batch.properties, batch.shadows, batch.receiveShadows, gameObject.layer, camera);
                    continue;
                }

                var parameters = new RenderParams(batch.material)
                {
                    camera = camera,
                    layer = gameObject.layer,
                    worldBounds = batch.bounds,
                    shadowCastingMode = batch.shadows,
                    receiveShadows = batch.receiveShadows
                };
                Graphics.RenderMeshInstanced(parameters, batch.mesh, batch.submesh, batch.matrices);
            }
        }

        private void Rebuild()
        {
            Clear();
            var groups = new Dictionary<GameObject, List<Matrix4x4>>();
            AddInstances(groups, layer.AllInstances());

            foreach (var pair in groups)
            {
                foreach (MeshFilter filter in pair.Key.GetComponentsInChildren<MeshFilter>(true))
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    Mesh mesh = filter.sharedMesh;
                    if (mesh == null || renderer == null)
                        continue;
                    Matrix4x4 local = MapFoliagePrefabs.ChildMatrix(pair.Key, filter.transform);
                    var materials = renderer.sharedMaterials;
                    for (int submesh = 0; submesh < Mathf.Min(mesh.subMeshCount, materials.Length); submesh++)
                    {
                        if (materials[submesh] == null)
                            continue;
                        const int batchSize = 511;
                        for (int offset = 0; offset < pair.Value.Count; offset += batchSize)
                            CreateBatch(mesh, submesh, materials[submesh], pair.Value, local, offset, batchSize,
                                renderer.shadowCastingMode, renderer.receiveShadows);
                    }
                }
            }
        }

        private void CreateBatch(Mesh mesh, int submesh, Material source, List<Matrix4x4> instances,
            Matrix4x4 local, int offset, int count, ShadowCastingMode shadows, bool receiveShadows)
        {
            var batch = new RenderBatch
            {
                mesh = mesh, submesh = submesh, shadows = shadows, receiveShadows = receiveShadows,
                material = new Material(source) { enableInstancing = true, hideFlags = HideFlags.HideAndDontSave },
                matrices = new Matrix4x4[Mathf.Min(count, instances.Count - offset)]
            };
            for (int i = 0; i < batch.matrices.Length; i++)
            {
                Matrix4x4 matrix = instances[offset + i] * local;
                batch.matrices[i] = matrix;
                Bounds localBounds = mesh.bounds;
                Vector3 e = localBounds.extents;
                Vector3 x = matrix.MultiplyVector(new Vector3(e.x, 0, 0));
                Vector3 y = matrix.MultiplyVector(new Vector3(0, e.y, 0));
                Vector3 z = matrix.MultiplyVector(new Vector3(0, 0, e.z));
                var size = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                    Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)) * 2;
                var bounds = new Bounds(matrix.MultiplyPoint3x4(localBounds.center), size);
                if (i == 0)
                    batch.bounds = bounds;
                else
                    batch.bounds.Encapsulate(bounds);
            }
            batches.Add(batch);
            if (source.shader.name != "Playwith/SealM2/Grass" || !SystemInfo.supportsComputeShaders)
                return;

            batch.material.EnableKeyword("INDIRECT_INSTANCING_ON");
            batch.transforms = new ComputeBuffer(batch.matrices.Length, 64);
            batch.transforms.SetData(batch.matrices);
            batch.arguments = new ComputeBuffer(1, 5 * sizeof(uint), ComputeBufferType.IndirectArguments);
            batch.arguments.SetData(new uint[]
                { mesh.GetIndexCount(submesh), (uint)batch.matrices.Length, mesh.GetIndexStart(submesh), mesh.GetBaseVertex(submesh), 0 });
            batch.properties = new MaterialPropertyBlock();
            batch.properties.SetBuffer("_InstanceTransforms", batch.transforms);
        }

        private static void AddInstances(Dictionary<GameObject, List<Matrix4x4>> groups, IEnumerable<MapFoliageInstance> instances)
        {
            foreach (var instance in instances)
            {
                if (instance.prefab == null)
                    continue;
                if (!groups.TryGetValue(instance.prefab, out var matrices))
                {
                    matrices = new List<Matrix4x4>();
                    groups.Add(instance.prefab, matrices);
                }
                matrices.Add(instance.Matrix);
            }
        }

        private void Clear()
        {
            foreach (RenderBatch batch in batches)
                batch.Dispose();
            batches.Clear();
        }
    }
}
