// Ndebele-style art generator for Unity.
// C# port of morabaraba-frontend/src/app/ndebele-art (the Angular/SVG version).
// The RNG and every random draw match the web version, so the same seed gives
// the same picture in both.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Obomvu.NdebeleArt
{
    /// <summary>Small deterministic PRNG (mulberry32) so every artwork is reproducible from its seed.</summary>
    public sealed class SeededRandom
    {
        private uint state;

        public SeededRandom(uint seed) { state = seed; }

        /// <summary>Double in [0, 1).</summary>
        public double Next()
        {
            unchecked
            {
                state += 0x6D2B79F5u;
                uint t = state;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        /// <summary>Integer in [min, max] inclusive.</summary>
        public int Int(int min, int max) => min + (int)Math.Floor(Next() * (max - min + 1));

        public bool Chance(double probability) => Next() < probability;

        public T Pick<T>(IReadOnlyList<T> items) => items[(int)Math.Floor(Next() * items.Count)];

        public static uint RandomSeed() => unchecked((uint)Guid.NewGuid().GetHashCode());
    }

    public sealed class NdebelePalette
    {
        public readonly string Name;
        /// <summary>Ordered so that neighbouring colours sit well together.</summary>
        public readonly Color32[] Colours;

        public NdebelePalette(string name, params uint[] rgb)
        {
            Name = name;
            Colours = Array.ConvertAll(rgb, NdebeleArt.Hex);
        }
    }

    /// <summary>
    /// A continuous field over the whole board. Colour bands are cut from it, so
    /// shapes flow across block boundaries. Arguments: U = |horizontal distance from centre|,
    /// V = |vertical distance|, sv = signed vertical distance (down is +), in lattice units.
    /// </summary>
    public sealed class NdebelePattern
    {
        public string Name;
        /// <summary>Approximate maximum field value over the board.</summary>
        public double Range;
        public Func<double, double, double, double> Field;
    }

    public enum Teeth { Never, Sometimes, Always }

    public sealed class PatternDefinition
    {
        public string Name;
        /// <summary>Needs the finer triangle lattice to read well.</summary>
        public bool FineOnly;
        /// <summary>Whether edges are cut with sawtooth "teeth" (a half-step offset).</summary>
        public Teeth Teeth;
        public Func<double, SeededRandom, NdebelePattern> Create;
    }

    /// <summary>A colour boundary to outline, in lattice units (origin top-left, y down).</summary>
    public struct Segment
    {
        public float X1, Y1, X2, Y2;
        public Segment(float x1, float y1, float x2, float y2) { X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; }
    }

    /// <summary>A generated artwork, ready to rasterise.</summary>
    public sealed class NdebeleArtwork
    {
        public uint Seed;
        public string Title;
        public string PatternName;
        public string PaletteName;
        public Color32[] Palette;

        /// <summary>Lattice squares per side (8 or 16). Each square is cut into 4 triangles.</summary>
        public int Lattice;
        /// <summary>
        /// Colour of each triangle: [gy, gx, side], side 0=top 1=right 2=bottom 3=left.
        /// Values are palette indices, or <see cref="NdebeleArt.InkId"/> / <see cref="NdebeleArt.WhiteId"/>.
        /// </summary>
        public int[,,] Cells;
        /// <summary>Edges where two colours meet.</summary>
        public List<Segment> Outline;

        // Stroke widths in the web version's 800-unit coordinate space.
        public float OutlineWidth;
        public float GridWidth = 8f;
        public float FrameWidth = 18f;

        /// <summary>Seed in the same base-36 form the website shows.</summary>
        public string SeedCode => NdebeleArt.ToSeedCode(Seed);

        public Color32 ColourOf(int id) =>
            id == NdebeleArt.InkId ? NdebeleArt.Ink :
            id == NdebeleArt.WhiteId ? NdebeleArt.White :
            Palette[id];
    }

    public static class NdebeleArt
    {
        public const int Grid = 8;            // 8 x 8 blocks
        public const float ReferenceSize = 800f; // web version's SVG size; stroke widths are relative to it
        public const int InkId = -1;
        public const int WhiteId = -2;

        public static readonly Color32 Ink = Hex(0x141414);
        public static readonly Color32 White = Hex(0xF6F1E3);

        public static readonly NdebelePalette[] Palettes =
        {
            new NdebelePalette("Classic",     0xF4C20D, 0xE0301E, 0x1B4FA0, 0x2E9E4F, 0xF28C28),
            new NdebelePalette("Sunrise",     0xFFD23F, 0xF28C28, 0xE4572E, 0xC2185B, 0x6A1B9A),
            new NdebelePalette("Sky & Earth", 0x2E86DE, 0x48C9B0, 0xF4D03F, 0xE67E22, 0xC0392B),
            new NdebelePalette("Rose",        0xE85D9A, 0xF7B32B, 0x2A9DF4, 0x6C3FB5, 0xF25F5C),
            new NdebelePalette("Garden",      0x2D9F4E, 0x9ACD32, 0xF6C21C, 0x1C6EB4, 0xE94F37),
            new NdebelePalette("Ochre",       0xE9A23B, 0xB5452E, 0x2C5D8F, 0x5AA9A0, 0xF2D16B),
            new NdebelePalette("Lagoon",      0x0E7C86, 0x3FB6D9, 0xF5D547, 0xF07C2A, 0xD7263D),
        };

        /// <summary>Triangle wave: 0 at multiples of 2p, p at odd multiples of p.</summary>
        private static double Tri(double x, double p) => p - Math.Abs((x % (2 * p)) - p);

        private static NdebelePattern P(double range, Func<double, double, double, double> field) =>
            new NdebelePattern { Range = range, Field = field };

        public static readonly PatternDefinition[] Patterns =
        {
            new PatternDefinition { Name = "Diamonds",  Create = (h, r) => P(2 * h, (U, V, sv) => U + V) },
            new PatternDefinition { Name = "Hourglass", Create = (h, r) => P(h,     (U, V, sv) => Math.Abs(U - V)) },
            new PatternDefinition { Name = "Chevrons",  Create = (h, r) => P(3 * h, (U, V, sv) => U - sv + h) },
            new PatternDefinition { Name = "Star", Teeth = Teeth.Sometimes,
                Create = (h, r) => P(2 * h, (U, V, sv) => 2 * Math.Max(U, V) - Math.Min(U, V)) },
            new PatternDefinition { Name = "Gateway", Teeth = Teeth.Sometimes,
                Create = (h, r) => P(3 * h, (U, V, sv) => U + V + Math.Max(U, V)) },
            new PatternDefinition { Name = "Diamond Lattice", Create = (h, r) =>
            {
                double p = h <= 4 ? h / 2 : r.Pick(new[] { h / 2, h / 4 });
                return P(2 * p, (U, V, sv) => Tri(U, p) + Tri(V, p));
            } },
            new PatternDefinition { Name = "Frames", FineOnly = true, Teeth = Teeth.Always,
                Create = (h, r) => P(h, (U, V, sv) => Math.Max(U, V)) },
            new PatternDefinition { Name = "Crossroads", FineOnly = true, Teeth = Teeth.Always,
                Create = (h, r) => P(h, (U, V, sv) => Math.Min(U, V)) },
            new PatternDefinition { Name = "Zigzag", FineOnly = true, Create = (h, r) =>
            {
                double p = r.Pick(new[] { 1, 2 }) * (h / 4);
                return P(h + p, (U, V, sv) => V + Tri(U, p));
            } },
        };

        /// <summary>
        /// Groups of the 8x8 blocks whose colours shift along the palette, giving the
        /// "compartment" feel of painted walls. i, j = block distance (0..3) from the nearest edge.
        /// </summary>
        public static readonly Func<int, int, bool>[] BlockMasks =
        {
            (i, j) => false,
            (i, j) => false,
            (i, j) => (i / 2 + j / 2) % 2 == 1,
            (i, j) => Math.Min(i, j) % 2 == 1,
            (i, j) => i == 3 || j == 3,
            (i, j) => i >= 2 && j >= 2,
        };

        private struct Band
        {
            public int Id;        // palette index, InkId or WhiteId
            public double Width;
        }

        /// <summary>Generates a new artwork whose pattern and palette both differ from <paramref name="previous"/>.</summary>
        public static NdebeleArtwork Generate(NdebeleArtwork previous = null)
        {
            var art = FromSeed(SeededRandom.RandomSeed());
            for (int attempt = 0; previous != null && attempt < 10 && IsSimilar(art, previous); attempt++)
                art = FromSeed(SeededRandom.RandomSeed());
            return art;
        }

        /// <summary>Deterministically builds the artwork for a seed.</summary>
        public static NdebeleArtwork FromSeed(uint seed)
        {
            var rng = new SeededRandom(seed);

            var definition = rng.Pick(Patterns);
            int subdivisions = definition.FineOnly || rng.Chance(0.5) ? 2 : 1;
            int lattice = Grid * subdivisions;
            double half = lattice / 2.0;

            var pattern = definition.Create(half, rng);
            pattern.Name = definition.Name;
            var palette = rng.Pick(Palettes);
            // Thin separators: on the coarse grid a full lattice step would be a whole block of black.
            double separatorWidth = subdivisions == 2 ? 1 : 0.5;
            var bands = BuildBands(rng, palette.Colours.Length, pattern.Range, separatorWidth);
            var thresholds = new double[bands.Count];
            double sum = 0;
            for (int i = 0; i < bands.Count; i++) thresholds[i] = sum += bands[i].Width;

            bool teeth = definition.Teeth == Teeth.Always ||
                         (definition.Teeth == Teeth.Sometimes && subdivisions == 2 && rng.Chance(0.5));
            double phase = teeth ? 0.5 : 0;
            var mask = rng.Pick(BlockMasks);
            int shift = rng.Pick(new[] { 1, 1, 2 });
            int n = palette.Colours.Length;

            int ColourAt(double x, double y)
            {
                double u = x - half, v = y - half;
                double f = pattern.Field(Math.Abs(u), Math.Abs(v), v) + phase;
                var band = bands[BandIndex(thresholds, f)];
                if (band.Id < 0) return band.Id;

                int row = (int)Math.Floor(y / subdivisions);
                int col = (int)Math.Floor(x / subdivisions);
                bool shifted = mask(Math.Min(row, Grid - 1 - row), Math.Min(col, Grid - 1 - col));
                return (band.Id + (shifted ? shift : 0)) % n;
            }

            const double third = 1.0 / 3.0;
            var cells = new int[lattice, lattice, 4];
            for (int gy = 0; gy < lattice; gy++)
            for (int gx = 0; gx < lattice; gx++)
            {
                double cx = gx + 0.5, cy = gy + 0.5;
                cells[gy, gx, 0] = ColourAt(cx, cy - third);
                cells[gy, gx, 1] = ColourAt(cx + third, cy);
                cells[gy, gx, 2] = ColourAt(cx, cy + third);
                cells[gy, gx, 3] = ColourAt(cx - third, cy);
            }

            var outline = new List<Segment>();
            for (int gy = 0; gy < lattice; gy++)
            for (int gx = 0; gx < lattice; gx++)
            {
                int t = cells[gy, gx, 0], r = cells[gy, gx, 1], b = cells[gy, gx, 2], l = cells[gy, gx, 3];
                float cx = gx + 0.5f, cy = gy + 0.5f;
                // Diagonals inside the lattice square
                if (t != r) outline.Add(new Segment(gx + 1, gy, cx, cy));
                if (r != b) outline.Add(new Segment(gx + 1, gy + 1, cx, cy));
                if (b != l) outline.Add(new Segment(gx, gy + 1, cx, cy));
                if (l != t) outline.Add(new Segment(gx, gy, cx, cy));
                // Shared edges with the square above and to the left
                if (gy > 0 && t != cells[gy - 1, gx, 2]) outline.Add(new Segment(gx, gy, gx + 1, gy));
                if (gx > 0 && l != cells[gy, gx - 1, 1]) outline.Add(new Segment(gx, gy, gx, gy + 1));
            }

            return new NdebeleArtwork
            {
                Seed = seed,
                Title = $"{pattern.Name} in {palette.Name}",
                PatternName = pattern.Name,
                PaletteName = palette.Name,
                Palette = palette.Colours,
                Lattice = lattice,
                Cells = cells,
                Outline = outline,
                OutlineWidth = subdivisions == 1 ? 6f : 4.5f,
            };
        }

        /// <summary>
        /// Colours step through the palette (adjacent entries go well together),
        /// with thin black or white bands in between.
        /// </summary>
        private static List<Band> BuildBands(SeededRandom rng, int n, double range, double separatorWidth)
        {
            // Math.Floor(x + 0.5) matches JavaScript's Math.round for positive values.
            int maxWidth = Math.Min(3, Math.Max(1, (int)Math.Floor(range / 7 + 0.5)));
            int step = rng.Pick(new[] { 1, 1, n - 1, 2 });
            int colourIndex = rng.Int(0, n - 1);

            var bands = new List<Band>();
            double total = 0;
            while (total < range + 2)
            {
                int width = rng.Int(1, maxWidth);
                bands.Add(new Band { Id = colourIndex, Width = width });
                total += width;
                colourIndex = (colourIndex + step) % n;

                double roll = rng.Next();
                if (roll < 0.36)
                {
                    bands.Add(new Band { Id = InkId, Width = separatorWidth });
                    total += separatorWidth;
                }
                else if (roll < 0.52)
                {
                    bands.Add(new Band { Id = WhiteId, Width = separatorWidth });
                    total += separatorWidth;
                }
            }

            // Every artwork gets at least one band of black triangles.
            if (!bands.Exists(b => b.Id == InkId))
                bands.Insert(1, new Band { Id = InkId, Width = separatorWidth });
            return bands;
        }

        private static int BandIndex(double[] thresholds, double f)
        {
            for (int i = 0; i < thresholds.Length; i++)
                if (f < thresholds[i]) return i;
            return thresholds.Length - 1;
        }

        private static bool IsSimilar(NdebeleArtwork a, NdebeleArtwork b) =>
            a.PatternName == b.PatternName || a.PaletteName == b.PaletteName;

        // ---------------------------------------------------------------- Rasterising

        /// <summary>
        /// Rasterises the artwork into a square pixel buffer in Unity order (row 0 = bottom).
        /// </summary>
        /// <param name="size">Width and height in pixels.</param>
        /// <param name="supersample">Samples per pixel per axis for the fills (1 = none). Lines are always anti-aliased.</param>
        public static Color32[] Render(NdebeleArtwork art, int size, bool showOutlines = true, bool showGrid = false,
                                       bool showFrame = true, int supersample = 2)
        {
            int ss = Math.Max(1, supersample);
            int lattice = art.Lattice;
            float cellPx = (float)size / lattice;
            float scale = size / ReferenceSize;

            // Ink coverage (0..1) of every pixel, top-down. Max-combined so overlapping strokes don't darken.
            var ink = new float[size * size];

            if (showOutlines)
            {
                float halfW = art.OutlineWidth * scale / 2f;
                foreach (var s in art.Outline)
                    Stroke(ink, size, s.X1 * cellPx, s.Y1 * cellPx, s.X2 * cellPx, s.Y2 * cellPx, halfW);
            }

            if (showGrid)
            {
                float halfW = art.GridWidth * scale / 2f;
                for (int k = 1; k < Grid; k++)
                {
                    float p = (float)k * size / Grid;
                    Stroke(ink, size, p, 0, p, size, halfW);
                    Stroke(ink, size, 0, p, size, p, halfW);
                }
            }

            float frame = showFrame ? art.FrameWidth * scale : 0f;
            var inkColour = Ink;
            var pixels = new Color32[size * size];
            var samples = ss * ss;

            for (int py = 0; py < size; py++)
            {
                int outRow = (size - 1 - py) * size; // flip: Unity textures start at the bottom
                for (int px = 0; px < size; px++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float lx = (px + (sx + 0.5f) / ss) / cellPx;
                        float ly = (py + (sy + 0.5f) / ss) / cellPx;
                        int gx = Math.Min((int)lx, lattice - 1);
                        int gy = Math.Min((int)ly, lattice - 1);
                        float dx = lx - gx - 0.5f, dy = ly - gy - 0.5f;
                        int side = Math.Abs(dy) >= Math.Abs(dx) ? (dy < 0 ? 0 : 2) : (dx > 0 ? 1 : 3);
                        var c = art.ColourOf(art.Cells[gy, gx, side]);
                        r += c.r; g += c.g; b += c.b;
                    }

                    float cov = ink[py * size + px];
                    if (frame > 0)
                    {
                        float edge = Math.Min(Math.Min(px + 0.5f, size - px - 0.5f), Math.Min(py + 0.5f, size - py - 0.5f));
                        cov = Math.Max(cov, Clamp01(frame - edge + 0.5f));
                    }

                    float fr = (float)r / samples, fg = (float)g / samples, fb = (float)b / samples;
                    pixels[outRow + px] = new Color32(
                        (byte)(fr + (inkColour.r - fr) * cov + 0.5f),
                        (byte)(fg + (inkColour.g - fg) * cov + 0.5f),
                        (byte)(fb + (inkColour.b - fb) * cov + 0.5f),
                        255);
                }
            }
            return pixels;
        }

        /// <summary>Renders the artwork into a new texture.</summary>
        public static Texture2D RenderTexture(NdebeleArtwork art, int size, bool showOutlines = true, bool showGrid = false,
                                              bool showFrame = true, int supersample = 2)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = $"Ndebele {art.SeedCode}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels32(Render(art, size, showOutlines, showGrid, showFrame, supersample));
            texture.Apply(false);
            return texture;
        }

        /// <summary>Renders the artwork into a sprite that is <paramref name="worldSize"/> units wide, pivot centred.</summary>
        public static Sprite CreateSprite(NdebeleArtwork art, int size, float worldSize = 1f, bool showOutlines = true,
                                          bool showGrid = false, bool showFrame = true, int supersample = 2)
        {
            var texture = RenderTexture(art, size, showOutlines, showGrid, showFrame, supersample);
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / worldSize,
                                       0, SpriteMeshType.FullRect);
            sprite.name = art.Title;
            return sprite;
        }

        /// <summary>Anti-aliased round-capped line (capsule) into the coverage buffer.</summary>
        private static void Stroke(float[] cov, int size, float x1, float y1, float x2, float y2, float halfW)
        {
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x1, x2) - halfW - 1));
            int maxX = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(x1, x2) + halfW + 1));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y1, y2) - halfW - 1));
            int maxY = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(y1, y2) + halfW + 1));

            float vx = x2 - x1, vy = y2 - y1;
            float lenSq = vx * vx + vy * vy;

            for (int py = minY; py <= maxY; py++)
            for (int px = minX; px <= maxX; px++)
            {
                float wx = px + 0.5f - x1, wy = py + 0.5f - y1;
                float t = lenSq > 0 ? Clamp01((wx * vx + wy * vy) / lenSq) : 0f;
                float ex = wx - t * vx, ey = wy - t * vy;
                float c = Clamp01(halfW + 0.5f - (float)Math.Sqrt(ex * ex + ey * ey));
                int i = py * size + px;
                if (c > cov[i]) cov[i] = c;
            }
        }

        private static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        // ---------------------------------------------------------------- Helpers

        public static Color32 Hex(uint rgb) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        /// <summary>Seed as the upper-case base-36 code the website shows under each artwork.</summary>
        public static string ToSeedCode(uint seed)
        {
            const string digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            if (seed == 0) return "0";
            var chars = new List<char>();
            for (uint s = seed; s > 0; s /= 36) chars.Insert(0, digits[(int)(s % 36)]);
            return new string(chars.ToArray());
        }

        /// <summary>Parses a seed code from the website (base 36, case-insensitive).</summary>
        public static bool TryParseSeedCode(string code, out uint seed)
        {
            seed = 0;
            if (string.IsNullOrWhiteSpace(code)) return false;
            ulong value = 0;
            foreach (char ch in code.Trim().ToUpperInvariant())
            {
                int d = ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'A' && ch <= 'Z' ? ch - 'A' + 10 : -1;
                if (d < 0) return false;
                value = value * 36 + (ulong)d;
                if (value > uint.MaxValue) return false;
            }
            seed = (uint)value;
            return true;
        }
    }
}
