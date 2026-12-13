using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Obomvu.NdebeleArt
{
    /// <summary>
    /// Generates Ndebele-style artwork and shows it on this object's SpriteRenderer.
    /// Right-click the component header and choose "Generate New" to try one in the editor.
    /// In Play mode the pixels are rendered on a worker thread so the game keeps running;
    /// only the texture upload happens on the main thread.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class NdebeleArtSprite : MonoBehaviour
    {
        [Tooltip("Seed code as shown on the website (e.g. 1Z4K9Q). Leave empty for a random artwork.")]
        public string seedCode = "";

        [Tooltip("Texture width and height in pixels.")]
        [Range(64, 4096)] public int textureSize = 1024;

        [Tooltip("Width of the sprite in world units.")]
        public float worldSize = 1f;

        [Tooltip("Fill anti-aliasing: samples per pixel per axis. Lines are always anti-aliased.")]
        [Range(1, 4)] public int supersample = 2;

        public bool showOutlines = true;
        public bool showGrid = false;
        public bool showFrame = true;

        public bool generateOnStart = true;

        [Tooltip("Seconds between new random artworks. 0 = never.")]
        public float regenerateEverySeconds = 0f;

        /// <summary>Raised on the main thread after a new artwork is shown.</summary>
        public event Action<NdebeleArtwork> ArtworkShown;

        public NdebeleArtwork Artwork { get; private set; }

        /// <summary>True while an artwork is being rendered in the background.</summary>
        public bool IsRendering { get; private set; }

        private SpriteRenderer spriteRenderer;
        private Texture2D texture;
        private Sprite sprite;
        private float spriteWorldSize;
        private float nextAt;
        private int requestId;

        private void Start()
        {
            if (generateOnStart)
            {
                if (NdebeleArt.TryParseSeedCode(seedCode, out uint seed)) Generate(seed);
                else GenerateNew();
            }
        }

        private void Update()
        {
            // Don't queue another artwork while one is still rendering.
            if (regenerateEverySeconds > 0f && !IsRendering && Time.time >= nextAt) GenerateNew();
        }

        /// <summary>Shows a new random artwork that differs in pattern and palette from the current one.</summary>
        [ContextMenu("Generate New")]
        public void GenerateNew()
        {
            var previous = Artwork;
            Request(() => NdebeleArt.Generate(previous));
        }

        /// <summary>Shows the artwork for a specific seed.</summary>
        public void Generate(uint seed) => Request(() => NdebeleArt.FromSeed(seed));

        /// <summary>Re-renders the current artwork, e.g. after changing size or toggles.</summary>
        [ContextMenu("Redraw")]
        public void Redraw()
        {
            var art = Artwork;
            if (art != null) Request(() => art);
        }

        private async void Request(Func<NdebeleArtwork> build)
        {
            int id = ++requestId;
            nextAt = Time.time + regenerateEverySeconds;

            // Copy settings now; the worker thread must not touch this component.
            int size = textureSize, ss = supersample;
            bool outlines = showOutlines, grid = showGrid, frame = showFrame;

            // Outside Play mode the editor doesn't tick reliably for async continuations, so render inline.
            if (!Application.isPlaying)
            {
                var art = build();
                Show(art, NdebeleArt.Render(art, size, outlines, grid, frame, ss), size);
                return;
            }

            IsRendering = true;
            try
            {
                var result = await Task.Run(() =>
                {
                    var art = build();
                    return (art, pixels: NdebeleArt.Render(art, size, outlines, grid, frame, ss));
                });

                // Destroyed while rendering, or a newer request has replaced this one.
                if (this == null || id != requestId) return;
                Show(result.art, result.pixels, size);
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
            finally
            {
                if (this != null && id == requestId)
                {
                    IsRendering = false;
                    nextAt = Time.time + regenerateEverySeconds;
                }
            }
        }

        private void Show(NdebeleArtwork art, Color32[] pixels, int size)
        {
            Artwork = art;
            seedCode = art.SeedCode;

            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();

            // Reuse the texture when the size hasn't changed instead of allocating a new one each time.
            bool newTexture = texture == null || texture.width != size || texture.height != size;
            if (newTexture)
            {
                ReleaseGraphics();
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            texture.name = $"Ndebele {art.SeedCode}";
            texture.SetPixels32(pixels);
            texture.Apply(false);

            if (sprite == null || newTexture || !Mathf.Approximately(spriteWorldSize, worldSize))
            {
                Release(sprite);
                sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / worldSize,
                                       0, SpriteMeshType.FullRect);
                spriteWorldSize = worldSize;
            }
            sprite.name = art.Title;
            spriteRenderer.sprite = sprite;

            ArtworkShown?.Invoke(art);
        }

        private void OnDestroy()
        {
            requestId++; // drop any render still in flight
            ReleaseGraphics();
        }

        private void ReleaseGraphics()
        {
            Release(sprite);
            Release(texture);
            sprite = null;
            texture = null;
        }

        private static void Release(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
