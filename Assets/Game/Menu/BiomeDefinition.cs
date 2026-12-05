using UnityEngine;

namespace Zachet.Menu
{
    public enum MenuTimeOfDay
    {
        Dawn,
        Day,
        Dusk,
        Night
    }

    public enum BiomeStyle
    {
        Auto,
        Pinewood,
        EmeraldValley,
        CursedWastes,
        AshenHighland
    }

    [CreateAssetMenu(menuName = "Zachet/Menu/Biome")]
    public sealed class BiomeDefinition : ScriptableObject
    {
        public string displayName = "Безымянные земли";
        public BiomeStyle style = BiomeStyle.Auto;

        [Header("Terrain Palette")]
        public Color ground = new Color(.10f, .17f, .13f);
        public Color highland = new Color(.23f, .27f, .25f);
        public Color pathTint = new Color(.88f, .80f, .70f);
        public Color peakColor = new Color(.65f, .70f, .76f);
        public Color foliage = new Color(.045f, .105f, .085f);
        public Color fog = new Color(.16f, .23f, .25f);
        public Color sun = new Color(1f, .80f, .55f);

        [Header("Terrain Shape & Density")]
        [Range(2, 20)] public float relief = 9;
        [Range(.01f, .1f)] public float noiseScale = .035f;
        [Range(0, 400)] public int decorationCount = 160;
        [Range(0, 100)] public int rockClusterCount = 26;
        [Range(0f, 2f)] public float grassDensity = 1f;
        [Range(0f, 2f)] public float debrisDensity = .65f;
        [Range(.002f, .04f)] public float fogDensity = .012f;
        public bool hasRoadGate = true;

        [Header("Atmosphere & Skybox")]
        [Tooltip("Empty: all four times of day can appear randomly.")]
        public MenuTimeOfDay[] allowedTimes;
        public Color skyZenithDay = new Color(.14f, .33f, .62f);
        public Color skyHorizonDay = new Color(.56f, .73f, .86f);
        public Color skyZenithNight = new Color(.03f, .05f, .13f);
        public Color skyHorizonNight = new Color(.09f, .16f, .26f);
        public Color dawnDuskHorizon = new Color(.88f, .47f, .28f);
        public Color moonColor = new Color(.78f, .87f, 1f);
        [Range(0f, 1f)] public float cloudCoverage = .42f;
        [Range(0f, 1f)] public float auroraIntensity = 0f;
        [Tooltip("Optional skybox material (e.g. from an asset pack). Leave empty for procedural biome/time skybox.")]
        public Material skyboxOverride;

        [Header("Prefabs & Audio")]
        [Tooltip("Empty: uses biome-appropriate prefabs from Resources or procedural conifers.")]
        public GameObject[] decorationPrefabs;
        public Vector2 decorationScale = new Vector2(.8f, 1.5f);
        [Tooltip("Empty: uses procedural multi-faceted boulder clusters.")]
        public GameObject[] rockPrefabs;
        public GameObject[] grassPrefabs;
        public GameObject[] detailPrefabs;
        public AudioClip ambience;
    }
}
