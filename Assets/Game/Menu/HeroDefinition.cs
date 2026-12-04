using UnityEngine;

namespace Zachet.Menu
{
    [CreateAssetMenu(menuName = "Zachet/Menu/Hero")]
    public sealed class HeroDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public string role;
        [TextArea] public string description;
        public Color accent = new Color(.6f, .4f, .2f);
        public Sprite portrait;
        public GameObject previewPrefab;
        [Min(.01f)] public float previewScale = 1;
        public Vector3 previewRotation;
        public int health = 100;
        public int mana = 50;
    }
}
