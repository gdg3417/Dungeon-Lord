#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace DungeonBuilder.M0.Tests.PlayMode
{
    public sealed class LivingDungeonTwoFloorPlayModeTests
    {
        [UnityTest] public IEnumerator DetachedFineLandingKeepsOneOccupiedFloorAndLeavesTheNativeAuthorityIntact()
        {
            yield return null;
            var type = Type.GetType("DungeonBuilder.M0.Tests.EditMode.H1F4RecoveryIntegrationTests, Assembly-CSharp", true);
            var method = type.GetMethod("FineDetachedForegroundLandsAllSurvivorsBeforeReleasingSource");
            Assert.That(method, Is.Not.Null);
            Assert.DoesNotThrow(() => method.Invoke(Activator.CreateInstance(type), null));
            yield return null;
        }

        [UnityTest] public IEnumerator ScheduledStarterFightReconstructsFromForegroundObservations()
        {
            yield return null;
            var type = Type.GetType("DungeonBuilder.M0.Tests.EditMode.H1F4RecoveryIntegrationTests, Assembly-CSharp", true);
            var method = type.GetMethod("FineDetachedForegroundConsumesPositiveOpportunityAndFightsStarterDefender");
            Assert.That(method, Is.Not.Null);
            long before = GC.GetTotalMemory(true);
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            Assert.DoesNotThrow(() => method.Invoke(Activator.CreateInstance(type), new object[] {
                "placement.option.monster.goblin", true, 1, false
            }));
            elapsed.Stop();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            long after = GC.GetTotalMemory(true);
            TestContext.WriteLine($"starter PlayMode workload ms={elapsed.Elapsed.TotalMilliseconds:F2}, " +
                $"process managed-live before={before}, after={after}, " +
                $"thread-allocated={(allocated > 0 ? allocated.ToString() : "counter unavailable")}");
            yield return null;
        }
    }
}
#endif
