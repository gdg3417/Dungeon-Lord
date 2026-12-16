#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public partial class H1F4RecoveryIntegrationTests
    {
        // Native retention (2026-12-16), item 6. The occupied root records each expedition's admission basis
        // only for the native coordinator. The controlled schema-23 coordinator must keep exactly its prior
        // behavior: no recorded basis, the same admitted roster and a verifiable reference.
        [Test]
        public void FineDetachedForegroundSchemaTwentyThreeAdmissionRecordsNoNativeBasis()
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false);
            var layout = fixture.State.Floors.Single();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(
                layout.RoomContents.Assignments.Single().AssignmentId, layout.FloorInstanceId)));
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var anchors = floor.RoomContents.Assignments.Select(assignment =>
                new FineDetachedForeground.Address(assignment.AssignmentId, new FineCell(5, 5), CardinalOrientation.Zero));
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var session = h.Service.OpenDetachedFineForeground(manifest, anchors, automaticMovement: false);

            Assert.That(session.Roster, Is.Not.Empty, "The controlled path still admits its roster");
            Assert.That(session.VerifyReference(1, out _, out _, out _), Is.True);
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            Assert.That((bool)typeof(FineDetachedForeground).GetField("native", any).GetValue(session), Is.False);
            object state = typeof(FineDetachedForeground).GetField("confirmed", any).GetValue(session);
            var expeditions = (IDictionary)(state.GetType().GetField("Expeditions", any)?.GetValue(state) ??
                state.GetType().GetProperty("Expeditions", any).GetValue(state));
            Assert.That(expeditions.Count, Is.Positive);
            foreach (var expedition in expeditions.Values)
            {
                var type = expedition.GetType();
                Assert.That(type.GetField("AdmissionRuntime", any).GetValue(expedition), Is.Null);
                Assert.That(type.GetField("AdmissionContinuity", any).GetValue(expedition), Is.Null);
            }
        }
    }
}
#endif
