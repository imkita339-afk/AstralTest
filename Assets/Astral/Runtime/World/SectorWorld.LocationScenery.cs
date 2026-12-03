using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld
    {
        Mesh shelfCap;
        float shelfBaseHeight;
        Material[] shelfMaterials;

        // Compose the two sides of an exit at different depths. All distances are in actor metres.
        // Decoration has its own seed so moving a landmark cannot change another room or an encounter.
        void DressLocationShoulders(int site, List<Vector3> occupied)
        {
            var roots = new SceneryTubes();
            var pipes = new SceneryTubes();
            var flanges = new SceneryTubes();
            int groups = 0;
            foreach (int neighbor in Layout.Rooms[site].Neighbors)
            {
                var path = paths[site < neighbor ? (site, neighbor) : (neighbor, site)];
                var rng = new System.Random(TowerRoute.Seed(floorState.DressingSeed, site, neighbor, 71));
                int sign = rng.Next(2) == 0 ? -1 : 1;
                // The primary mass can shift to the opposite bank at forks. The counterweight is
                // smaller and set further along the exit, leaving a clear wedge towards the passage.
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    int k = site < neighbor ? 3 + attempt : path.Length - 4 - attempt;
                    Vector3 along = (path[k + 1] - path[k - 1]) * (site < neighbor ? 1 : -1);
                    along.y = 0; along.Normalize();
                    Vector3 side = Vector3.Cross(Vector3.up, along) * sign;
                    Vector3 near = SurfacePoint(path[k] + side * 10.6f);
                    if (BankFits(near, 4.5f, occupied))
                    {
                        float yaw = Quaternion.LookRotation(-side + along * .42f).eulerAngles.y;
                        if (biome.Id == BiomeId.StarCemetery)
                        {
                            float lidYaw = Quaternion.LookRotation(-side - along*.80f).eulerAngles.y;
                            var tomb=TiltedProp("Sarcophagus", near, 1.85f, lidYaw+8, 8+rng.Next(14)*.4f, -6, .52f);
                            Vector3 fragment = SurfacePoint(near - along*4.1f + side*.75f);
                            if (!NearRoute(fragment,5.2f) && OnLandscape(fragment,1.6f) && !InPool(fragment,1.6f))
                                TiltedProp("Sarcophagus", fragment, .97f, lidYaw-34, 12, 4, .45f);
                            Vector3 drift = SurfacePoint(near + side * 2.3f - along * 2.9f);
                            if (!InPool(drift, 2)) PlaceEnvironment("RockCluster", drift - Vector3.up * .3f, .6f, yaw, false);
                            if (groups == 0) EnvironmentFlux.FromProp(generated,tomb,EnvironmentFlux.Source.Soul);
                        }
                        else if (biome.Id == BiomeId.Mycelium)
                        {
                            // Slender full-height stem; the lower rosette grows alongside it.
                            float size = 1.16f + (float)rng.NextDouble() * .32f;
                            var cap=TiltedProp("GiantMushroom", near, size, yaw, -4, 3, .17f);
                            Vector3 rosette = SurfacePoint(near + along * 2.7f + side * 1.5f);
                            PlaceEnvironment("MushroomCluster", rosette, .82f, yaw + 48);
                            CanopyShelf(near, -side + along * .44f, size, .40f, 2.8f, roots);
                            CanopyShelf(near, along + side * .25f, size, .31f, 4.15f, roots);
                            FungalRoots(near, along, side, roots);
                            EnvironmentFlux.FromProp(generated,cap,EnvironmentFlux.Source.Spores);
                        }
                        else
                        {
                            TiltedProp("BrokenDuct", near, 1.72f + (float)rng.NextDouble() * .24f, yaw, -8, 6, .54f);
                            // Beside the duct, not inside it; a wide heap may only lean a little before one end leaves the ground.
                            Vector3 wreck = SurfacePoint(near + side * 1.6f + along * 5.4f);
                            if (OnLandscape(wreck, 2) && !NearRoute(wreck, 6) && !InPool(wreck, 2.6f))
                            { TiltedProp("ScrapHeap", wreck, 1.15f, yaw - 32, 2, -3, .16f); occupied.Add(wreck); }
                            MachineManifold(near, along, side, pipes, flanges);
                        }
                        occupied.Add(near);
                        Vector3 far = SurfacePoint(path[site < neighbor ? 5 : path.Length - 6] - side * 9.4f);
                        if (BankFits(far, 3.7f, occupied))
                        {
                            if (biome.Id == BiomeId.StarCemetery)
                            {
                                TiltedProp("StellarRemnant", far, 1.54f, yaw - 57, -4, 5, .78f);
                                Vector3 shard = SurfacePoint(far - along*3.35f - side*.58f);
                                PlaceEnvironment("RockCluster",shard-Vector3.up*.14f,.34f,yaw+51,false);
                            }
                            else if (biome.Id == BiomeId.Mycelium)
                            {
                                TiltedProp("MyceliumRock", far, 1.04f, yaw + 160, 3, -5, .20f);
                                PlaceEnvironment("GiantMushroom", SurfacePoint(far - side * 1.55f + along * 1.7f), .67f, yaw + 67);
                            }
                            else TiltedProp("ScrapHeap", far, 1.2f, yaw + 95, -2, 3, .16f);
                            occupied.Add(far);
                        }
                        groups++;
                        break;
                    }
                    sign = -sign;
                }
            }
            if (biome.Id == BiomeId.WasteChute && (site == 0 || site % 3 == 1))
                BuildSalvageGantry(site, pipes, flanges, occupied);
            AddSceneryMesh(roots, "Surface mycelium", "GiantMushroom", "env_v2_Ivory");
            AddSceneryMesh(pipes, "Salvage pipework", "BrokenDuct", "env_v2_Steel");
            AddSceneryMesh(flanges, "Salvage couplings", "BrokenDuct", "env_v2_Paint");
        }

        bool BankFits(Vector3 point, float radius, List<Vector3> occupied)
        {
            return OnLandscape(point, radius * .66f) && !NearRoute(point, radius + 3.7f) && !InPool(point, radius * .8f) &&
                occupied.All(p => new Vector2(p.x - point.x, p.z - point.z).sqrMagnitude > (radius + 4) * (radius + 4));
        }

        Transform TiltedProp(string family, Vector3 surface, float scale, float yaw, float pitch, float roll, float burial)
        {
            var prop = PlaceEnvironment(family, surface - Vector3.up * burial, scale, yaw);
            if (!prop) return null;
            Quaternion ground = biome.Id == BiomeId.Mycelium ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, SurfaceNormal(surface));
            prop.localRotation = ground * Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(pitch, 0, roll);
            var boxes = prop.GetComponentsInChildren<BoxCollider>();
            if (boxes.Length > 0)
            {
                // Include the offset of the tilted boxes' centre relative to the planted pivot.
                var bounds = new Bounds(prop.position, Vector3.zero);
                foreach (var box in boxes)
                {
                    Vector3 half = box.size * .5f;
                    foreach (int x in new[] { -1, 1 })
                    foreach (int y in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                        bounds.Encapsulate(box.transform.TransformPoint(box.center + Vector3.Scale(half, new Vector3(x, y, z))));
                }
                Vector3 offset = bounds.center - prop.position;
                prop.GetComponent<WorldBiomePropStamp>().ObstacleHalfSize = bounds.extents +
                    new Vector3(Mathf.Abs(offset.x), Mathf.Abs(offset.y), Mathf.Abs(offset.z));
            }
            return prop;
        }

        void FungalRoots(Vector3 foot, Vector3 along, Vector3 side, SceneryTubes roots)
        {
            for (int branch = 0; branch < 5; branch++)
            {
                float a = (branch - 2) * .58f;
                Vector3 heading = along * Mathf.Sin(a) + side * Mathf.Cos(a);
                Vector3 bend = Vector3.Cross(Vector3.up, heading);
                var points = new Vector3[9];
                var radii = new float[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    float t = i / 8f;
                    Vector3 plan = foot + heading * (.25f + t * (4.6f + (branch % 3) * .53f))
                        + bend * (Mathf.Sin(t * 4.2f + branch) * t * .68f);
                    float lift = 1.35f * (1 - t) * (1 - t) + .48f * Mathf.Sin(t * Mathf.PI * 2) * (1 - t);
                    points[i] = SurfacePoint(plan, Mathf.Max(.04f, lift) - .08f * t);
                    radii[i] = Mathf.Lerp(.23f, .025f, t);
                }
                roots.Add(points, radii, 8);
                Vector3 fork = points[4] + bend * (branch % 2 == 0 ? 1 : -1);
                roots.Add(new[] { points[3], SurfacePoint(fork, .47f), SurfacePoint(fork + heading, .16f),
                    SurfacePoint(fork + heading * 2.1f + bend * .55f, -.03f) }, new[] { .115f, .085f, .058f, .018f }, 7);
            }
        }

        void CanopyShelf(Vector3 foot, Vector3 direction, float size, float fraction, float rise, SceneryTubes branches)
        {
            if (!shelfCap && !PrepareShelves()) return;
            direction.Normalize();
            Vector3 crown = foot + (direction * (fraction * 4.2f) + Vector3.up * rise) * size;
            Quaternion rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(-12,0,0);
            var go = new GameObject("Decor branching mushroom shelf");
            go.transform.SetParent(generated, false);
            go.transform.SetPositionAndRotation(crown - rotation * Vector3.up * (shelfBaseHeight * fraction * size), rotation);
            go.transform.localScale = Vector3.one * (fraction * size);
            go.AddComponent<MeshFilter>().sharedMesh = shelfCap;
            go.AddComponent<MeshRenderer>().sharedMaterials = shelfMaterials;
            Vector3 elbow = foot + Vector3.up * (rise - .82f) * size + direction * (.68f * size);
            branches.Add(new[] { foot + Vector3.up * (rise - 1.45f) * size, elbow, crown + Vector3.up * .12f },
                new[] { .31f * size, .22f * size, .20f * size }, 9);
        }

        bool PrepareShelves()
        {
            var model = AstralSession.Instance.Catalog.Environment.Find("GiantMushroom")?.Model;
            if (!model) return false;
            var parts = model.GetComponentsInChildren<MeshFilter>();
            var gills = parts.FirstOrDefault(f => f.GetComponent<Renderer>().sharedMaterial.name == "env_v2_Gills");
            if (!gills) return false;
            shelfBaseHeight = gills.sharedMesh.bounds.center.y;
            float bottom = gills.sharedMesh.bounds.min.y - .10f;
            var meshes = new List<CombineInstance>();
            var finishes = new List<Material>();
            Mesh upperIvory = null;
            foreach (var part in parts)
            {
                var finish = part.GetComponent<Renderer>().sharedMaterial;
                Mesh mesh = part.sharedMesh;
                if (finish.name == "env_v2_Ivory")
                {
                    // The native ivory submesh includes both the gills and the entire stalk.
                    var vertices = mesh.vertices;
                    var triangles = mesh.triangles;
                    var keep = new List<int>();
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        if (vertices[triangles[i]].y < bottom || vertices[triangles[i+1]].y < bottom || vertices[triangles[i+2]].y < bottom) continue;
                        keep.Add(triangles[i]); keep.Add(triangles[i+1]); keep.Add(triangles[i+2]);
                    }
                    upperIvory = Instantiate(mesh);
                    upperIvory.SetTriangles(keep,0);
                    mesh = upperIvory;
                }
                else if (finish.name != "env_v2_Gills" && finish.name != "env_v2_Cap" && finish.name != "env_v2_CapEdge") continue;
                meshes.Add(new CombineInstance { mesh=mesh, transform=model.transform.worldToLocalMatrix * part.transform.localToWorldMatrix });
                finishes.Add(modelMaterials.TryGetValue((biome.Id,finish), out var material) ? material : finish);
            }
            shelfCap = new Mesh { name="Branched mushroom crown" };
            shelfCap.CombineMeshes(meshes.ToArray(), false, true);
            if (upperIvory) Destroy(upperIvory);
            combinedMeshes.Add(shelfCap);
            shelfMaterials = finishes.ToArray();
            return true;
        }

        void MachineManifold(Vector3 machine, Vector3 along, Vector3 side, SceneryTubes pipes, SceneryTubes flanges)
        {
            // Twin feeds turn down into the bank behind the torn drum. Their open ends are buried.
            for (int line = 0; line < 2; line++)
            {
                float radius = line == 0 ? .48f : .29f;
                Vector3 bank = machine + side * (2.9f + line * 1.15f);
                Vector3 start = SurfacePoint(bank - along * 4.1f);
                Vector3 end = SurfacePoint(bank + along * 4.4f);
                if (NearRoute(start, 4.4f) || NearRoute(end, 4.4f) || NearRoute(bank, 4.4f)) continue;
                float deck = Mathf.Max(start.y, end.y) + 1.65f + line * .25f;
                Vector3 a = new Vector3(start.x, deck, start.z);
                Vector3 b = new Vector3(end.x, deck, end.z);
                Vector3[] path = { start - Vector3.up * .58f, a - Vector3.up * .8f,
                    a - Vector3.up * .32f + along * .14f, a - Vector3.up * .08f + along * .46f, a + along * .86f,
                    b - along * .86f, b - along * .46f - Vector3.up * .08f,
                    b - along * .14f - Vector3.up * .32f, b - Vector3.up * .8f, end - Vector3.up * .58f };
                pipes.Add(path, Enumerable.Repeat(radius, path.Length).ToArray(), 16);
                foreach (float t in new[] { .17f, .48f, .83f }) flanges.Collar(Vector3.Lerp(a, b, t), along, radius, .20f);
                // Give the accessible span and both risers their actual pipe thickness.
                PipeCollider(path[0], path[1], radius);
                PipeCollider(path[3], path[6], radius);
                PipeCollider(path[8], path[9], radius);
            }
        }

        void PipeCollider(Vector3 a, Vector3 b, float radius)
        {
            var go = new GameObject("Salvage pipe");
            go.transform.SetParent(generated, false);
            go.transform.SetPositionAndRotation((a + b) * .5f, Quaternion.FromToRotation(Vector3.up, b - a));
            var body = go.AddComponent<CapsuleCollider>();
            go.AddComponent<FootstepSurface>().Finish = GameSound.StepMetal;
            body.radius = radius;
            body.height = Vector3.Distance(a, b) + 2 * radius;
        }

        void AddSceneryMesh(SceneryTubes tubes, string label, string family, string finish)
        {
            if (tubes.Empty) return;
            var entry = AstralSession.Instance.Catalog.Environment.Find(family);
            if (entry == null || !entry.Model) return;
            var finishes = (entry.Finishes ?? new Material[0]).Concat(entry.Model.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials));
            Material source = finishes.FirstOrDefault(m => m && m.name == finish) ?? finishes.FirstOrDefault(m => m);
            if (!source) return;
            if (!modelMaterials.TryGetValue((biome.Id,source), out var material)) material = source;
            var mesh = tubes.Build(label);
            combinedMeshes.Add(mesh);
            var go = new GameObject(label);
            go.transform.SetParent(generated, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
