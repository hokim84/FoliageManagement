using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The procedural grass: its shock waves on a hand-set clock (the C# mirror of the shader's response, and the globals
    /// they set), and the clump mesh's vertex data. No rendering here.
    /// </summary>
    public sealed class ProceduralGrassTests
    {
        private static readonly GrassShockSettings Shock = new GrassShockSettings(1, 8, 1.5f, 12);

        [TearDown]
        public void ClearGlobals() => GrassShockwaves.UploadNone();

        [Test]
        public void AtEightMetersPerSecondBladesFourAndEightMetersOutStartAtHalfASecondAndOneSecond()
        {
            float now = 10;
            var waves = new GrassShockwaves(() => now);
            waves.Trigger(new Vector3(5, 2, 5), Shock);
            var four = new Vector3(9, 0, 5);
            var eight = new Vector3(5, 7, -3); // height does not matter: distance is on the ground plane

            Assert.That(waves.ArrivalTime(0, four) - 10, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(waves.ArrivalTime(0, eight) - 10, Is.EqualTo(1.0f).Within(1e-5f));

            Assert.That(waves.Push(0, four, 10.49f), Is.Zero, "4 m: still before the front");
            Assert.That(waves.Push(0, four, 10.52f), Is.GreaterThan(0), "4 m: moving just after 0.5 s");
            Assert.That(waves.Push(0, eight, 10.99f), Is.Zero, "8 m: still before the front");
            Assert.That(waves.Push(0, eight, 11.02f), Is.GreaterThan(0), "8 m: moving just after 1 s");
        }

        [Test]
        public void ABladeGoesDownFastHoldsWhileTheFrontPassesReboundsALittleAndSettles()
        {
            GrassShockResponse r = GrassShockResponse.Default;
            float pass = Shock.PassTime; // 0.1875 s
            float Lean(float tau, float held = 0) => GrassShockwaves.Lean(tau, pass, r.Rebound, r.RecoveryHz, held);
            Assert.That(Lean(0.12f), Is.EqualTo(1).Within(1e-4f), "down within the attack");
            Assert.That(Lean(pass - 0.001f), Is.EqualTo(1).Within(1e-4f), "held while the front passes");

            var after = Enumerable.Range(0, 600).Select(i => Lean(pass + i * 0.005f)).ToArray();
            Assert.That(after.Min(), Is.EqualTo(-r.Rebound).Within(0.02f), "one weak swing back: the rebound share of the lean");
            Assert.That(after.Last(), Is.EqualTo(0).Within(1e-4f), "settled");
            Assert.That(Lean(pass + r.SettleTime + 0.01f), Is.Zero, "cut off once settled");
            // Continuous where the hold hands over to the spring.
            Assert.That(Lean(pass + 1e-4f), Is.EqualTo(1).Within(1e-3f));

            // A hold keeps the blade down that much longer, then the same spring takes over.
            Assert.That(Lean(pass + 0.4f, held: 0.5f), Is.EqualTo(1).Within(1e-4f));
            Assert.That(Lean(pass + 0.5f + 0.3f, held: 0.5f), Is.EqualTo(Lean(pass + 0.3f)).Within(1e-4f));
        }

        [Test]
        public void TheBendAlwaysPointsAwayFromTheCenterAndIsZeroAtIt()
        {
            float now = 0;
            var waves = new GrassShockwaves(() => now);
            waves.Trigger(Vector3.zero, Shock);
            now = 0.6f;
            foreach (Vector2 dir in new[] { new Vector2(1, 0), new Vector2(0, -1), new Vector2(-0.6f, 0.8f) })
            {
                var root = new Vector3(dir.x * 3, 0, dir.y * 3);
                Vector2 bend = waves.Bend(root, now);
                Assert.That(bend.magnitude, Is.GreaterThan(0.5f));
                Assert.That(Vector2.Dot(bend.normalized, dir), Is.EqualTo(1).Within(1e-4f), $"outward at {dir}");
            }

            for (now = 0; now < 3; now += 0.01f)
            {
                Vector2 atCenter = waves.Bend(Vector3.zero, now);
                Assert.That(float.IsNaN(atCenter.x) || float.IsNaN(atCenter.y), Is.False);
                Assert.That(atCenter, Is.EqualTo(Vector2.zero), "no direction at the center: no lean");
            }
            float nextTo = Enumerable.Range(0, 300).Max(i => waves.Bend(new Vector3(0.1f, 0, 0), i * 0.01f).magnitude);
            Assert.That(nextTo, Is.LessThan(0.25f * GrassShockResponse.Default.Bend), "faded right next to it");
        }

        [Test]
        public void TheWaveFadesTowardsItsMaxRadiusAndNothingMovesBeyond()
        {
            float now = 0;
            var waves = new GrassShockwaves(() => now);
            waves.Trigger(Vector3.zero, Shock);
            float Peak(float x) => Enumerable.Range(0, 400).Max(i => waves.Push(0, new Vector3(x, 0, 0), i * 0.01f));

            Assert.That(Peak(5), Is.EqualTo(1).Within(1e-3f), "full strength well inside");
            Assert.That(Peak(10), Is.GreaterThan(0).And.LessThan(0.6f), "fading near the edge");
            Assert.That(Peak(11.9f), Is.LessThan(0.01f));
            Assert.That(Peak(12), Is.Zero, "at the max radius");
            Assert.That(Peak(30), Is.Zero, "beyond it");
        }

        [Test]
        public void ANewWaveTravelsAlongsideTheLastAndWherePushesMeetTheyAddUp()
        {
            float now = 3;
            var waves = new GrassShockwaves(() => now);
            waves.Trigger(new Vector3(0, 0, 0), Shock);
            var between = new Vector3(3, 0, 0);
            float firstAlone = waves.Push(0, between, 3.7f);

            now = 3.3f;
            waves.Trigger(new Vector3(6, 0, 0), Shock);
            Assert.That(waves.Count, Is.EqualTo(2));
            Assert.That(waves.Push(0, between, 3.7f), Is.EqualTo(firstAlone), "the first wave goes on untouched");
            float second = waves.Push(1, between, 3.7f);
            Assert.That(second, Is.GreaterThan(0), "the second front is pushing there");
            Vector2 bend = waves.Bend(between, 3.7f);
            float bendScale = GrassShockResponse.Default.Bend;
            Assert.That(bend.x, Is.EqualTo((firstAlone - second) * bendScale).Within(1e-4f), "each pushes away from its own center; they add up");

            // Both waves are in the globals, each with its own start; nothing else is uploaded as the clock moves on.
            Assert.That(Shader.GetGlobalFloat(GrassShockwaves.CountId), Is.EqualTo(2));
            var centers = Shader.GetGlobalVectorArray(GrassShockwaves.CentersId);
            Assert.That(centers[0], Is.EqualTo(new Vector4(0, 0, 0, 3)));
            Assert.That(centers[1], Is.EqualTo(new Vector4(6, 0, 0, 3.3f)));
            Assert.That(Shader.GetGlobalVectorArray(GrassShockwaves.ParamsId)[1], Is.EqualTo(new Vector4(1, 8, 1.5f, 12)));
            now = 100;
            Assert.That(waves.IsMoving, Is.False, "long settled");
            Assert.That(Shader.GetGlobalFloat(GrassShockwaves.CountId), Is.EqualTo(2), "settled waves push nothing; the next trigger drops them");
            waves.Trigger(Vector3.zero, Shock);
            Assert.That(Shader.GetGlobalFloat(GrassShockwaves.CountId), Is.EqualTo(1));
        }

        [Test]
        public void AGunFiringWithoutStoppingHoldsItsWaveOnAndTheGrassDown()
        {
            float now = 0;
            var waves = new GrassShockwaves(() => now);
            var muzzle = new GrassShockSettings(0.7f, 12, 0.8f, 3, 0.25f);
            object gun = new object(), otherGun = new object();
            var blade = new Vector3(1.5f, 0, 0);

            // Ten shots, 0.12 s apart, the muzzle creeping forward: one wave, carried on.
            for (int shot = 0; shot < 10; shot++)
            {
                now = shot * 0.12f;
                waves.Trigger(new Vector3(shot * 0.02f, 0, 0), muzzle, gun);
                Assert.That(waves.Count, Is.EqualTo(1));
                if (shot > 1) // the front reaches 1.5 m 0.125 s after the first shot
                    Assert.That(waves.Push(0, blade, now), Is.InRange(0.5f, 0.95f), $"still down (with ripple) at shot {shot}");
            }
            Assert.That(waves.Center(0).x, Is.EqualTo(0.18f).Within(1e-5f), "moved with the muzzle");
            Assert.That(waves.Held(0), Is.EqualTo(1.08f + 0.25f).Within(1e-4f));
            Assert.That(Shader.GetGlobalVectorArray(GrassShockwaves.HoldsId)[0].x, Is.EqualTo(1.33f).Within(1e-4f));

            // Another gun, or no source, starts its own wave.
            waves.Trigger(new Vector3(10, 0, 0), muzzle, otherGun);
            waves.Trigger(new Vector3(20, 0, 0), muzzle);
            Assert.That(waves.Count, Is.EqualTo(3));

            // Once firing stops the grass springs back and settles.
            now = 1.08f + 0.25f + 3 / 12f + 0.07f + 0.1f;
            Assert.That(waves.Push(0, blade, now), Is.LessThan(0.7f));
            now += GrassShockResponse.Default.SettleTime;
            Assert.That(waves.Push(0, blade, now), Is.Zero);

            // Firing again after the hold ran out is a new wave.
            waves.Trigger(Vector3.zero, muzzle, gun);
            Assert.That(waves.StartTime(waves.Count - 1), Is.EqualTo(now));
        }

        [Test]
        public void WhenEverySlotIsBusyTheWaveThatEndsSoonestGivesWay()
        {
            float now = 0;
            var waves = new GrassShockwaves(() => now);
            for (int i = 0; i < GrassShockwaves.MaxWaves; i++)
                waves.Trigger(new Vector3(i, 0, 0), i == 3 ? new GrassShockSettings(1, 8, 1.5f, 2) : Shock);
            Assert.That(waves.Count, Is.EqualTo(GrassShockwaves.MaxWaves));

            now = 0.1f;
            waves.Trigger(new Vector3(50, 0, 0), Shock);
            Assert.That(waves.Count, Is.EqualTo(GrassShockwaves.MaxWaves));
            var centers = Enumerable.Range(0, waves.Count).Select(i => waves.Center(i).x).ToList();
            Assert.That(centers, Has.No.Member(3f), "the short wave gave way");
            Assert.That(centers, Has.Member(50f));
        }

        [Test]
        public void BeforeAnyImpactAndAfterClearTheGrassHasNoWave()
        {
            GrassShockwaves.UploadNone();
            Assert.That(Shader.GetGlobalFloat(GrassShockwaves.CountId), Is.Zero, "no waves: the shader skips the loop");
            var waves = new GrassShockwaves(() => 0);
            Assert.That(waves.IsMoving, Is.False);
            Assert.That(waves.Bend(new Vector3(1, 0, 0), 0.5f), Is.EqualTo(Vector2.zero));
            waves.Trigger(Vector3.zero, Shock.WithStrength(0));
            Assert.That(waves.Count, Is.Zero, "no strength: no wave");

            waves.Trigger(Vector3.zero, Shock);
            Assert.That(waves.IsMoving, Is.True);
            waves.Clear();
            Assert.That(waves.IsMoving, Is.False);
            Assert.That(Shader.GetGlobalFloat(GrassShockwaves.CountId), Is.Zero);
        }

        [Test]
        public void TheClumpIsSevenWideTaperingBladesWhoseEdgesShareTheirRootAndHeight()
        {
            var shape = new GrassClumpShape();
            Mesh mesh = shape.Build();
            try
            {
                var positions = new List<Vector3>();
                var roots = new List<Vector4>();
                var data = new List<Vector4>();
                var across = new List<Vector2>();
                mesh.GetVertices(positions);
                mesh.GetUVs(2, roots);
                mesh.GetUVs(3, data);
                mesh.GetUVs(0, across);

                var blades = roots.Select((r, i) => i).GroupBy(i => new Vector3(roots[i].x, roots[i].y, roots[i].z)).ToArray();
                Assert.That(blades.Length, Is.EqualTo(7));
                Assert.That(mesh.vertexCount, Is.EqualTo(7 * 13), "6 segments: 6 rows of two and a tip");

                foreach (var blade in blades)
                {
                    int[] v = blade.ToArray();
                    Vector3 root = blade.Key;
                    Assert.That(v.Select(i => data[i]).Distinct().Count(), Is.EqualTo(1), "one length, random and stiffness per blade");
                    // Rows: the two edges at the same height, the root row at the root, narrowing to one tip.
                    var rows = v.GroupBy(i => roots[i].w).OrderBy(g => g.Key).ToArray();
                    Assert.That(rows.First().Key, Is.Zero);
                    Assert.That(rows.Last().Key, Is.EqualTo(1));
                    Assert.That(rows.Last().Count(), Is.EqualTo(1), "a pointed tip");
                    float rootWidth = Vector3.Distance(positions[rows[0].First()], positions[rows[0].Last()]);
                    Assert.That(rootWidth, Is.InRange(shape.MinWidth - 1e-4f, shape.MaxWidth + 1e-4f), "wide blades: 5 to 7.2 cm at the root");
                    float previousWidth = float.MaxValue;
                    foreach (var row in rows.Take(rows.Length - 1))
                    {
                        int[] pair = row.ToArray();
                        Assert.That(pair.Length, Is.EqualTo(2));
                        float width = Vector3.Distance(positions[pair[0]], positions[pair[1]]);
                        Assert.That(width, Is.LessThan(previousWidth), "narrower towards the tip");
                        previousWidth = width;
                        if (row.Key == 0)
                            Assert.That(Vector3.Distance((positions[pair[0]] + positions[pair[1]]) * 0.5f, root), Is.LessThan(1e-4f), "the root row sits on the root");
                    }
                    Vector3 tip = positions[rows.Last().First()];
                    float length = data[v[0]].x;
                    Assert.That(tip.y, Is.GreaterThan(length * 0.6f).And.LessThanOrEqualTo(length + 1e-4f));
                }

                // The bounds leave room for a blade bent as far as the shader allows, in any direction.
                float longest = data.Max(d => d.x);
                float reach = longest * (1 - Mathf.Cos(GrassClumpShape.MaxBendRadians)) / GrassClumpShape.MaxBendRadians;
                foreach (Vector4 root in roots)
                {
                    Assert.That(mesh.bounds.min.x, Is.LessThanOrEqualTo(root.x - reach + 1e-4f));
                    Assert.That(mesh.bounds.max.x, Is.GreaterThanOrEqualTo(root.x + reach - 1e-4f));
                    Assert.That(mesh.bounds.min.z, Is.LessThanOrEqualTo(root.z - reach + 1e-4f));
                    Assert.That(mesh.bounds.max.z, Is.GreaterThanOrEqualTo(root.z + reach - 1e-4f));
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void TheSavedPrefabIsAnInstancedDetailMeshWithNoAlphaClip()
        {
            GameObject prefab = ProceduralGrassAssets.Prefab;
            Assert.That(prefab, Is.Not.Null, "built with Map Tool/Procedural Grass/Build Assets");
            var renderer = prefab.GetComponent<MeshRenderer>();
            Material material = renderer.sharedMaterial;
            Assert.That(material.shader.name, Is.EqualTo(ProceduralGrassAssets.ShaderName));
            Assert.That(material.enableInstancing, Is.True, "Terrain draws GPU-instanced details only with instancing on");
            Assert.That(material.IsKeywordEnabled("_ALPHATEST_ON"), Is.False);
            Assert.That(material.HasProperty("_Cutoff"), Is.False, "the outline is geometry, not a clip");
            Assert.That(prefab.GetComponent<MeshFilter>().sharedMesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord2), Is.EqualTo(4));

            DetailPrototype prototype = ProceduralGrassAssets.Prototype(prefab);
            Assert.That(prototype.Validate(out string error), Is.True, error);
            Assert.That(prototype.useInstancing && prototype.usePrototypeMesh, Is.True);
        }

        [Test]
        public void SectorWavePushesBladesInFrontAndSkipsSidesAndBack()
        {
            float now = 0f;
            var waves = new GrassShockwaves(() => now);
            GrassShockSettings sector = Shock.WithAngle(90f); // +-45 degrees around +Z
            waves.Trigger(Vector3.zero, sector, direction: Vector3.forward);

            // At dist = 4 m, speed = 8 m/s -> arrives at 0.5 s; at t = 0.6 s front is passing.
            float t = 0.6f;
            float front = waves.Push(0, new Vector3(0, 0, 4), t);
            float insideEdge = waves.Push(0, new Vector3(Mathf.Sin(42f * Mathf.Deg2Rad) * 4f, 0, Mathf.Cos(42f * Mathf.Deg2Rad) * 4f), t);
            float side = waves.Push(0, new Vector3(4, 0, 0), t);
            float back = waves.Push(0, new Vector3(0, 0, -4), t);

            Assert.That(front, Is.GreaterThan(0.5f), "blade straight ahead is pushed");
            Assert.That(insideEdge, Is.GreaterThan(0f).And.LessThan(front), "blade near edge fades smoothly");
            Assert.That(side, Is.Zero, "blade to the side (90 deg) is untouched");
            Assert.That(back, Is.Zero, "blade behind (180 deg) is untouched");

            Vector4[] holds = Shader.GetGlobalVectorArray(GrassShockwaves.HoldsId);
            Assert.That(holds[0].y, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(holds[0].z, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(holds[0].w, Is.EqualTo(Mathf.Cos(45f * Mathf.Deg2Rad)).Within(1e-4f));
        }

        [Test]
        public void HeldSectorWaveUpdatesDirectionWhileSustained()
        {
            float now = 0f;
            var waves = new GrassShockwaves(() => now);
            var gun = new object();
            GrassShockSettings heldSector = Shock.WithHold(0.3f).WithAngle(60f);

            waves.Trigger(Vector3.zero, heldSector, gun, Vector3.forward);
            Assert.That(waves.Count, Is.EqualTo(1));
            Assert.That(waves.Direction(0), Is.EqualTo(new Vector2(0, 1)));

            now = 0.1f;
            waves.Trigger(new Vector3(0.5f, 0, 0), heldSector, gun, Vector3.right);
            Assert.That(waves.Count, Is.EqualTo(1), "reuses the held wave slot");
            Assert.That(waves.Direction(0).x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(waves.Direction(0).y, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void HeldWavePulsesFurtherDownAndSpringsBackOnEachSustainedShot()
        {
            float now = 0f;
            var waves = new GrassShockwaves(() => now);
            var turret = new object();
            GrassShockSettings held = Shock.WithHold(0.45f);
            Vector3 blade = new Vector3(0, 0, 3); // 3 m out (well beyond 0.72 m single-shot travel at 1000 RPM)

            waves.Trigger(Vector3.zero, held, turret);
            // Simulate 1000 RPM sustained fire (every 0.06 s) and sample push while actively firing
            float minPush = float.MaxValue, maxPush = float.MinValue;
            for (int shot = 1; shot <= 12; shot++)
            {
                now = shot * 0.06f;
                waves.Trigger(Vector3.zero, held, turret);
                if (now >= 0.42f)
                {
                    for (int sub = 0; sub < 6; sub++)
                    {
                        float p = waves.Push(0, blade, now + sub * 0.01f);
                        if (p < minPush) minPush = p;
                        if (p > maxPush) maxPush = p;
                    }
                }
            }
            Vector4[] pulses = Shader.GetGlobalVectorArray(GrassShockwaves.PulsesId);
            Assert.That(pulses[0].x, Is.EqualTo(0.72f).Within(1e-4f), "last pulse time uploaded");
            Assert.That(maxPush, Is.GreaterThan(1.15f), "sustained fire visibly over-bends past held 1.0");
            Assert.That(minPush, Is.LessThan(0.85f), "sustained fire visibly rebounds between beats");

            // Once firing stops (> 0.15 s after lastPulseTime), ripple fades back quickly
            float settledHold = waves.Push(0, blade, 0.72f + 0.18f);
            Assert.That(settledHold, Is.EqualTo(1f).Within(0.02f), "fades back to steady hold quickly after shots stop");
        }
    }
}
