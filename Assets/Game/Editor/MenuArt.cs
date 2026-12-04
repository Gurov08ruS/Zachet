using UnityEngine;

namespace Zachet.Menu
{
    // Original procedural UI art: no Warcraft textures or audio are used.
    public static class MenuArt
    {
        public static Sprite Frame(bool button, int state = 0)
        {
            int width = button ? 384 : 256, height = button ? 96 : 256;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.name = button ? "Crimson button " + state : "Dark leather panel";
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float radius = button ? 12 : 18;
                float dx = Mathf.Max(Mathf.Abs(x + .5f - width * .5f) - (width * .5f - radius), 0);
                float dy = Mathf.Max(Mathf.Abs(y + .5f - height * .5f) - (height * .5f - radius), 0);
                float distance = radius - Mathf.Sqrt(dx * dx + dy * dy);
                float edge = Mathf.Min(distance, Mathf.Min(Mathf.Min(x + .5f, width - x - .5f), Mathf.Min(y + .5f, height - y - .5f)));
                float grain = (Mathf.PerlinNoise(x * .12f, y * .12f) - .5f) * .025f;
                float vertical = (float)y / height;
                Color c;
                if (button)
                {
                    float glow = state == 1 ? 1.3f : state == 2 ? .72f : state == 3 ? .45f : 1f;
                    c = new Color(.27f + vertical * .15f + grain, .045f + vertical * .025f, .025f + vertical * .02f) * glow;
                    if (edge < 1.5f) c = new Color(.10f,.055f,.025f);
                    else if (edge < 4f) c = Color.Lerp(new Color(.35f,.20f,.075f), new Color(.79f,.58f,.26f), vertical);
                    else if (edge < 5f) c = new Color(.18f,.08f,.035f);
                    if (state == 3) c = Color.Lerp(c, new Color(.10f,.09f,.08f), .65f);
                }
                else
                {
                    c = new Color(.095f + grain, .067f + grain, .052f + grain);
                    if (edge < 2f) c = new Color(.20f,.14f,.09f);
                }
                c.a = Mathf.Clamp01(distance + .5f) * (button ? 1f : .96f);
                texture.SetPixel(x, y, c);
            }
            texture.Apply();
            return Sprite.Create(texture, new Rect(0,0,width,height), new Vector2(.5f,.5f),100,0,
                SpriteMeshType.FullRect, button ? new Vector4(16,16,16,16) : new Vector4(22,22,22,22));
        }

        public static Sprite SmallButton(int state)
        {
            return Frame(true, state);
        }

        public static Sprite Crest(int kind)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Hero sigil " + kind };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px = (x - 63.5f) / 55, py = (y - 63.5f) / 55;
                bool mark;
                if (kind == 0) // sword and guard
                    mark = (Mathf.Abs(px) < .085f && py > -.70f && py < .85f - Mathf.Abs(px)) ||
                        (Mathf.Abs(px) < .43f && Mathf.Abs(py + .25f) < .065f) ||
                        (Mathf.Abs(px) < .15f && Mathf.Abs(py + .72f) < .08f);
                else if (kind == 1) // staff and crystal
                    mark = (Mathf.Abs(px) < .055f && py < .26f && py > -.83f) ||
                        (Mathf.Abs(px) * 1.3f + Mathf.Abs(py - .45f) < .38f) ||
                        (Mathf.Abs(Mathf.Sqrt(px*px + (py-.45f)*(py-.45f)) - .49f) < .025f && py > .20f);
                else // two daggers
                    mark = (Mathf.Abs(px - py * .45f) < .07f && py > -.65f && py < .8f) ||
                        (Mathf.Abs(px + py * .45f) < .07f && py > -.65f && py < .8f) ||
                        (Mathf.Abs(py + .35f) < .06f && Mathf.Abs(px) < .5f);
                float ring = Mathf.Sqrt(px*px + py*py);
                bool border = Mathf.Abs(ring - 1.04f) < .018f;
                texture.SetPixel(x, y, mark || border ? new Color(.92f,.77f,.46f,1) : Color.clear);
            }
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f,.5f));
        }

        public static Sprite Shade()
        {
            var texture = new Texture2D(128, 2, TextureFormat.RGBA32, false) { name = "Landscape veil" };
            for (int x = 0; x < 128; x++)
            for (int y = 0; y < 2; y++)
                texture.SetPixel(x, y, new Color(.015f,.023f,.025f, Mathf.Lerp(.96f, 0, Mathf.SmoothStep(0, 1, x / 127f))));
            texture.Apply();
            return Sprite.Create(texture, new Rect(0,0,128,2), new Vector2(.5f,.5f));
        }
    }
}
