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
            texture.name = button ? "Forged crimson button " + state : "Carved stone panel";
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int edge = Mathf.Min(Mathf.Min(x, width - 1 - x), Mathf.Min(y, height - 1 - y));
                float grain = Mathf.PerlinNoise(x * .24f, y * .24f) * .045f;
                float veins = Mathf.PerlinNoise(x * .038f + 18, y * .071f) * .055f;
                bool upper = y > height / 2;
                float light = upper ? 1.3f : .52f;
                if (x < 20) light = 1.1f;
                if (x > width - 20) light = .55f;
                if (state == 2) light = 1.65f - light;
                Color bronze = new Color(.52f, .37f, .16f) * light;
                Color stone = new Color(.17f + veins, .18f + veins, .19f + veins);
                Color c;
                if (edge < 2) c = new Color(.018f,.015f,.012f);
                else if (edge < 5) c = stone * light;
                else if (edge < 8) c = new Color(.06f,.055f,.045f);
                else if (edge < 13) c = bronze;
                else if (edge < 15) c = new Color(.82f,.64f,.30f) * (upper ? 1 : .6f);
                else if (edge < 18) c = new Color(.035f,.023f,.015f);
                else if (edge < 21) c = bronze * .68f;
                else if (button)
                {
                    float shading = .70f + .3f * y / height;
                    c = new Color(.23f + veins, .044f + grain, .029f + grain) * shading;
                    if (Mathf.Sin(x * .045f + Mathf.Sin(y * .1f)) > .96f) c *= .8f;
                    if (state == 1) c *= 1.5f;
                    if (state == 2) c *= .55f;
                    if (state == 3) c = Color.Lerp(c, new Color(.08f,.08f,.08f), .8f);
                }
                else
                {
                    c = new Color(.065f + grain, .075f + grain, .080f + grain);
                    float crack = Mathf.Abs(Mathf.Sin(x * .043f + Mathf.Sin(y * .047f) * 2.8f));
                    if (crack < .025f) c *= .55f;
                }
                // Buttons keep a plain surface without decorative borders.
                if (button && edge < 22)
                {
                    float shading = .70f + .3f * Mathf.Clamp(y, 22, height - 23) / height;
                    c = new Color(.23f + veins, .044f + grain, .029f + grain) * shading;
                    if (state == 1) c *= 1.5f;
                    if (state == 2) c *= .55f;
                    if (state == 3) c = Color.Lerp(c, new Color(.08f,.08f,.08f), .8f);
                }
                // Hammered corner bosses and small inset blue gems on panels only.
                float cx = x < width / 2 ? 15 : width - 16;
                float cy = y < height / 2 ? 15 : height - 16;
                float radius = Vector2.Distance(new Vector2(x,y), new Vector2(cx,cy));
                if (!button && radius < 9) c = radius > 6.5f ? new Color(.64f,.47f,.22f) * light : new Color(.12f,.15f,.16f) * light;
                if (!button && radius < 3) c = new Color(.22f,.43f,.49f) * (upper ? 1.4f : .7f);
                c += new Color(grain * .35f, grain * .35f, grain * .35f, 0);
                c.a = 1;
                texture.SetPixel(x, y, c);
            }
            texture.Apply();
            return Sprite.Create(texture, new Rect(0,0,width,height), new Vector2(.5f,.5f),100,0,
                SpriteMeshType.FullRect, button ? new Vector4(32,24,32,24) : new Vector4(28,28,28,28));
        }

        public static Sprite SmallButton(int state)
        {
            var texture = new Texture2D(64,64,TextureFormat.RGBA32,false);
            for (int y=0;y<64;y++)
            for (int x=0;x<64;x++)
            {
                int edge = Mathf.Min(Mathf.Min(x,63-x),Mathf.Min(y,63-y));
                float light = y>32 ? 1.4f : .65f;
                if (state==2) light=2-light;
                Color color = edge<2 ? new Color(.02f,.02f,.025f) : edge<5 ? new Color(.29f,.30f,.29f)*light :
                    edge<7 ? new Color(.57f,.43f,.22f)*light : edge<10 ? new Color(.025f,.03f,.035f) :
                    new Color(.10f,.13f,.15f) * (state==1 ? 1.5f : state==2 ? .6f : 1);
                texture.SetPixel(x,y,color);
            }
            texture.Apply();
            return Sprite.Create(texture,new Rect(0,0,64,64),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(10,10,10,10));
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
