using UnityEngine;

namespace Zachet.Menu
{
    // Original procedural UI art: high-DPI (200 PPU) analytically anti-aliased sprites for crisp 2K/4K rendering.
    public static class MenuArt
    {
        public const float PixelsPerUnit = 200f;
        const int Scale = 2;

        static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        static float RoundedRectSdf(float px, float py, float width, float height, float radius)
        {
            float qx = Mathf.Abs(px - width * 0.5f) - (width * 0.5f - radius);
            float qy = Mathf.Abs(py - height * 0.5f) - (height * 0.5f - radius);
            float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return radius - (outside + inside);
        }

        public static Sprite Frame(bool button, int state = 0)
        {
            return BuildFrame(
                widthUnits: button ? 512 : 512,
                heightUnits: button ? 100 : 512,
                radiusUnits: button ? 12f : 18f,
                borderUnits: button ? 16 : 22,
                button: button,
                compact: false,
                state: state);
        }

        public static Sprite SmallButton(int state)
        {
            return BuildFrame(
                widthUnits: 64,
                heightUnits: 64,
                radiusUnits: 6f,
                borderUnits: 8,
                button: true,
                compact: true,
                state: state);
        }

        static Sprite BuildFrame(int widthUnits, int heightUnits, float radiusUnits, int borderUnits, bool button, bool compact, int state)
        {
            int width = widthUnits * Scale;
            int height = heightUnits * Scale;
            float radiusPx = radiusUnits * Scale;
            int borderPx = borderUnits * Scale;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = button ? (compact ? "Compact button " : "Crimson button ") + state : "Dark leather panel",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            float bevelScale = compact ? 0.8f : 1f;
            float rimEndPx = 1.5f * bevelScale * Scale;
            float goldEndPx = 4.0f * bevelScale * Scale;
            float grooveEndPx = 5.0f * bevelScale * Scale;
            float panelRimEndPx = 2.0f * Scale;

            float glow = state == 1 ? 1.3f : state == 2 ? 0.72f : state == 3 ? 0.45f : 1f;
            Color rimColor = new Color(0.10f, 0.055f, 0.025f, 1f);
            Color grooveColor = new Color(0.18f, 0.08f, 0.035f, 1f);
            Color goldLow = new Color(0.35f, 0.20f, 0.075f, 1f);
            Color goldHigh = new Color(0.79f, 0.58f, 0.26f, 1f);
            Color disabledTint = new Color(0.10f, 0.09f, 0.08f, 1f);
            Color panelRimColor = new Color(0.20f, 0.14f, 0.09f, 1f);

            for (int y = 0; y < height; y++)
            {
                float py = y + 0.5f;
                float vertical = py / height;
                float uy = py / Scale;
                Color goldColor = Color.Lerp(goldLow, goldHigh, vertical);

                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f;
                    float ux = px / Scale;
                    float sdfPx = RoundedRectSdf(px, py, width, height, radiusPx);

                    // Fade grain out across the bevel so metallic edges remain razor-sharp when 9-sliced.
                    float interiorMask = SmoothStep01(grooveEndPx, grooveEndPx + 2.5f * Scale, sdfPx);
                    float grain = (Mathf.PerlinNoise(ux * 0.12f, uy * 0.12f) - 0.5f) * 0.025f * interiorMask;

                    Color c;
                    if (button)
                    {
                        Color bodyColor = new Color(
                            (0.27f + vertical * 0.15f + grain) * glow,
                            (0.045f + vertical * 0.025f) * glow,
                            (0.025f + vertical * 0.02f) * glow,
                            1f);

                        float tGold = SmoothStep01(rimEndPx - 0.5f, rimEndPx + 0.5f, sdfPx);
                        float tGroove = SmoothStep01(goldEndPx - 0.5f, goldEndPx + 0.5f, sdfPx);
                        float tBody = SmoothStep01(grooveEndPx - 0.5f, grooveEndPx + 0.5f, sdfPx);

                        c = Color.Lerp(rimColor, goldColor, tGold);
                        c = Color.Lerp(c, grooveColor, tGroove);
                        c = Color.Lerp(c, bodyColor, tBody);

                        if (state == 3)
                            c = Color.Lerp(c, disabledTint, 0.65f);
                    }
                    else
                    {
                        float panelGrainMask = SmoothStep01(panelRimEndPx, panelRimEndPx + 2f * Scale, sdfPx);
                        float panelGrain = (Mathf.PerlinNoise(ux * 0.12f, uy * 0.12f) - 0.5f) * 0.025f * panelGrainMask;
                        Color panelBody = new Color(0.095f + panelGrain, 0.067f + panelGrain, 0.052f + panelGrain, 1f);
                        float tBody = SmoothStep01(panelRimEndPx - 0.5f, panelRimEndPx + 0.5f, sdfPx);
                        c = Color.Lerp(panelRimColor, panelBody, tBody);
                    }

                    c.a = SmoothStep01(-0.5f, 0.5f, sdfPx) * (button ? 1f : 0.96f);
                    pixels[y * width + x] = c;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return Sprite.Create(
                texture,
                new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f),
                PixelsPerUnit,
                0,
                SpriteMeshType.FullRect,
                new Vector4(borderPx, borderPx, borderPx, borderPx));
        }

        public static Sprite Crest(int kind)
        {
            const int size = 256 * Scale;
            float half = (size - 1) * 0.5f;
            float normScale = 110f * Scale * 0.5f;
            float aa = 1.25f / normScale;

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Hero sigil " + kind,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            Color gold = new Color(0.92f, 0.77f, 0.46f, 1f);

            for (int y = 0; y < size; y++)
            {
                float py = (y - half) / normScale;
                for (int x = 0; x < size; x++)
                {
                    float px = (x - half) / normScale;
                    float shapeCov = 0f;

                    if (kind == 0) // sword and guard
                    {
                        float blade = Mathf.Min(0.085f - Mathf.Abs(px), Mathf.Min(py + 0.70f, 0.85f - Mathf.Abs(px) - py));
                        float guard = Mathf.Min(0.43f - Mathf.Abs(px), 0.065f - Mathf.Abs(py + 0.25f));
                        float pommel = Mathf.Min(0.15f - Mathf.Abs(px), 0.08f - Mathf.Abs(py + 0.72f));
                        float d = Mathf.Max(blade, Mathf.Max(guard, pommel));
                        shapeCov = SmoothStep01(-aa, aa, d);
                    }
                    else if (kind == 1) // staff and crystal
                    {
                        float shaft = Mathf.Min(0.055f - Mathf.Abs(px), Mathf.Min(0.26f - py, py + 0.83f));
                        float crystal = (0.38f - (Mathf.Abs(px) * 1.3f + Mathf.Abs(py - 0.45f))) / 1.4f;
                        float haloDist = Mathf.Sqrt(px * px + (py - 0.45f) * (py - 0.45f));
                        float halo = Mathf.Min(0.025f - Mathf.Abs(haloDist - 0.49f), py - 0.20f);
                        float d = Mathf.Max(shaft, Mathf.Max(crystal, halo));
                        shapeCov = SmoothStep01(-aa, aa, d);
                    }
                    else // two daggers
                    {
                        float d1 = Mathf.Min((0.07f - Mathf.Abs(px - py * 0.45f)) / 1.097f, Mathf.Min(py + 0.65f, 0.8f - py));
                        float d2 = Mathf.Min((0.07f - Mathf.Abs(px + py * 0.45f)) / 1.097f, Mathf.Min(py + 0.65f, 0.8f - py));
                        float crossBar = Mathf.Min(0.06f - Mathf.Abs(py + 0.35f), 0.5f - Mathf.Abs(px));
                        float d = Mathf.Max(d1, Mathf.Max(d2, crossBar));
                        shapeCov = SmoothStep01(-aa, aa, d);
                    }

                    float ring = Mathf.Sqrt(px * px + py * py);
                    float ringCov = SmoothStep01(-aa, aa, 0.018f - Mathf.Abs(ring - 1.04f));
                    float alpha = Mathf.Max(shapeCov, ringCov);
                    pixels[y * size + x] = new Color(gold.r, gold.g, gold.b, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), PixelsPerUnit);
        }

        public static Sprite Shade()
        {
            const int width = 256 * Scale;
            const int height = 2 * Scale;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Landscape veil",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int x = 0; x < width; x++)
            {
                float t = SmoothStep01(0f, 1f, x / (float)(width - 1));
                var col = new Color(0.015f, 0.023f, 0.025f, Mathf.Lerp(0.96f, 0f, t));
                for (int y = 0; y < height; y++)
                    texture.SetPixel(x, y, col);
            }
            texture.Apply(false, false);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), PixelsPerUnit);
        }

        public static Sprite SlotBackdrop()
        {
            const int widthUnits = 64;
            const int heightUnits = 64;
            int width = widthUnits * Scale;
            int height = heightUnits * Scale;
            float radiusPx = 7f * Scale;
            int borderPx = 10 * Scale;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Slot backdrop",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float py = y + 0.5f;
                float vertical = py / height;
                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f;
                    float sdf = RoundedRectSdf(px, py, width, height, radiusPx);
                    float alpha = SmoothStep01(-0.8f, 0.8f, sdf);
                    // Recessed dark socket with subtle inner shadow near edges
                    float depth = SmoothStep01(0f, 7f * Scale, sdf);
                    float v = Mathf.Lerp(0.03f, 0.085f + vertical * 0.025f, depth);
                    pixels[y * width + x] = new Color(v * 0.95f, v * 0.88f, v * 0.82f, alpha * 0.96f);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f),
                PixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(borderPx, borderPx, borderPx, borderPx));
        }

        public static Sprite SlotFrameBorder()
        {
            const int widthUnits = 64;
            const int heightUnits = 64;
            int width = widthUnits * Scale;
            int height = heightUnits * Scale;
            float radiusPx = 7f * Scale;
            int borderPx = 12 * Scale;
            float outerRim = 1.4f * Scale;
            float bevelPeak = 3.6f * Scale;
            float innerEdge = 5.4f * Scale;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Slot frame border",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float py = y + 0.5f;
                float vertical = py / height;
                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f;
                    float sdf = RoundedRectSdf(px, py, width, height, radiusPx);

                    float outerAlpha = SmoothStep01(-0.75f, 0.75f, sdf);
                    float innerHole = SmoothStep01(innerEdge - 0.75f, innerEdge + 0.75f, sdf);
                    float alpha = outerAlpha * (1f - innerHole);

                    // Neutral grayscale metallic bevel so Image.color tints cleanly
                    float tBevel = SmoothStep01(outerRim - 0.5f, bevelPeak, sdf);
                    float tInner = SmoothStep01(bevelPeak, innerEdge, sdf);
                    float ridge = Mathf.Lerp(0.32f, 1.0f, tBevel);
                    ridge = Mathf.Lerp(ridge, 0.42f, tInner);
                    float sheen = Mathf.Lerp(0.84f, 1.08f, vertical);
                    float lum = Mathf.Clamp01(ridge * sheen);

                    pixels[y * width + x] = new Color(lum, lum, lum, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f),
                PixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(borderPx, borderPx, borderPx, borderPx));
        }
    }
}
