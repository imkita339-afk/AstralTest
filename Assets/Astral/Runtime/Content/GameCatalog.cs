using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName = "Astral/Game catalog")]
    public sealed class GameCatalog : ScriptableObject
    {
        public StarAsset[] Stars;
        [HideInInspector] public int ProgressionVersion;
        [HideInInspector] public ConstellationAsset[] Constellations;
        public WeaponAsset[] Weapons;
        public EnemyAsset[] Enemies;
        public BiomeAsset[] Biomes;
        public RunDefinition Run;
        public EnvironmentLibrary Environment;
        public BiomeAsset Biome(BiomeId id) => Biomes.First(b=>b && b.Id==id);
        [Header("Run")]
        [Range(2,8)] public int SectorCount = 3;
        [HideInInspector] public int IslandCount = 5; // Retained for existing catalogs; floors use RoomCount.
        [InspectorName("Landscape landmarks"),Range(FloorLayout.MinRooms,FloorLayout.MaxRooms)] public int RoomCount = 10;
        [Range(2,15)] public int BaseEnemies = 5;
        [Header("Movement")]
        public MovementProfile Movement;
        public FootIKProfile FootIK;
        public GravihammerAsset Gravihammer;
        public float MoveSpeed = 7, SprintMultiplier = 1.4f, JumpHeight = 2.6f, DashSpeed = 23, DashCooldown = 1.1f;
        [Header("Player")]
        public float BaseHealth = 60, BaseFlow = 20, FlowRegen = 3;
        public float ParryFlow = 12, DashFlow = 8;
        [Header("Presentation")]
        public HeroAppearanceAsset HeroAppearance;
        public bool ReducedEffects;
        [Range(.2f,1)] public float FriendlyEffectOpacity = .4f;
        public StarAsset Star(string id) => Stars.FirstOrDefault(s=>s != null && s.Spec.Id==id);
        public WeaponAsset Weapon(WeaponForm form) => Weapons.FirstOrDefault(w=>w != null && w.Form==form) ?? Weapons[0];
        public ConstellationSpec[] Patterns => Constellations.Where(c=>c != null).Select(c=>c.Spec).ToArray();
    }
}
