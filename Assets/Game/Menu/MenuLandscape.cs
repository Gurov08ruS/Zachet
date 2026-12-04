using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zachet.Menu
{
    public sealed class MenuLandscape : MonoBehaviour
    {
        public int Seed { get; private set; }
        public BiomeDefinition Biome { get; private set; }
        public Camera View { get; private set; }
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        Transform scenery;
        Material material;
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        System.Random random;
        float offset;
        float phase;

        public void Initialize(Shader shader)
        {
            material = new Material(shader) { name = "Menu landscape (runtime)" };
            var cameraObject = new GameObject("Landscape camera", typeof(Camera), typeof(AudioListener));
            cameraObject.transform.SetParent(transform);
            View = cameraObject.GetComponent<Camera>();
            View.tag = "MainCamera";
            View.fieldOfView = 52;
            View.nearClipPlane = .3f;
            View.farClipPlane = 240;
            View.clearFlags = CameraClearFlags.SolidColor;
            cameraObject.transform.position = new Vector3(0, 15, -38);
            cameraObject.transform.LookAt(new Vector3(5, 6, 28));
            var lightObject = new GameObject("Evening sun", typeof(Light));
            lightObject.transform.SetParent(transform);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = .85f;
            light.transform.rotation = Quaternion.Euler(24, -45, 0);
            RenderSettings.sun = light;
        }

        public void Generate(BiomeDefinition biome, int seed)
        {
            if (scenery) Destroy(scenery.gameObject);
            foreach (var item in owned) if (item) Destroy(item);
            owned.Clear();
            Biome = biome;
            Seed = seed;
            random = new System.Random(seed);
            offset = Next(200, 8000);
            phase = Next(0, 6);
            scenery = new GameObject("Generated scenery — " + seed).transform;
            scenery.SetParent(transform);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = biome.fog;
            RenderSettings.fogDensity = biome.fogDensity;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = biome.fog * .8f;
            RenderSettings.sun.color = biome.sun;
            View.backgroundColor = biome.fog;
            material.SetColor("_MenuFogColor", biome.fog);
            material.SetFloat("_MenuFogDensity", biome.fogDensity);
            foreach (var m in materials.Values) { m.SetFloat("_PathPhase", phase); m.SetFloat("_PathOffset", offset); m.SetColor("_MenuFogColor", biome.fog); m.SetFloat("_MenuFogDensity", biome.fogDensity); }

            var ground = new Geometry();
            const int count = 100;
            const float step = 1.8f;
            for (int z = 0; z < count; z++)
            for (int x = 0; x < count; x++)
            {
                float px = x * step - 90, pz = z * step - 60;
                var a = Point(px, pz);
                var b = Point(px, pz + step);
                var c = Point(px + step, pz);
                var d = Point(px + step, pz + step);
                ground.Triangle(a, b, c, Color.white);
                ground.Triangle(c, b, d, Color.white);
            }
            CreateMesh("Rolling terrain", ground, "ground");

            var trees = Resources.LoadAll<GameObject>("LandscapeModels/Trees/Prefabs");
            var grass = Resources.LoadAll<GameObject>("LandscapeModels/Grass/Prefabs");
            var debris = Resources.LoadAll<GameObject>("LandscapeModels/DireDetails/Prefabs");
            var decorations = new Geometry();
            var trunks = new Geometry();
            var foliage = new Geometry();
            var rocks = new Geometry();
            for (int i = 0; i < biome.decorationCount; i++)
            {
                float x = Next(-74, 74), z = Next(-30, 105);
                if (Mathf.Abs(x - PathX(z)) < 5 || (new Vector2(x - 15, z - 43)).sqrMagnitude < 130) continue;
                var p = Point(x, z);
                float scale = Next(biome.decorationScale.x, biome.decorationScale.y);
                if (biome.decorationPrefabs != null && biome.decorationPrefabs.Length > 0)
                {
                    var prefab = biome.decorationPrefabs[random.Next(biome.decorationPrefabs.Length)];
                    if (prefab)
                    {
                        var instance = Instantiate(prefab, p, Quaternion.Euler(0, Next(0, 360), 0), scenery);
                        instance.transform.localScale *= scale;
                    }
                }
                else if (trees.Length > 0)
                {
                    var tree = trees[random.Next(trees.Length)];
                    var instance = Instantiate(tree, p, Quaternion.Euler(0, Next(0, 360), 0), scenery);
                    instance.transform.localScale *= scale * Next(1.4f, 2.2f);
                }
                else
                {
                    float h = Next(4, 9) * scale;
                    trunks.Cone(p, .22f * scale, h * .65f, new Color(.15f, .13f, .10f), 6);
                    for (int tier = 0; tier < 3; tier++)
                        foliage.Cone(p + Vector3.up * (h * .22f + tier * h * .20f),
                            h * (.31f - tier * .065f), h * .55f, biome.foliage * Next(.7f, 1.25f), 7);
                }
            }
            // Small authored props follow the terrain and leave the middle of the road readable.
            if (grass.Length > 0)
            for (int i = 0; i < 350; i++)
            {
                float x = Next(-58, 65), z = Next(-25, 100);
                if (Mathf.Abs(x - PathX(z)) < 4.5f) continue;
                var instance = Instantiate(grass[random.Next(grass.Length)], Point(x, z),
                    Quaternion.Euler(0, Next(0, 360), 0), scenery);
                instance.transform.localScale *= Next(.8f, 1.5f);
            }
            if (debris.Length > 0)
            for (int i = 0; i < 42; i++)
            {
                float z = Next(-25, 100);
                float side = random.Next(2) == 0 ? -1 : 1;
                float x = PathX(z) + side * Next(2.5f, 6.5f);
                var instance = Instantiate(debris[random.Next(debris.Length)], Point(x, z),
                    Quaternion.Euler(0, Next(0, 360), 0), scenery);
                instance.transform.localScale *= Next(.8f, 1.4f);
            }
            for (int i = 0; i < 65; i++)
            {
                var p = Point(Next(-65, 65), Next(-25, 100));
                rocks.Rock(p, new Vector3(Next(.5f, 2), Next(.5f, 1.8f), Next(.5f, 2)), biome.highland * Next(.7f, 1.1f));
            }
            // Temporary landmark; a biome can replace the procedural vegetation with authored prefabs.
            var origin = Point(15, 43);
            Color stone = Color.Lerp(biome.highland, new Color(.3f, .32f, .34f), .55f);
            for (int side = -1; side <= 1; side += 2)
            {
                var tower = origin + new Vector3(side * 5, 0, 0);
                decorations.Box(tower, new Vector3(3.2f, 11, 3.2f), stone);
                decorations.Box(tower + Vector3.up * 11, new Vector3(4, .8f, 4), stone * 1.1f);
                for (int battlement = 0; battlement < 3; battlement++)
                    decorations.Box(tower + new Vector3((battlement - 1) * 1.4f, 11.8f, -1.5f), new Vector3(.8f, 1.1f, 1), stone);
            }
            decorations.Box(origin + Vector3.up * 7, new Vector3(8, 2.8f, 2.5f), stone);
            decorations.Box(origin + new Vector3(0, 0, 5), new Vector3(16, 5.5f, 2), stone * .8f);
            for (int i = 0; i < 18; i++)
                rocks.Rock(origin + new Vector3(Next(-10, 10), 0, Next(-8, 5)), new Vector3(1.2f, .8f, 1), stone);
            CreateMesh("Tree trunks", trunks, "bark");
            CreateMesh("Conifer foliage", foliage, "foliage");
            CreateMesh("Rocks", rocks, "rock");
            CreateMesh("Forgotten gate", decorations, "masonry");

            var mountains = new Geometry();
            for (int i = 0; i < 14; i++)
                mountains.Cone(new Vector3(-110 + i * 18, -8, 112 + Next(-5, 12)), Next(17, 26), Next(22, 52),
                    Color.Lerp(biome.highland, biome.fog, .6f), 7);
            CreateMesh("Distant peaks", mountains, "rock");
        }

        public float Height(float x, float z)
        {
            float noise = Mathf.PerlinNoise(offset + x * Biome.noiseScale, offset + z * Biome.noiseScale);
            float small = Mathf.PerlinNoise(offset + x * .1f, offset + z * .1f) * .8f;
            float clearing = Mathf.SmoothStep(.15f, 1, Mathf.Abs(x - PathX(z)) / 22);
            return (noise * Biome.relief + small) * (.35f + .65f * clearing);
        }

        float PathX(float z) => 8 + Mathf.Sin(z * .045f + phase) * 9;
        Vector3 Point(float x, float z) => new Vector3(x, Height(x, z), z);
        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);

        void CreateMesh(string label, Geometry geometry, string textureName)
        {
            var mesh = geometry.Build(label);
            owned.Add(mesh);
            var obj = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(scenery, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            if (!materials.TryGetValue(textureName, out var surface))
            {
                surface = new Material(material) { name = "Landscape " + textureName };
                var texture = Resources.Load<Texture2D>("Landscape/" + textureName);
                if (texture) { texture.wrapMode = TextureWrapMode.Repeat; surface.SetTexture("_SurfaceTex", texture); }
                if (textureName == "ground")
                {
                    surface.SetFloat("_IsTerrain", 1);
                    surface.SetTexture("_PathTex", Resources.Load<Texture2D>("Landscape/path"));
                }
                surface.SetFloat("_PathPhase", phase);
                surface.SetFloat("_PathOffset", offset);
                surface.SetFloat("_TextureScale", textureName == "foliage" ? .4f : textureName == "bark" ? .5f : .16f);
                materials.Add(textureName, surface);
            }
            obj.GetComponent<MeshRenderer>().sharedMaterial = surface;
        }

        void OnDestroy()
        {
            foreach (var item in owned) if (item) Destroy(item);
            foreach (var surface in materials.Values) if (surface) Destroy(surface);
            if (material) Destroy(material);
        }

        sealed class Geometry
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> indices = new List<int>();
            readonly List<Color> colors = new List<Color>();
            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(color); colors.Add(color); colors.Add(color);
                indices.Add(n); indices.Add(n + 1); indices.Add(n + 2);
            }
            public void Cone(Vector3 p, float radius, float height, Color color, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides, b = (i + 1) * Mathf.PI * 2 / sides;
                    Triangle(p + new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius),
                        p + Vector3.up * height, p + new Vector3(Mathf.Cos(b) * radius, 0, Mathf.Sin(b) * radius), color);
                }
            }
            public void Rock(Vector3 p, Vector3 size, Color color)
            {
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI / 3, b = (i + 1) * Mathf.PI / 3;
                    Triangle(p + Vector3.Scale(new Vector3(Mathf.Cos(a), .2f, Mathf.Sin(a)), size),
                        p + Vector3.up * size.y, p + Vector3.Scale(new Vector3(Mathf.Cos(b), .2f, Mathf.Sin(b)), size), color);
                }
            }
            public void Box(Vector3 bottom, Vector3 size, Color color)
            {
                Vector3 p = bottom + Vector3.up * size.y / 2;
                Vector3 s = size / 2;
                var v = new[] { p + new Vector3(-s.x,-s.y,-s.z), p + new Vector3(s.x,-s.y,-s.z),
                    p + new Vector3(s.x,s.y,-s.z), p + new Vector3(-s.x,s.y,-s.z),
                    p + new Vector3(-s.x,-s.y,s.z), p + new Vector3(s.x,-s.y,s.z),
                    p + new Vector3(s.x,s.y,s.z), p + new Vector3(-s.x,s.y,s.z) };
                int[] faces = {0,3,2,0,2,1, 5,6,7,5,7,4, 4,7,3,4,3,0, 1,2,6,1,6,5, 3,7,6,3,6,2};
                for (int i = 0; i < faces.Length; i += 3) Triangle(v[faces[i]], v[faces[i+1]], v[faces[i+2]], color);
            }
            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
