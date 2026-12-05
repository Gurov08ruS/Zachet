using UnityEngine;

namespace Zachet.Menu
{
    [CreateAssetMenu(menuName = "Zachet/Menu/Catalog")]
    public sealed class MenuCatalog : ScriptableObject
    {
        public BiomeDefinition[] biomes;
        public HeroDefinition[] heroes;
        public Font interfaceFont;
        public Font titleFont;
        public Font fallbackFont;
        public Shader landscapeShader;
        public Shader skyboxShader;
        [Tooltip("Scene path from Build Settings. Empty: selection only, until gameplay exists.")]
        public string gameplayScene;
        public AudioClip hoverSound;
        public AudioClip clickSound;
    }

    // Future gameplay reads this once when creating the player.
    public static class RunSelection
    {
        public static HeroDefinition Hero { get; internal set; }
    }
}
