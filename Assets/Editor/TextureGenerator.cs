using System.IO;
using UnityEditor;
using UnityEngine;

namespace BattlegroundX.EditorTools
{
    /// <summary>
    /// Procedural, seamlessly-tileable texture generation for the map.
    /// Runs in the editor (CI calls EnsureGenerated before scene generation,
    /// or use the BattlegroundX/Generate Textures menu). Deterministic seeds:
    /// re-running produces byte-identical files.
    /// License: all textures are generated here — no third-party assets.
    /// </summary>
    public static class TextureGenerator
    {
        public const string Dir = "Assets/Textures/generated";
        private const int Size = 256;

        public enum Kind
        {
            Grass, Dirt, Asphalt, Stone, Brick, Concrete, Wood, Metal, Fabric, Leaf
        }

        [MenuItem("BattlegroundX/Generate Textures")]
        public static void GenerateMenu() => EnsureGenerated(true);

        /// <summary>Idempotent: writes any missing PNGs and imports them.</summary>
        public static void EnsureGenerated(bool force = false)
        {
            if (!Directory.Exists(Dir))
                Directory.CreateDirectory(Dir);

            foreach (Kind kind in System.Enum.GetValues(typeof(Kind)))
            {
                string path = $"{Dir}/{kind}.png";
                if (!force && File.Exists(path)) continue;

                var tex = Generate(kind);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            AssetDatabase.SaveAssets();
        }

        // ── public per-kind entry (used by tests / manual regeneration) ──────

        public static Texture2D Generate(Kind kind)
        {
            var rng = new System.Random(1000 + (int)kind);
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;

            switch (kind)
            {
                case Kind.Grass:    FillGrass(tex, rng);    break;
                case Kind.Dirt:     FillDirt(tex, rng);     break;
                case Kind.Asphalt:  FillAsphalt(tex, rng);   break;
                case Kind.Stone:    FillStone(tex, rng);     break;
                case Kind.Brick:    FillBrick(tex, rng);     break;
                case Kind.Concrete: FillConcrete(tex, rng);  break;
                case Kind.Wood:     FillWood(tex, rng);      break;
                case Kind.Metal:    FillMetal(tex, rng);     break;
                case Kind.Fabric:   FillFabric(tex, rng);    break;
                case Kind.Leaf:     FillLeaf(tex, rng);      break;
            }

            tex.Apply();
            return tex;
        }

        // ── tileable value-noise core ────────────────────────────────────────

        private static float[,] NoiseGrid(int cells, System.Random rng)
        {
            var g = new float[cells, cells];
            for (int y = 0; y < cells; y++)
                for (int x = 0; x < cells; x++)
                    g[x, y] = (float)rng.NextDouble();
            return g;
        }

        private static float SampleGrid(float[,] g, float u, float v)
        {
            int n = g.GetLength(0);
            float fx = u * n, fy = v * n;
            int x0 = ((int)Mathf.Floor(fx)) % n, y0 = ((int)Mathf.Floor(fy)) % n;
            int x1 = (x0 + 1) % n,             y1 = (y0 + 1) % n;
            float tx = fx - Mathf.Floor(fx),    ty = fy - Mathf.Floor(fy);
            tx = tx * tx * (3f - 2f * tx);      // smoothstep
            ty = ty * ty * (3f - 2f * ty);
            float a = g[x0, y0], b = g[x1, y0], c = g[x0, y1], d = g[x1, y1];
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        /// <summary>One noise layer (wrapper avoids jagged/multidim rank pitfalls).</summary>
        private sealed class Octave
        {
            public float[,] G;
        }

        /// <summary>Fractal tileable noise in [0,1].</summary>
        private static float Fbm(float u, float v, Octave[] octaves)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int i = 0; i < octaves.Length; i++)
            {
                sum += SampleGrid(octaves[i].G, u, v) * amp;
                norm += amp;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        private static Octave[] MakeOctaves(int baseCells, int count, System.Random rng)
        {
            var arr = new Octave[count];
            int cells = baseCells;
            for (int i = 0; i < count; i++)
            {
                arr[i] = new Octave { G = NoiseGrid(cells, rng) };
                cells *= 2;
            }
            return arr;
        }

        private static void SetPx(Texture2D tex, int x, int y, Color c)
        {
            tex.SetPixel((x % Size + Size) % Size, (y % Size + Size) % Size, c);
        }

        // ── fillers ──────────────────────────────────────────────────────────

        private static void FillGrass(Texture2D tex, System.Random rng)
        {
            var oct = MakeOctaves(4, 4, rng);
            var patch = MakeOctaves(3, 2, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                float n = Fbm(u, v, oct);
                float yellow = Mathf.Clamp01(Fbm(u, v, patch) - 0.55f) * 2f; // dry patches
                var c = new Color(0.24f + n * 0.16f, 0.44f + n * 0.20f, 0.12f + n * 0.08f);
                c = Color.Lerp(c, new Color(0.55f, 0.52f, 0.20f), yellow * 0.5f);
                SetPx(tex, x, y, c);
            }
            // blade strokes
            for (int i = 0; i < 5200; i++)
            {
                int x = rng.Next(Size), y = rng.Next(Size);
                float up = (float)rng.NextDouble();
                var base0 = up > 0.5f
                    ? new Color(0.30f, 0.55f, 0.16f)
                    : new Color(0.16f, 0.34f, 0.10f);
                int len = 2 + rng.Next(3);
                for (int s = 0; s < len; s++)
                    SetPx(tex, x + rng.Next(-1, 2), y + s, base0);
            }
        }

        private static void FillDirt(Texture2D tex, System.Random rng)
        {
            var oct = MakeOctaves(5, 4, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float n = Fbm((float)x / Size, (float)y / Size, oct);
                SetPx(tex, x, y, new Color(0.36f + n * 0.16f, 0.27f + n * 0.12f, 0.18f + n * 0.08f));
            }
            // pebbles
            for (int i = 0; i < 150; i++)
            {
                int cx = rng.Next(Size), cy = rng.Next(Size);
                int r = 1 + rng.Next(3);
                var stone = new Color(0.5f + (float)rng.NextDouble() * 0.2f,
                                      0.47f + (float)rng.NextDouble() * 0.2f,
                                      0.42f + (float)rng.NextDouble() * 0.2f);
                for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                    if (dx * dx + dy * dy <= r * r) SetPx(tex, cx + dx, cy + dy, stone);
            }
        }

        private static void FillAsphalt(Texture2D tex, System.Random rng)
        {
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float s = (float)rng.NextDouble();
                float g = 0.14f + s * 0.07f;
                SetPx(tex, x, y, new Color(g, g, g + 0.01f));
            }
            // light aggregate stones
            for (int i = 0; i < 260; i++)
            {
                int x = rng.Next(Size), y = rng.Next(Size);
                float g = 0.30f + (float)rng.NextDouble() * 0.18f;
                SetPx(tex, x, y, new Color(g, g, g));
                if (rng.Next(2) == 0) SetPx(tex, x + 1, y, new Color(g * 0.9f, g * 0.9f, g * 0.9f));
            }
        }

        private static void FillStone(Texture2D tex, System.Random rng)
        {
            var oct = MakeOctaves(4, 4, rng);
            var crack = MakeOctaves(6, 2, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                float n = Fbm(u, v, oct);
                float g = 0.42f + n * 0.30f;
                var c = new Color(g, g * 0.98f, g * 0.94f);
                // cracks where a second noise band is thin
                float ck = Fbm(u, v, crack);
                if (Mathf.Abs(ck - 0.5f) < 0.02f) c *= 0.55f;
                SetPx(tex, x, y, c);
            }
        }

        private static void FillBrick(Texture2D tex, System.Random rng)
        {
            int rows = 8;                 // 32 px per row
            int rowH = Size / rows;       // 32
            int brickW = 64;              // 2 bricks per row
            int mortar = 3;

            var oct = MakeOctaves(8, 3, rng);
            for (int y = 0; y < Size; y++)
            {
                int row = y / rowH;
                int offset = (row % 2) * (brickW / 2);
                for (int x = 0; x < Size; x++)
                {
                    int lx = (x + offset) % brickW;
                    int ly = y % rowH;
                    Color c;
                    if (ly < mortar || lx < mortar)
                    {
                        c = new Color(0.72f, 0.70f, 0.66f);              // mortar
                    }
                    else
                    {
                        int id = (row * 31 + ((x + offset) / brickW) * 17) % 7;
                        float tint = 0.85f + id * 0.03f;                 // per-brick jitter
                        var baseBrick = new Color(0.62f, 0.33f, 0.24f) * tint;
                        float n = Fbm((float)x / Size, (float)y / Size, oct);
                        c = baseBrick * (0.88f + n * 0.24f);
                        if (ly >= rowH - 1) c *= 0.82f;                  // bottom shade
                    }
                    SetPx(tex, x, y, c);
                }
            }
        }

        private static void FillConcrete(Texture2D tex, System.Random rng)
        {
            var oct = MakeOctaves(3, 3, rng);
            var stain = MakeOctaves(4, 2, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                float speck = (float)rng.NextDouble();
                float n = Fbm(u, v, oct);
                float g = 0.62f + n * 0.14f + (speck - 0.5f) * 0.06f;
                var c = new Color(g, g, g * 0.98f);
                float st = Mathf.Clamp01(Fbm(u, v, stain) - 0.6f) * 1.6f;
                c = Color.Lerp(c, new Color(0.42f, 0.42f, 0.40f), st * 0.45f);
                SetPx(tex, x, y, c);
            }
            // form-tie dots
            for (int i = 0; i < 24; i++)
            {
                int cx = rng.Next(Size), cy = rng.Next(Size);
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    if (dx * dx + dy * dy <= 4)
                        SetPx(tex, cx + dx, cy + dy, new Color(0.45f, 0.45f, 0.44f));
            }
        }

        private static void FillWood(Texture2D tex, System.Random rng)
        {
            var warp = MakeOctaves(4, 3, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                float w = Fbm(u, v, warp);
                // horizontal planks: 4 planks (64 px), grain along x
                int plank = y / 64;
                float plankTint = 0.9f + (plank % 3) * 0.05f;
                float grain = Mathf.Sin((v * 16f + w * 4f) * Mathf.PI) * 0.5f + 0.5f;
                float line = Mathf.Pow(grain, 3f);
                var c = new Color(0.55f, 0.40f, 0.24f) * plankTint;
                c *= 0.82f + line * 0.30f;
                if (y % 64 < 3) c *= 0.55f;                 // plank gap
                SetPx(tex, x, y, c);
            }
        }

        private static void FillMetal(Texture2D tex, System.Random rng)
        {
            // brushed horizontal streaks
            var rowBias = new float[Size];
            for (int y = 0; y < Size; y++) rowBias[y] = ((float)rng.NextDouble() - 0.5f) * 0.06f;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float s = (float)rng.NextDouble() * 0.05f;
                float g = 0.46f + rowBias[y] + s;
                SetPx(tex, x, y, new Color(g, g, g + 0.02f));
            }
            // rivets every 64 px
            for (int ry = 32; ry < Size; ry += 64)
            for (int rx = 32; rx < Size; rx += 64)
            {
                for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    if (dx * dx + dy * dy <= 9)
                        SetPx(tex, rx + dx, ry + dy, new Color(0.58f, 0.58f, 0.60f));
            }
            // rust patches
            var rust = MakeOctaves(5, 3, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float n = Fbm((float)x / Size, (float)y / Size, rust);
                if (n > 0.66f)
                {
                    var cur = tex.GetPixel(x, y);
                    float k = Mathf.Clamp01((n - 0.66f) * 3f);
                    SetPx(tex, x, y, Color.Lerp(cur, new Color(0.52f, 0.28f, 0.12f), k * 0.8f));
                }
            }
        }

        private static void FillFabric(Texture2D tex, System.Random rng)
        {
            // woven hessian: alternating 4 px dashes
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                bool horiz = ((y / 4) + (x / 8)) % 2 == 0;
                float n = (float)rng.NextDouble() * 0.08f;
                float g;
                if (horiz) g = 0.66f + n; else g = 0.56f + n;
                SetPx(tex, x, y, new Color(g, g * 0.90f, g * 0.66f));   // tan
            }
            var oct = MakeOctaves(6, 2, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float n = Fbm((float)x / Size, (float)y / Size, oct);
                if (n > 0.62f)
                {
                    var c = tex.GetPixel(x, y);
                    SetPx(tex, x, y, c * (0.85f + n * 0.2f));            // stains
                }
            }
        }

        private static void FillLeaf(Texture2D tex, System.Random rng)
        {
            var oct = MakeOctaves(5, 4, rng);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float n = Fbm((float)x / Size, (float)y / Size, oct);
                SetPx(tex, x, y, new Color(0.10f + n * 0.14f, 0.34f + n * 0.30f, 0.08f + n * 0.10f));
            }
            // leaf dabs
            for (int i = 0; i < 900; i++)
            {
                int x = rng.Next(Size), y = rng.Next(Size);
                var c = rng.Next(2) == 0
                    ? new Color(0.16f, 0.46f, 0.10f)
                    : new Color(0.30f, 0.58f, 0.16f);
                SetPx(tex, x, y, c);
                SetPx(tex, x + 1, y, c * 0.9f);
                SetPx(tex, x, y + 1, c * 1.05f);
            }
        }
    }
}
