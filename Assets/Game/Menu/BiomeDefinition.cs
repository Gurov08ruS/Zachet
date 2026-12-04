using UnityEngine;

namespace Zachet.Menu
{
    [CreateAssetMenu(menuName = "Zachet/Menu/Biome")]
    public sealed class BiomeDefinition : ScriptableObject
    {
        public string displayName = "Безымянные земли";
        public Color ground = new Color(.10f, .17f, .13f);
        public Color highland = new Color(.23f, .27f, .25f);
        public Color foliage = new Color(.045f, .105f, .085f);
        public Color fog = new Color(.16f, .23f, .25f);
        public Color sun = new Color(1f, .80f, .55f);
        [Range(2, 20)] public float relief = 9;
        [Range(.01f, .1f)] public float noiseScale = .035f;
        [Range(0, 400)] public int decorationCount = 160;
        [Range(.002f, .04f)] public float fogDensity = .012f;
        [Tooltip("Empty: procedural conifers and rocks. Prefabs should have their pivot at ground level.")]
        public GameObject[] decorationPrefabs;
        public Vector2 decorationScale = new Vector2(.8f, 1.5f);
        public AudioClip ambience;
    }
}
