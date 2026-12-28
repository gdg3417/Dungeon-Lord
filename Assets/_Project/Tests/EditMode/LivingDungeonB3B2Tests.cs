#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEngine;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class LivingDungeonB3B2Tests
    {
        internal static SaveService Service(Fixture f, ITimeSource utc, out TimeService time, Func<double> monotonic = null)
        {
            var inputs = f.Context.RecoveryInputs;
            time = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds,
                inputs.Bootstrap.timeRules.detectClockSkewSeconds, utc, monotonic ?? (() => 0));
            time.BeginRecoveryForeground(inputs.TwoFloor.UnitsPerSecond);
            var service = new SaveService(new SimpleLogger(false, (level, message) => { }),
                new SaveConfig { fileName = Path.GetFileName(f.ActivePath), useAtomicWrites = true }, Path.GetDirectoryName(f.ActivePath));
            service.ConfigureCanonical(f.Profile, f.Production, f.Compatibility, f.Configuration,
                LegacyGameplayConfigurationContract.SerializeCanonical(f.Configuration), f.Occupancy);
            service.ConfigureStructuralEconomy(f.Economy); service.ConfigureContentAcquisitionEconomy(f.Acquisition);
            service.ConfigureStructuralRemovalPolicy(f.RemovalPolicy);
            service.SetTimeSourceForTests(utc);
            service.SetPreflightEvaluatorForTests(path => new SpatialMigrationActivationPreflight(true,
                SpatialMigrationCapabilityReason.Ready, SpatialMigrationPlatform.WindowsEditor, f.FileSystem, path));
            service.ConfigureRecovery(inputs, time);
            var loaded = service.LoadOrCreate("foreground-test", out string banner);
            Assert.That(loaded, Is.Not.Null, banner); f.Runtime = loaded; f.State = loaded.validatedCanonicalSpatialState;
            time.BindLoadedForegroundHorizon(loaded.livingDungeon.Scheduler?.AcceptedThrough ?? -1);
            time.AttachSave(loaded); service.CanonicalRuntimePublished += time.AttachSave;
            return service;
        }
    }
}
#endif
