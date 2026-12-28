#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class H1F4RecoveryTransitionTests : H1F4RecoveryContractTests
    {
        internal static RecoveryRuntimeInputs Bundle(Fixture f, byte[][] bytes = null) => new RecoveryRuntimeInputs(bytes ?? Inputs(),
            f.Production, ProductionSpatialContentWorkloadLimitParser.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json")).Limits, f.Profile.Canonical);
    }
}
#endif
