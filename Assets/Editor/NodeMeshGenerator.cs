namespace GarMonkz.EditorTools
{
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.Rendering;

    /// <summary>
    /// Procedural, seeded generator for the high-detail mineable node formations. Every mesh is built in its own
    /// space and then fitted to a target bounds box (the bounds of the ORIGINAL mesh it replaces), so the new meshes
    /// sit exactly where the old ones did inside the node prefabs, the Mega-Geodes and the scene.
    /// </summary>
    public static class NodeMeshGenerator
    {
        public enum Kind
        {
            RockMatrix,     // "... Base ..."           layered craggy rock cradle / matrix with crevices + ridges
            BrokenStubs,    // "... Stubs ..."          cracked crystal / ore stumps + rubble left while broken
            SpireCluster,   // "... Parts ... Spire"    8-14 hexagonal spires + splinters + shards, fanning out
            GeodeRing,      // "Geode Z* Spires ...Spire" ring of inward-leaning spires lining a Mega-Geode
            GeodeGlow,      // "Geode Z* Spires <glow>" glowing crystal clusters around the Mega-Geode ring
            CoreCluster,    // "... Parts <crystal>"   inner glowing core cluster
            MetalChunks,    // "Ore Metal" / "Vault Gold" angular metallic chunks embedded at varied angles
            Veins,          // "Ore Vein"               mineral veins running over the rock
            Skip,
        }

        public static Kind Classify(string meshName)
        {
            if (meshName.StartsWith("Geode Z")) return meshName.EndsWith("Spire") ? Kind.GeodeRing : Kind.GeodeGlow;
            if (meshName.Contains(" Base ")) return Kind.RockMatrix;
            if (meshName.Contains(" Stubs ")) return Kind.BrokenStubs;
            if (meshName.Contains("Ore Metal") || meshName.Contains("Vault Gold")) return Kind.MetalChunks;
            if (meshName.Contains("Ore Vein")) return Kind.Veins;
            if (meshName.Contains(" Parts ")) return meshName.EndsWith("Spire") ? Kind.SpireCluster : Kind.CoreCluster;
            return Kind.Skip;
        }

        public static int StableSeed(string s)
        {
            unchecked
            {
                int h = 23;
                foreach (char c in s) h = h * 31 + c;
                return h & 0x7fffffff;
            }
        }

        /// <param name="detail">1 = light, 2 = high, 3 = ultra (default; ~10x the original triangle counts).</param>
        /// <param name="spireCount">Spires in this mesh (SpireCluster / GeodeRing).</param>
        public static Mesh Build(Kind kind, string name, Bounds target, int seed, int detail, int spireCount, bool oreStubs)
        {
            var b = new Builder(seed, Mathf.Clamp(detail, 1, 3));
            var ext = target.extents;
            switch (kind)
            {
                case Kind.RockMatrix: b.RockMatrix(ext, name.StartsWith("OreNode")); break;
                case Kind.BrokenStubs: b.BrokenStubs(ext, oreStubs); break;
                case Kind.SpireCluster: b.SpireCluster(ext, spireCount); break;
                case Kind.GeodeRing: b.GeodeRing(ext, spireCount); break;
                case Kind.GeodeGlow: b.GeodeGlow(ext); break;
                case Kind.CoreCluster: b.CoreCluster(ext); break;
                case Kind.MetalChunks: b.MetalChunks(ext, name.Contains("Gold")); break;
                case Kind.Veins: b.Veins(ext); break;
                default: return null;
            }
            b.FitTo(target);
            return b.ToMesh(name);
        }

        // ------------------------------------------------------------------------------------------------------------
        private sealed class Builder
        {
            private readonly List<Vector3> v = new List<Vector3>();
            private readonly List<Vector3> n = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> t = new List<int>();
            private readonly System.Random rng;
            private readonly int seed;
            private readonly int detail;

            public Builder(int seed, int detail)
            {
                this.seed = seed;
                this.detail = detail;
                rng = new System.Random(seed);
            }

            private float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            private int RI(int a, int bInclusive) => rng.Next(a, bInclusive + 1);
            private Vector3 RandomUnit() { var p = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)); return p.sqrMagnitude < 1e-4f ? Vector3.up : p.normalized; }

            // ---------- primitives --------------------------------------------------------------------------------
            /// <summary>Flat-shaded triangle, flipped if needed so its normal faces <paramref name="outward"/>.</summary>
            private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
            {
                var nor = Vector3.Cross(b - a, c - a);
                if (nor.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(nor, outward) < 0f) { var tmp = b; b = c; c = tmp; nor = -nor; }
                nor.Normalize();
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(nor); n.Add(nor); n.Add(nor);
                uv.Add(BoxUV(a, nor)); uv.Add(BoxUV(b, nor)); uv.Add(BoxUV(c, nor));
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                Tri(a, b, c, outward);
                Tri(a, c, d, outward);
            }

            private static Vector2 BoxUV(Vector3 p, Vector3 nor)
            {
                var an = new Vector3(Mathf.Abs(nor.x), Mathf.Abs(nor.y), Mathf.Abs(nor.z));
                const float s = 3f;
                if (an.y >= an.x && an.y >= an.z) return new Vector2(p.x, p.z) * s;
                if (an.x >= an.z) return new Vector2(p.z, p.y) * s;
                return new Vector2(p.x, p.y) * s;
            }

            // ---------- noise ------------------------------------------------------------------------------------
            private static float Hash(int x, int y, int z, int s)
            {
                unchecked
                {
                    int h = x * 374761393 + y * 668265263 + z * 1440662683 + s * 144665;
                    h = (h ^ (h >> 13)) * 1274126177;
                    h ^= h >> 16;
                    return (h & 0x7fffffff) / (float)int.MaxValue;
                }
            }

            private static float Noise(Vector3 p, int s)
            {
                int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
                float fx = p.x - x, fy = p.y - y, fz = p.z - z;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
                float a = Mathf.Lerp(Hash(x, y, z, s), Hash(x + 1, y, z, s), fx);
                float b = Mathf.Lerp(Hash(x, y + 1, z, s), Hash(x + 1, y + 1, z, s), fx);
                float c = Mathf.Lerp(Hash(x, y, z + 1, s), Hash(x + 1, y, z + 1, s), fx);
                float d = Mathf.Lerp(Hash(x, y + 1, z + 1, s), Hash(x + 1, y + 1, z + 1, s), fx);
                return Mathf.Lerp(Mathf.Lerp(a, b, fy), Mathf.Lerp(c, d, fy), fz);
            }

            private static float Fbm(Vector3 p, int s, int octaves)
            {
                float sum = 0f, amp = 0.5f, norm = 0f;
                for (int i = 0; i < octaves; i++) { sum += Noise(p, s + i * 17) * amp; norm += amp; p *= 2.07f; amp *= 0.5f; }
                return sum / norm; // 0..1
            }

            /// <summary>Narrow valleys where the noise crosses 0.5: 1 inside a crevice, 0 elsewhere.</summary>
            private static float Crevice(Vector3 p, int s, float sharpness)
            {
                float k = 1f - Mathf.Abs(Fbm(p, s, 3) * 2f - 1f);
                return Mathf.Pow(k, sharpness);
            }

            // ---------- icosphere --------------------------------------------------------------------------------
            private static void Icosphere(int subdivisions, out List<Vector3> verts, out List<int> tris)
            {
                float p = (1f + Mathf.Sqrt(5f)) * 0.5f;
                verts = new List<Vector3>
                {
                    new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                    new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                    new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
                };
                for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
                tris = new List<int>
                {
                    0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                    3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
                };
                for (int s = 0; s < subdivisions; s++)
                {
                    var cache = new Dictionary<long, int>();
                    var next = new List<int>(tris.Count * 4);
                    for (int i = 0; i < tris.Count; i += 3)
                    {
                        int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                        int ab = Mid(a, b, verts, cache), bc = Mid(b, c, verts, cache), ca = Mid(c, a, verts, cache);
                        next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                    }
                    tris = next;
                }
            }

            private static int Mid(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int i)) return i;
                verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                cache[key] = verts.Count - 1;
                return verts.Count - 1;
            }

            /// <summary>A craggy, noise-displaced rock lump (flat-shaded facets, crevices, ridges, flattened sunken base).</summary>
            private void RockLump(Vector3 center, Vector3 size, Quaternion rot, int subdivisions, float crevices, float floorY)
            {
                Icosphere(subdivisions, out var dirs, out var tris);
                int s = seed + RI(0, 100000);
                var offset = new Vector3(R(-50, 50), R(-50, 50), R(-50, 50));
                var pos = new Vector3[dirs.Count];
                for (int i = 0; i < dirs.Count; i++)
                {
                    var d = dirs[i];
                    var q = d * 2.2f + offset;
                    float r = 0.78f + 0.42f * Fbm(q, s, 4);                       // big lumpy shape
                    r += 0.10f * Mathf.Pow(1f - Mathf.Abs(Fbm(q * 2.6f, s + 5, 2) * 2f - 1f), 3f); // sharp ridges
                    r -= crevices * Crevice(q * 1.7f, s + 9, 7f);                  // deep narrow crevices
                    r -= 0.05f * Fbm(q * 7f, s + 13, 2);                           // fine grit
                    var p = center + rot * Vector3.Scale(d * r, size);
                    if (p.y < floorY) p.y = floorY - 0.002f * Fbm(q * 9f, s, 1);   // flat, sunk into the floor
                    pos[i] = p;
                }
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    var outward = rot * (dirs[a] + dirs[b] + dirs[c]);
                    Tri(pos[a], pos[b], pos[c], outward);
                }
            }

            /// <summary>Faceted crystal spire: an N-sided prism with irregular segments and a multi-facet point.</summary>
            private void Spire(Vector3 basePos, Vector3 dir, float length, float radius, int sides, float flatten = 1f)
            {
                dir.Normalize();
                var u = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
                var w = Vector3.Cross(dir, u);
                float twist = R(0f, Mathf.PI * 2f);
                int segs = 2 + detail * 2;
                float bodyFrac = R(0.62f, 0.78f);
                basePos -= dir * radius * 0.8f; // root it into the rock
                length += radius * 0.8f;

                var rings = new List<Vector3[]>();
                var centers = new List<Vector3>();
                for (int k = 0; k <= segs; k++)
                {
                    float f = (float)k / segs;
                    var c = basePos + dir * (length * bodyFrac * f);
                    float rr = radius * (1f - 0.16f * f) * R(0.96f, 1.04f);
                    var ring = new Vector3[sides];
                    for (int i = 0; i < sides; i++)
                    {
                        float a = twist + i * Mathf.PI * 2f / sides + R(-0.06f, 0.06f);
                        ring[i] = c + (u * Mathf.Cos(a) * flatten + w * Mathf.Sin(a)) * rr * R(0.95f, 1.05f);
                    }
                    rings.Add(ring); centers.Add(c);
                }
                // terminating facets: a narrower shoulder ring, then the apex (slightly off-axis like real quartz)
                var top = centers[centers.Count - 1];
                var shoulderC = top + dir * length * (1f - bodyFrac) * R(0.35f, 0.5f);
                var shoulder = new Vector3[sides];
                for (int i = 0; i < sides; i++) shoulder[i] = shoulderC + (rings[rings.Count - 1][i] - top) * R(0.42f, 0.55f);
                rings.Add(shoulder); centers.Add(shoulderC);
                var apex = basePos + dir * length + (u * R(-1f, 1f) + w * R(-1f, 1f)) * radius * 0.18f;

                for (int k = 0; k < rings.Count - 1; k++)
                    for (int i = 0; i < sides; i++)
                    {
                        int j = (i + 1) % sides;
                        var mid = (rings[k][i] + rings[k][j] + rings[k + 1][i] + rings[k + 1][j]) * 0.25f;
                        var axis = (centers[k] + centers[k + 1]) * 0.5f;
                        Quad(rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i], mid - axis);
                    }
                var last = rings[rings.Count - 1];
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    var mid = (last[i] + last[j] + apex) / 3f;
                    Tri(last[i], last[j], apex, mid - shoulderC + dir * 0.001f);
                }
                var bottom = rings[0];
                for (int i = 0; i < sides; i++) Tri(bottom[i], bottom[(i + 1) % sides], centers[0], -dir);
            }

            /// <summary>Angular, irregular metallic chunk (randomised icosahedron, stretched + rotated).</summary>
            private void Chunk(Vector3 center, float size, float stretch)
            {
                Icosphere(detail >= 3 ? 1 : 0, out var dirs, out var tris);
                var rot = RandRot(rng);
                var axisScale = new Vector3(stretch, R(0.7f, 1f), R(0.6f, 0.95f));
                var pos = new Vector3[dirs.Count];
                for (int i = 0; i < dirs.Count; i++)
                    pos[i] = center + rot * Vector3.Scale(dirs[i] * R(0.72f, 1.2f), axisScale) * size;
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    Tri(pos[a], pos[b], pos[c], rot * Vector3.Scale(dirs[a] + dirs[b] + dirs[c], axisScale));
                }
            }

            private static Quaternion RandRot(System.Random r) =>
                Quaternion.Euler((float)r.NextDouble() * 360f, (float)r.NextDouble() * 360f, (float)r.NextDouble() * 360f);

            /// <summary>Flattened tube following a path (mineral vein).</summary>
            private void Tube(List<Vector3> path, float width, float thickness, Vector3 up)
            {
                int sides = 4 + detail * 2;
                Vector3[] prev = null; Vector3 prevC = Vector3.zero;
                for (int k = 0; k < path.Count; k++)
                {
                    var fwd = (path[Mathf.Min(k + 1, path.Count - 1)] - path[Mathf.Max(k - 1, 0)]).normalized;
                    var side = Vector3.Cross(up, fwd).normalized;
                    var nrm = Vector3.Cross(fwd, side).normalized;
                    float taper = Mathf.Sin(Mathf.PI * (k + 0.5f) / path.Count);
                    var ring = new Vector3[sides];
                    for (int i = 0; i < sides; i++)
                    {
                        float a = i * Mathf.PI * 2f / sides;
                        ring[i] = path[k] + side * Mathf.Cos(a) * width * taper + nrm * Mathf.Sin(a) * thickness * taper;
                    }
                    if (prev != null)
                        for (int i = 0; i < sides; i++)
                        {
                            int j = (i + 1) % sides;
                            var mid = (ring[i] + ring[j] + prev[i] + prev[j]) * 0.25f;
                            Quad(prev[i], prev[j], ring[j], ring[i], mid - (path[k] + prevC) * 0.5f);
                        }
                    prev = ring; prevC = path[k];
                }
            }

            // ---------- formations -------------------------------------------------------------------------------
            public void RockMatrix(Vector3 ext, bool ore)
            {
                int sub = detail; // ultra: 1280-facet main mass + fused slabs + rubble = ~10x the old base
                float floorY = 0f;
                // the main cradle: a wide, low, craggy mass partly sunk into the floor
                RockLump(new Vector3(0f, ext.y * 0.35f, 0f), new Vector3(ext.x * 0.95f, ext.y * (ore ? 1.25f : 1.1f), ext.z * 0.95f),
                         Quaternion.Euler(0f, R(0, 360), 0f), sub, ore ? 0.16f : 0.12f, floorY);
                // layered secondary slabs / boulders fused around it
                int extra = 4 + detail;
                for (int i = 0; i < extra; i++)
                {
                    float a = i * Mathf.PI * 2f / extra + R(-0.3f, 0.3f);
                    float r = R(0.45f, 0.75f);
                    var c = new Vector3(Mathf.Cos(a) * ext.x * r, ext.y * R(0.1f, 0.45f), Mathf.Sin(a) * ext.z * r);
                    float s = R(0.32f, 0.5f);
                    RockLump(c, new Vector3(ext.x * s, ext.y * R(0.55f, 0.95f), ext.z * s * R(0.7f, 1.1f)),
                             Quaternion.Euler(R(-20, 20), R(0, 360), R(-20, 20)), i < 3 ? sub : Mathf.Max(1, sub - 1), 0.12f, floorY);
                }
                // loose rubble / pebbles around the foot
                int pebbles = 6 + detail * 4;
                for (int i = 0; i < pebbles; i++)
                {
                    float a = R(0, Mathf.PI * 2f), r = R(0.7f, 1f);
                    var c = new Vector3(Mathf.Cos(a) * ext.x * r, ext.y * 0.05f, Mathf.Sin(a) * ext.z * r);
                    float s = R(0.05f, 0.12f);
                    RockLump(c, new Vector3(ext.x * s, ext.y * s * 1.6f, ext.z * s), RandRot(rng), 1, 0.05f, floorY);
                }
            }

            public void BrokenStubs(Vector3 ext, bool ore)
            {
                int count = 8 + detail * 2;
                float h = ext.y * 2f;
                for (int i = 0; i < count; i++)
                {
                    float a = i * Mathf.PI * 2f / count + R(-0.25f, 0.25f);
                    float r = i == 0 ? 0f : R(0.25f, 0.85f);
                    var basePos = new Vector3(Mathf.Cos(a) * ext.x * r, 0f, Mathf.Sin(a) * ext.z * r);
                    var dir = (Vector3.up + new Vector3(basePos.x, 0f, basePos.z).normalized * r * R(0.3f, 0.9f)).normalized;
                    if (ore) Chunk(basePos + Vector3.up * h * 0.3f, Mathf.Min(ext.x, ext.z) * R(0.12f, 0.2f), R(1f, 1.5f));
                    else BrokenStub(basePos, dir, h * R(0.35f, 1f), Mathf.Min(ext.x, ext.z) * R(0.1f, 0.18f));
                }
                int chips = 10 + detail * 6;
                for (int i = 0; i < chips; i++)
                {
                    float a = R(0, Mathf.PI * 2f), r = R(0.2f, 1f);
                    Chunk(new Vector3(Mathf.Cos(a) * ext.x * r, h * 0.05f, Mathf.Sin(a) * ext.z * r), Mathf.Min(ext.x, ext.z) * R(0.04f, 0.08f), R(1f, 1.6f));
                }
            }

            /// <summary>A snapped-off crystal stump: hex prism with a jagged, fractured top.</summary>
            private void BrokenStub(Vector3 basePos, Vector3 dir, float height, float radius)
            {
                const int sides = 6;
                var u = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
                var w = Vector3.Cross(dir, u);
                basePos -= dir * radius;
                var bottom = new Vector3[sides];
                var top = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    var off = (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * radius;
                    bottom[i] = basePos + off;
                    top[i] = basePos + off * 0.92f + dir * (height * R(0.55f, 1f)); // jagged break line
                }
                var topC = basePos + dir * height * R(0.45f, 0.7f); // fracture dips in the middle
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    var mid = (bottom[i] + bottom[j] + top[i] + top[j]) * 0.25f;
                    Quad(bottom[i], bottom[j], top[j], top[i], mid - (basePos + dir * height * 0.5f));
                    Tri(top[i], top[j], topC, dir);
                }
            }

            // Tilt convention: AngleAxis(+a, Cross(up, outward)) * up leans the spire OUTWARD, -a leans it inward.
        public void SpireCluster(Vector3 ext, int count)
            {
                count = Mathf.Max(1, count);
                float h = ext.y * 2f;
                float baseR = Mathf.Min(ext.x, ext.z);
                for (int i = 0; i < count; i++)
                {
                    bool centre = i == 0;
                    float a = i * Mathf.PI * 2f / Mathf.Max(1, count - 1) + R(-0.35f, 0.35f);
                    float r = centre ? R(0f, 0.08f) : R(0.22f, 0.62f);
                    var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var basePos = outward * baseR * r + Vector3.up * R(0f, h * 0.05f);
                    float tilt = centre ? R(0f, 10f) : Mathf.Lerp(14f, 52f, r / 0.62f) + R(-6f, 6f);
                    var side = Vector3.Cross(Vector3.up, outward);
                    var dir = Quaternion.AngleAxis(tilt, side) * Vector3.up;             // leans outward
                    dir = Quaternion.AngleAxis(R(-12f, 12f), Vector3.up) * dir;          // natural spread
                    float len = centre ? h : h * Mathf.Lerp(0.9f, 0.42f, r / 0.62f) * R(0.8f, 1.08f);
                    float rad = len * R(0.1f, 0.15f);
                    Spire(basePos, dir, len, rad, 6);
                    // base splinters jutting outward
                    int splinters = 1 + detail / 2 + (centre ? 0 : 1);
                    for (int k = 0; k < splinters; k++)
                    {
                        var sd = Quaternion.AngleAxis(R(50f, 72f), Vector3.Cross(Vector3.up, Quaternion.AngleAxis(R(-60, 60), Vector3.up) * outward)) * Vector3.up;
                        float sl = len * R(0.18f, 0.32f);
                        Spire(basePos + RandomUnit().Flat() * rad * 1.4f, sd, sl, sl * R(0.12f, 0.18f), RI(0, 1) == 0 ? 4 : 6);
                    }
                }
                // sharp crystalline shards (thin blades) scattered around the foot
                int shards = 4 + detail * 2;
                for (int i = 0; i < shards; i++)
                {
                    float a = R(0, Mathf.PI * 2f);
                    var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var dir = Quaternion.AngleAxis(R(30f, 65f), Vector3.Cross(Vector3.up, outward)) * Vector3.up; // outward
                    float sl = h * R(0.12f, 0.24f);
                    Spire(outward * baseR * R(0.5f, 0.85f), dir, sl, sl * 0.1f, 4, R(0.35f, 0.55f));
                }
            }

            public void GeodeRing(Vector3 ext, int count)
            {
                float h = ext.y * 2f;
                for (int i = 0; i < count; i++)
                {
                    float a = i * Mathf.PI * 2f / count + R(-0.15f, 0.15f);
                    var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var basePos = new Vector3(outward.x * ext.x, 0f, outward.z * ext.z) * R(0.82f, 0.95f) + Vector3.up * h * R(0f, 0.2f);
                    var side = Vector3.Cross(Vector3.up, outward);
                    var dir = Quaternion.AngleAxis(-R(18f, 42f), side) * Vector3.up; // leans INTO the geode
                    float len = h * R(0.7f, 1f);
                    Spire(basePos, dir, len, len * R(0.09f, 0.13f), 6);
                    for (int k = 0; k < 1 + detail / 2; k++)
                    {
                        float sl = len * R(0.2f, 0.35f);
                        var sd = Quaternion.AngleAxis(R(45f, 70f), Vector3.Cross(Vector3.up, -outward)) * Vector3.up;
                        Spire(basePos + side * R(-1f, 1f) * len * 0.12f, sd, sl, sl * 0.14f, RI(0, 1) == 0 ? 4 : 6);
                    }
                }
            }

            public void GeodeGlow(Vector3 ext)
            {
                int clusters = 6 + detail * 2;
                float h = ext.y * 2f;
                for (int i = 0; i < clusters; i++)
                {
                    float a = i * Mathf.PI * 2f / clusters + R(-0.25f, 0.25f);
                    var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var c = new Vector3(outward.x * ext.x, 0f, outward.z * ext.z) * R(0.6f, 0.9f) + Vector3.up * h * R(0.1f, 0.85f);
                    int gems = 3 + detail;
                    for (int k = 0; k < gems; k++)
                    {
                        var dir = (-outward + RandomUnit() * 0.7f + Vector3.up * 0.3f).normalized;
                        float l = Mathf.Min(ext.x, ext.z) * R(0.12f, 0.24f);
                        Spire(c + RandomUnit() * l * 0.2f, dir, l, l * R(0.16f, 0.24f), 6);
                    }
                }
            }

            public void CoreCluster(Vector3 ext)
            {
                // a dense knot of short, fat glowing crystals radiating from a hidden centre + a few loose gems
                float size = Mathf.Min(ext.x, Mathf.Min(ext.y, ext.z));
                var centre = new Vector3(0f, ext.y * 0.5f, 0f);
                int count = 7 + detail * 2;
                for (int i = 0; i < count; i++)
                {
                    var dir = (RandomUnit() + Vector3.up * 1.1f).normalized;
                    float l = size * R(0.9f, 1.6f);
                    Spire(centre - dir * size * 0.3f, dir, l, l * R(0.2f, 0.3f), 6);
                }
                int gems = 3 + detail;
                for (int i = 0; i < gems; i++)
                {
                    var dir = RandomUnit();
                    if (dir.y < -0.2f) dir.y = -dir.y;
                    float l = size * R(0.5f, 0.8f);
                    Spire(centre + dir * size * R(0.4f, 0.8f) - dir * l * 0.5f, dir, l, l * 0.3f, RI(0, 1) == 0 ? 4 : 6);
                }
            }

            public void MetalChunks(Vector3 ext, bool gold)
            {
                int count = (gold ? 10 : 12) + detail * 2;
                float size = Mathf.Min(ext.x, ext.z);
                for (int i = 0; i < count; i++)
                {
                    float a = i * Mathf.PI * 2f / count + R(-0.3f, 0.3f);
                    float r = gold ? R(0.55f, 0.95f) : R(0.2f, 0.95f);
                    var c = new Vector3(Mathf.Cos(a) * ext.x * r, ext.y * (gold ? R(0.2f, 0.8f) : R(0.15f, 1.6f) * (1.1f - r * 0.6f)), Mathf.Sin(a) * ext.z * r);
                    Chunk(c, size * (gold ? R(0.1f, 0.17f) : R(0.11f, 0.22f)), gold ? R(1f, 1.3f) : R(1.2f, 2f));
                }
            }

            public void Veins(Vector3 ext)
            {
                int veins = 4 + detail;
                for (int i = 0; i < veins; i++)
                {
                    var path = new List<Vector3>();
                    float a0 = R(0, Mathf.PI * 2f), sweep = R(0.8f, 1.8f) * (RI(0, 1) == 0 ? 1f : -1f);
                    float r0 = R(0.3f, 1f), r1 = R(0.3f, 1f);
                    int pts = 8 + detail * 4;
                    for (int k = 0; k < pts; k++)
                    {
                        float f = (float)k / (pts - 1);
                        float a = a0 + sweep * f;
                        float r = Mathf.Lerp(r0, r1, f) + 0.08f * Mathf.Sin(f * 9f + i);
                        float y = ext.y * 2f * (1f - 0.6f * r * r) + R(-0.03f, 0.03f) * ext.y;
                        path.Add(new Vector3(Mathf.Cos(a) * ext.x * r, y, Mathf.Sin(a) * ext.z * r));
                    }
                    float wdt = Mathf.Min(ext.x, ext.z) * R(0.03f, 0.06f);
                    Tube(path, wdt, wdt * 0.45f, Vector3.up);
                }
            }

            // ---------- output -----------------------------------------------------------------------------------
            /// <summary>Remaps the built geometry onto the target bounds (per axis) and fixes the normals.</summary>
            public void FitTo(Bounds target)
            {
                if (v.Count == 0) return;
                var b = new Bounds(v[0], Vector3.zero);
                foreach (var p in v) b.Encapsulate(p);
                var src = b.size; var dst = target.size;
                var k = new Vector3(src.x > 1e-6f ? dst.x / src.x : 1f, src.y > 1e-6f ? dst.y / src.y : 1f, src.z > 1e-6f ? dst.z / src.z : 1f);
                for (int i = 0; i < v.Count; i++)
                {
                    v[i] = target.min + Vector3.Scale(v[i] - b.min, k);
                    var nn = new Vector3(n[i].x / k.x, n[i].y / k.y, n[i].z / k.z);
                    n[i] = nn.sqrMagnitude > 1e-12f ? nn.normalized : n[i];
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                return m;
            }
        }

        private static Vector3 Flat(this Vector3 p) => new Vector3(p.x, 0f, p.z);
    }
}
