using UnityEngine;

namespace Zachet.Menu
{
    public enum HeroPrimaryAttribute
    {
        Strength = 0,
        Agility = 1,
        Intelligence = 2
    }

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

        [Header("Attributes & Combat")]
        public HeroPrimaryAttribute primaryAttribute = HeroPrimaryAttribute.Strength;
        public float baseStrength = 25f;
        public float baseAgility = 14f;
        public float baseIntelligence = 16f;
        public float baseHealth = 150f;
        public float baseMana = 50f;
        public float baseHealthRegen = 1.0f;
        public float baseManaRegen = 0.5f;
        public float baseArmor = 1f;
        public float baseMagicResistancePercent = 0f;
        [Range(0f, 75f)] public float baseEvasionPercent = 0f;
        public float baseAttackDamage = 32f;
        public float baseAttackSpeed = 100f;
        public float baseAttackTime = 1.6f;
        public float attackRange = 2.4f;
        public float moveSpeed = 5.4f;
    }
}
