#if UNITY_EDITOR
using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class VisualRunReplayTests
    {
        internal static DungeonRunReplay Create(Fixture f, DungeonPresentationPolicy policy)
        {
            var context = new DungeonDraftContext(f.Production, f.Configuration, f.Occupancy, f.Profile);
            Assert.That(DungeonRunReplay.TryCreate(f.Runtime.runHistory.LatestOutcome, f.State, f.Production.Catalog,
                context.Fingerprint(f.State), CorridorFingerprint(f), policy, out var replay, out var reason), Is.True, reason);
            return replay;
        }
        internal static string CorridorFingerprint(Fixture f)
        {
            Assert.That(RunTransientEvidence.TryCorridorFingerprint(f.Runtime.runHistory.LatestOutcome,
                f.Runtime.corridorContent, f.Profile.Canonical, out var fingerprint), Is.True);
            return fingerprint;
        }
    }
}
#endif
