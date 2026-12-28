#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class H1F4RecoveryContractTests
    {
        internal static readonly string[] Paths = {
            "Assets/_Project/Data/Bootstrap/run_simulation_config.json", "Assets/_Project/Resources/passive_online_mana.json",
            "Assets/_Project/Resources/structural_economy.json", "Assets/_Project/Resources/monster_recovery.json",
            "Assets/_Project/Data/Production/DungeonSpatial/content_manifest.json", "Assets/_Project/Data/Production/DungeonSpatial/dungeon_spatial_content.json",
            "Assets/_Project/Resources/living_dungeon_foreground.json", "Assets/_Project/Resources/living_dungeon_foreground_v2.json",
            "Assets/_Project/Data/Production/Save/room_content_spatial_occupancy.json",
            "Assets/_Project/Data/Production/DungeonSpatial/spatial_layout_compatibility_profiles.json",
            "Assets/_Project/Data/Bootstrap/content_bootstrap.json", "Assets/_Project/Data/Bootstrap/loot_config.json" };
        internal static byte[][] Inputs() => Paths.Select(File.ReadAllBytes).ToArray();
    }
}
#endif
