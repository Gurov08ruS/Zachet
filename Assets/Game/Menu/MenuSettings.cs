using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.IO;
using System;

namespace Zachet.Menu
{
    [System.Serializable]
    public sealed class MenuSettings
    {
        const string Prefix = "Zachet.Menu.";
        public float master = 0.8f;
        public float effects = .8f;
        public float ambience = .45f;
        public int quality;
        public int width;
        public int height;
        public bool fullscreen = true;
        public bool customDisplay;
        public float renderScale = 1f;
        public int shadows = 2, shadowDistance = 2, textures = 2, filtering = 2, antialiasing = 1, lod = 2;
        public bool vsync = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplySavedAtStartup() => Load().ApplyDisplay();

        public static Vector2Int GetNativeResolution()
        {
            int w = Display.main != null ? Display.main.systemWidth : 0;
            int h = Display.main != null ? Display.main.systemHeight : 0;
            if (w <= 0 || h <= 0)
            {
                var current = Screen.currentResolution;
                w = current.width;
                h = current.height;
            }
            if (w <= 0 || h <= 0)
            {
                w = Screen.width;
                h = Screen.height;
            }
            return new Vector2Int(Mathf.Max(640, w), Mathf.Max(480, h));
        }

        public static MenuSettings Load()
        {
            bool hasCustomDisplay = PlayerPrefs.GetInt(Prefix + "DisplayConfigured", 0) != 0;
            var native = GetNativeResolution();
            var value = new MenuSettings
            {
                master = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", .8f)),
                effects = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Effects", .8f)),
                ambience = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Ambience", .45f)),
                quality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel()), 0,
                    Mathf.Max(0, QualitySettings.names.Length - 1)),
                width = hasCustomDisplay ? Mathf.Max(640, PlayerPrefs.GetInt(Prefix + "Width", native.x)) : native.x,
                height = hasCustomDisplay ? Mathf.Max(480, PlayerPrefs.GetInt(Prefix + "Height", native.y)) : native.y,
                fullscreen = !hasCustomDisplay || PlayerPrefs.GetInt(Prefix + "Fullscreen", 1) != 0,
                customDisplay = hasCustomDisplay,
                renderScale = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "RenderScale", 1f), .75f, 1f),
                shadows = ReadLevel("Shadows", 2, 3),
                shadowDistance = ReadLevel("ShadowDistance", 2, 3),
                textures = ReadLevel("Textures", 2, 2),
                filtering = ReadLevel("Filtering", 2, 2),
                antialiasing = ReadLevel("Antialiasing", 1, 3),
                lod = ReadLevel("LOD", 2, 2),
                vsync = PlayerPrefs.GetInt(Prefix + "VSync", 1) != 0
            };
            return value;
        }

        static int ReadLevel(string key, int fallback, int max) => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + key, fallback), 0, max);

        public void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "Master", master);
            PlayerPrefs.SetFloat(Prefix + "Effects", effects);
            PlayerPrefs.SetFloat(Prefix + "Ambience", ambience);
            PlayerPrefs.SetInt(Prefix + "Quality", quality);
            PlayerPrefs.SetInt(Prefix + "DisplayConfigured", customDisplay ? 1 : 0);
            if (customDisplay)
            {
                PlayerPrefs.SetInt(Prefix + "Width", width);
                PlayerPrefs.SetInt(Prefix + "Height", height);
                PlayerPrefs.SetInt(Prefix + "Fullscreen", fullscreen ? 1 : 0);
            }
            else
            {
                PlayerPrefs.DeleteKey(Prefix + "Width");
                PlayerPrefs.DeleteKey(Prefix + "Height");
                PlayerPrefs.DeleteKey(Prefix + "Fullscreen");
            }
            PlayerPrefs.SetFloat(Prefix + "RenderScale", Mathf.Clamp(renderScale, .75f, 1f));
            PlayerPrefs.SetInt(Prefix + "Shadows", shadows);
            PlayerPrefs.SetInt(Prefix + "ShadowDistance", shadowDistance);
            PlayerPrefs.SetInt(Prefix + "Textures", textures);
            PlayerPrefs.SetInt(Prefix + "Filtering", filtering);
            PlayerPrefs.SetInt(Prefix + "Antialiasing", antialiasing);
            PlayerPrefs.SetInt(Prefix + "LOD", lod);
            PlayerPrefs.SetInt(Prefix + "VSync", vsync ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void ApplyDisplay()
        {
            QualitySettings.SetQualityLevel(quality, true);
            QualitySettings.globalTextureMipmapLimit = 2 - textures;
            QualitySettings.anisotropicFiltering = (AnisotropicFiltering)filtering;
            QualitySettings.lodBias = new[] { .5f, 1f, 2f }[lod];
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            Application.targetFrameRate = -1;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                pipeline.renderScale = Mathf.Clamp(renderScale, .75f, 1f);
                // FSR 1 is the built-in spatial upscaler; URP falls back to bilinear when unsupported.
                pipeline.upscalingFilter = FSRUtils.IsSupported() ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Linear;
                pipeline.shadowDistance = shadows == 0 ? 0 : new[] { 15f, 30f, 50f, 100f }[shadowDistance];
                pipeline.mainLightShadowmapResolution = new[] { 256, 512, 1024, 2048 }[shadows];
                pipeline.additionalLightsShadowmapResolution = new[] { 256, 512, 1024, 2048 }[shadows];
                pipeline.shadowCascadeCount = shadows < 2 ? 1 : shadows == 2 ? 2 : 4;
                pipeline.msaaSampleCount = new[] { 1, 2, 4, 8 }[antialiasing];
            }
            if (!Application.isEditor)
                Screen.SetResolution(Mathf.Max(640, width), Mathf.Max(480, height),
                    fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }
}
