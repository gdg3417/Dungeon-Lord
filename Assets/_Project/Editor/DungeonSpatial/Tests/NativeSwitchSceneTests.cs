using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0.Tests
{
    // The switch-over (activation PR 2, step 13): what the player gets in the normal game, and that the system before it can
    // neither write a save nor run its clock.
    public sealed partial class NativePreviewSceneTests
    {
        // Until the Architecture milestone the normal game has one floor and no side branches (owner decision 2026-12-27).
        [UnityTest, Timeout(600000)]
        public IEnumerator TheNormalGameHasOneFloorAndNoSideBranches()
        {
            normalGame = true;
            yield return Boot(1);
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.EqualTo(300).Within(1));
            Assert.That(Root.Save.completedResearch?.ProjectIds ?? Array.Empty<string>(), Is.Empty);
            Assert.That(Ui.Q("previewTools"), Is.Null, "No buttons for play tests.");
            yield return BuildFirstRoom();
            Click("manageFloors");
            yield return Until(() => Ui.Q<Label>("floorConstructionReason").text.Length > 0, "the answer about a second floor");
            Assert.That(Ui.Q<Button>("constructFloor").enabledSelf, Is.False, "A second floor needs research that does not exist yet.");
            Assert.That(Ui.Q<Label>("floorConstructionInfo").text, Does.Contain(Message("ui.dungeon.floors.permit_missing")));
            Assert.That(Root.SaveService.HasFloorConstructionPermission(Root.Save), Is.False);
            // Not even past the screen.
            var action = Live.Request(FineNativeBootstrap.PlayerActionKind.FloorShell, null,
                permission: (DungeonBuilder.M0.GateEvaluationInput)typeof(ProductionDungeonController).GetMethod("NativePurchase", Any).Invoke(controller, null));
            yield return Until(() => Live.Settled(action), "the answer");
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused));
            Assert.That(action.Reason, Is.EqualTo(FloorConstructionResearchAuthority.ResearchRequiredReason));
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Length, Is.EqualTo(1));
            // Everything of the one floor works.
            Click("manageFloors");
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return SaveDraft();
        }

        // What starts, replaces or ends the native dungeon. That would end this test. Everything else is called below.
        private static bool OfTheNativeDungeon(MethodInfo method) => method.DeclaringType == typeof(GameRoot) &&
            (method.Name.Contains("Native") || method.Name.Contains("PlayerResearch") ||
                new[] { "OnApplicationPause", "OnApplicationFocus", "OnEnable", "OnDisable", "RefillPreviewMana", "FinishPreviewResearch", "ChangePreviewReports" }.Contains(method.Name));
        private static readonly string[] NativeWays = { "StartNewNativeDungeon", "TryDeleteSaveFromDevPanel", "UseNativeCopy", "RetryNativePlay", "ReopenNativePlay",
            "OpenNativePlay", "ShowOpenedNativePlay", "StartNativePlay", "FailNativeStart", "CloseNativePlay", "CloseAndPlayAhead", "EndNativeUnsaved", "NativeMayEnd", "QuitNativePlay",
            "ApplyApplicationQuit", "OnApplicationQuit", "OnDestroy", "Awake", "Start", "InitializeServicesAndData", "RequestNativePlayForTests" };

        // The old save lies in the same folder and nobody else may open it meanwhile. The dungeon is played, paused and resumed.
        // Then the dungeon stands still, and every method of the old save service and of the game is called, with values that make
        // sense where there are some: not one byte changes in the whole folder, and the old clock never exists. Last come the
        // methods of the native dungeon itself. They may save it, but the old save and the old clock stay out of their reach too.
        [UnityTest, Timeout(600000)]
        public IEnumerator NothingReachesTheOldSaveOrTheOldClock()
        {
            string folder = Application.persistentDataPath;
            Directory.CreateDirectory(folder);
            string mark = Guid.NewGuid().ToString("N");
            // The files that the system before it owned: the save, its copies and its evidence.
            var old = new[] { NativePlay.NormalSaveFile, NativePlay.NormalSaveFile + ".tmp", NativePlay.NormalSaveFile + ".bak_1", "save_primary.gd66-" + mark + ".original.bak",
                NativePlay.NormalSaveFile + ".dungeon-draft" }.Select(name => Path.Combine(folder, name)).ToArray();
            foreach (string path in old) Assert.That(File.Exists(path), Is.False, "An isolated folder has no old save.");
            foreach (string path in old) File.WriteAllText(path, "old save " + mark + " " + Path.GetFileName(path));
            var held = old.Select(path => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)).ToArray();
            try
            {
                yield return Boot(4);
                Assert.That(Root.SaveService.NativePlay, Is.True);
                Assert.That(Path.GetFileName(Root.SaveService.SavePath), Is.EqualTo(filename));
                yield return BuildFirstRoom();
                yield return Edit();
                yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
                yield return Place("lootCategory", CheapLoot, 5, 5);
                yield return SaveDraft();
                yield return Until(() => Root.Save.runHistory?.NextRunSequence > 1, "a visit", 300);
                Focus(false);
                yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the pause");
                Focus(true);
                yield return Until(() => Live.Status == FineLiveDungeon.State.Running, "the dungeon");
                Assert.That(Root.TimeService, Is.Null, "The old clock does not exist.");
                Assert.That(Root.SaveService.CanonicalSession, Is.Null, "The old save service holds no save.");

                Focus(false);
                yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the pause");
                yield return null; yield return null;
                LogAssert.ignoreFailingMessages = true;
                var before = Everything(folder, old);
                int called = 0, refused = 0;
                var wrong = new List<string>();
                var status = Live.Status;
                foreach (var (target, native) in new (object, bool)[] { (Root.SaveService, false), (Root, false), (Root, true) })
                    foreach (var method in target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(item => OfTheNativeDungeon(item) == native && !item.IsSpecialName && !item.ContainsGenericParameters && !NativeWays.Contains(item.Name) && !item.Name.StartsWith("Qualify", StringComparison.Ordinal) && !item.Name.EndsWith("ForTests", StringComparison.Ordinal))
                        .OrderBy(item => item.ToString(), StringComparer.Ordinal))
                    {
                        called++;
                        try
                        {
                            // An answer that is a list or a coroutine only begins to work when it is read.
                            object answer = method.Invoke(target, method.GetParameters().Select(Value).ToArray());
                            if (answer is IEnumerator later) for (int step = 0; step < 3 && later.MoveNext(); step++) { }
                        }
                        catch (Exception) { refused++; } // Only what it changed counts.
                        if (Root.TimeService != null)
                        {
                            wrong.Add(method.Name + " made the old clock");
                            typeof(GameRoot).GetProperty("TimeService").SetValue(Root, null);
                        }
                        if (Root.SaveService.CanonicalSession != null) wrong.Add(method.Name + " opened a save with the old service");
                        var now = Everything(folder, old);
                        string changed = Difference(before, now);
                        if (changed != null && !native) wrong.Add(method.Name + " changed " + changed);
                        before = now;
                        if (!native && Live.Status != FineLiveDungeon.State.Paused) wrong.Add(method.Name + " made the dungeon " + Live.Status + " " + Live.Diagnostic);
                        if (Live.Status != status) TestContext.WriteLine(method.Name + ": the dungeon is " + (status = Live.Status) + " " + Live.Diagnostic);
                    }
                Assert.That(string.Join("\n", wrong), Is.Empty);
                TestContext.WriteLine(called + " methods called, " + refused + " of them refused with an exception.");
                Assert.That(called, Is.GreaterThan(250));
                yield return Until(() => Live.Status == FineLiveDungeon.State.Paused || Live.Status == FineLiveDungeon.State.Running, "the dungeon after all that");
                Assert.That(Root.Native.Close(), Is.True, "The dungeon still closes with its last save.");
            }
            finally { foreach (var stream in held) stream.Dispose(); }
            foreach (string path in old) Assert.That(File.ReadAllText(path), Is.EqualTo("old save " + mark + " " + Path.GetFileName(path)));
            foreach (string path in old) File.Delete(path);
        }

        private object Value(ParameterInfo parameter)
        {
            var type = parameter.ParameterType.IsByRef ? parameter.ParameterType.GetElementType() : parameter.ParameterType;
            if (parameter.IsOut) return type.IsValueType ? Activator.CreateInstance(type) : null;
            if (type == typeof(SaveData)) return Root.Save;
            if (type == typeof(bool)) return true;
            if (type == typeof(Func<SaveData, PlayerResearchActionResult>)) return new Func<SaveData, PlayerResearchActionResult>(_ => new PlayerResearchActionResult());
            if (type == typeof(long) || type == typeof(int)) return Convert.ChangeType(1, type);
            if (type == typeof(double)) return 1d;
            if (type.IsEnum) return Enum.GetValues(type).GetValue(0);
            if (type == typeof(string))
            {
                var floor = Root.Save.validatedCanonicalSpatialState.Floors[0];
                string name = parameter.Name.ToLowerInvariant();
                return name.Contains("floor") ? floor.FloorInstanceId : name.Contains("assignment") ? floor.RoomContents.Assignments[0].AssignmentId :
                    name.Contains("category") ? MvpDungeonPlacementIds.MonsterCategoryId : name.Contains("option") ? MvpDungeonPlacementIds.GoblinOptionId :
                    name.Contains("path") ? SavePath : name.Contains("project") ? "ac_100" : "x";
            }
            return type.IsValueType ? Activator.CreateInstance(type) : null;
        }

        // Every file with its time and its content. The files that this test holds are left out, nobody can open them.
        private static Dictionary<string, string> Everything(string folder, string[] held) =>
            Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(path => !held.Contains(path) && !path.EndsWith(".lock", StringComparison.Ordinal) &&
                Path.GetFileName(path).IndexOf(".log", StringComparison.OrdinalIgnoreCase) < 0 && !path.Contains(Path.DirectorySeparatorChar + "Unity" + Path.DirectorySeparatorChar))
                // A file of a save that is just ending may be gone when it is looked at. Then it is not there.
                .Select(path => new FileInfo(path)).Select(file => { try { return (file.FullName, Text: file.LastWriteTimeUtc.Ticks + " " + file.CreationTimeUtc.Ticks + " " + file.Length); }
                    catch (FileNotFoundException) { return (file.FullName, Text: null); } })
                .Where(file => file.Text != null).ToDictionary(file => file.FullName, file => file.Text);

        private static string Difference(Dictionary<string, string> before, Dictionary<string, string> after) =>
            after.Keys.Union(before.Keys).FirstOrDefault(path => !before.TryGetValue(path, out string one) || !after.TryGetValue(path, out string other) || one != other);
    }
}
