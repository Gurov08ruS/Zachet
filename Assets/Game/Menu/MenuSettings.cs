using UnityEngine;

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
        public bool fullscreen;

        public static MenuSettings Load()
        {
            var value = new MenuSettings
            {
                master = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", .8f)),
                effects = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Effects", .8f)),
                ambience = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Ambience", .45f)),
                quality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel()), 0,
                    Mathf.Max(0, QualitySettings.names.Length - 1)),
                width = PlayerPrefs.GetInt(Prefix + "Width", Screen.width),
                height = PlayerPrefs.GetInt(Prefix + "Height", Screen.height),
                fullscreen = PlayerPrefs.GetInt(Prefix + "Fullscreen", Screen.fullScreen ? 1 : 0) != 0
            };
            return value;
        }

        public void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "Master", master);
            PlayerPrefs.SetFloat(Prefix + "Effects", effects);
            PlayerPrefs.SetFloat(Prefix + "Ambience", ambience);
            PlayerPrefs.SetInt(Prefix + "Quality", quality);
            PlayerPrefs.SetInt(Prefix + "Width", width);
            PlayerPrefs.SetInt(Prefix + "Height", height);
            PlayerPrefs.SetInt(Prefix + "Fullscreen", fullscreen ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void ApplyDisplay()
        {
            QualitySettings.SetQualityLevel(quality, true);
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = 60;
            if (!Application.isEditor)
                Screen.SetResolution(Mathf.Max(640, width), Mathf.Max(480, height),
                    fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }
}
