#if UNITY_EDITOR
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using DungeonBuilder.M0.Gameplay.Structures;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class CombatC0IntegrationTests
    {
        private static string Json => File.ReadAllText("Assets/_Project/Data/Bootstrap/run_simulation_config.json");
        internal static RunSimulationConfig Config()
        {
            Assert.That(BootstrapConfigValidationService.TryParseRunSimulationConfig(Json, out var c), Is.True);
            PhaseSixA4Tests.ForceDescent(c, true); return c;
        }
    }
}
#endif
