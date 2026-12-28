#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
using System;
using System.Collections;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    /// <summary>
    /// Saves one building change after another in its own small dungeon (native_preview.json, started with -crashCheck) until
    /// the program is ended from outside. Before every save it writes down what the dungeon is, what it will be and what that
    /// costs, and at every start what is really there. Tools/Presentation/check_native_crashes.py ends it and compares.
    /// </summary>
    internal sealed class NativePreviewCrashCheck : MonoBehaviour
    {
        internal const string Argument = "-crashCheck";

        [Serializable]
        internal sealed class Entry
        {
            public string Event, Kind, State, Next, Reason, Draft;
            public double Mana, NextMana;
            public long AtMilliseconds;
            public int Rooms, Items, Stored;
        }

        private NativePreviewSettings.CrashCheckSettings settings;
        private GameRoot root;
        private string journal;

        private FineLiveDungeon Live => root.Native.Live;

        internal void Begin(GameRoot owner, NativePreviewSettings.CrashCheckSettings check)
        {
            root = owner; settings = check;
            journal = Path.Combine(Path.GetDirectoryName(root.Native.SavePath), settings.JournalFileName);
            StartCoroutine(Check());
        }

        private IEnumerator Check()
        {
            // Not the same turn after every start.
            changes = File.Exists(journal) ? File.ReadAllLines(journal).Length : 0;
            Write(Now("open"));
            while (Live.Status != FineLiveDungeon.State.Running) yield return null;
            if (Live.Latest.Runtime.validatedCanonicalSpatialState.Floors.Length == 0)
            {
                var first = root.Native.BuildFirstRoom();
                while (!Live.Settled(first)) yield return null;
                Write(Now("first room"));
            }
            else
            {
                // What the player finds in the editor after a crash: the same change must not be offered when it was saved already.
                var editor = root.Native.OpenRoomEditor();
                while (editor.Calculating) { yield return null; editor.Poll(); }
                var draft = Now("draft");
                draft.Draft = editor.Unreadable ? "of another state" : editor.Changes.Count == 0 ? "none" : "usable";
                Write(draft);
                editor.Discard();
            }
            while (true)
            {
                yield return new WaitForSecondsRealtime((float)settings.SecondsBetweenChanges);
                yield return Change();
            }
        }

        // In turn: something into storage, and a room with something new or with what is in storage. When the floor has all its
        // rooms, the things go to free places in the rooms that are there.
        private IEnumerator Change()
        {
            var editor = root.Native.OpenRoomEditor();
            var state = Live.Latest.Runtime.validatedCanonicalSpatialState;
            var floor = state.Floors[0];
            var stored = editor.Placements.FirstOrDefault(item => item.InCustody);
            var items = floor.RoomContents.Assignments;
            string kind = null, refused = null;
            if (stored == null && items.Length > 0 && changes % 3 == 1)
            {
                yield return Try(editor, new FineRoomCustodyIntent { RemovalIdentity = editor.RemovalIdentity,
                    Returns = new[] { items[changes % items.Length].AssignmentId } }, floor.FloorInstanceId);
                kind = "into storage"; refused = tried;
            }
            else
            {
                FineRoomContentIntent Put(string room, FineDraftLocation at)
                {
                    var place = new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = at.X, Y = at.Y };
                    return stored != null ? (FineRoomContentIntent)new FineRoomCustodyIntent { Redeployments = new[] {
                        new FineRoomRedeployment { AssignmentId = stored.AssignmentId, Location = place } } } :
                        new FineRoomContentIntent { Purchases = new[] { new FineRoomPurchase { CategoryId = settings.CategoryId, OptionId = settings.OptionId, Location = place } } };
                }
                string content = stored != null ? "out of storage" : "something new";
                var building = TransactionalDungeonDraft.Replay(Array.Empty<DungeonDraftCommand>(), state, root.SaveService.DungeonDraftContext);
                var plan = editor.PlanRoom(building, new AutomaticRoomRequest { FloorInstanceId = floor.FloorInstanceId, RoomDefinitionId = settings.RoomDefinitionId });
                refused = plan.Reason;
                if (plan.IsValid)
                {
                    editor.Build(plan.Steps);
                    while (editor.Calculating) { yield return null; editor.Poll(); }
                    refused = editor.IsComplete ? null : editor.Obstacle ?? editor.Reason ?? "not complete";
                    if (refused == null) { yield return Try(editor, Put(plan.RoomInstanceId, settings.Places[0]), floor.FloorInstanceId); refused = tried; }
                    kind = "a room, and " + content;
                    if (refused != null) { editor.Discard(); while (editor.Calculating) { yield return null; editor.Poll(); } }
                }
                if (refused != null)
                {
                    kind = content;
                    foreach (var room in floor.Layout.Rooms)
                        foreach (var place in settings.Places)
                        {
                            if (refused == null || editor.Placements.Any(item => item.RoomInstanceId == room.RoomInstanceId && item.Local.X == place.X && item.Local.Y == place.Y)) continue;
                            yield return Try(editor, Put(room.RoomInstanceId, place), floor.FloorInstanceId);
                            refused = tried;
                        }
                }
            }
            if (refused != null)
            {
                // The next dungeon has to be a new one.
                editor.Discard();
                var full = Now("full"); full.Reason = refused;
                Write(full);
                while (true) yield return null;
            }
            while (editor.Calculating) { yield return null; editor.Poll(); }

            var entry = Now("asked");
            entry.Kind = kind; entry.NextMana = editor.ManaAfterDraft;
            entry.Next = Describe(editor.Spatial, editor.Placements);
            Write(entry);
            var action = editor.Save(new GateEvaluationInput(RestrictedActionType.Purchase, root.IsOnline, root.VerificationPending));
            while (!Live.Settled(action)) yield return null;
            var done = Now(action.State == FineLiveDungeon.ActionState.Done ? "done" : "refused");
            done.Reason = action.Reason;
            Write(done);
            changes++;
            if (action.State != FineLiveDungeon.ActionState.Done) { editor.ResumeAfterFailure(); editor.Discard(); }
        }

        private string tried; // Why the last content change does not work, or null when it is in the draft.
        private int changes;

        private IEnumerator Try(FineRoomEditor editor, FineRoomContentIntent content, string floor)
        {
            content.FloorInstanceId = floor; content.PriceIdentity = editor.PriceIdentity;
            bool asked = editor.Preview(content);
            while (editor.Calculating) { yield return null; editor.Poll(); }
            tried = asked && editor.Accept() ? null : editor.Reason ?? "not accepted";
            if (tried != null) editor.Forget();
        }

        private Entry Now(string what)
        {
            var latest = Live.Latest;
            var spatial = latest.Runtime.validatedCanonicalSpatialState;
            return new Entry { Event = what, State = Describe(spatial, latest.Placements), Mana = latest.Runtime.structureRuntime.ManaReserve,
                AtMilliseconds = latest.At.Milliseconds, Rooms = spatial.Floors.Sum(floor => floor.Layout.Rooms.Length),
                Items = spatial.Floors.Sum(floor => floor.RoomContents.Assignments.Length), Stored = spatial.LifecycleAndOwnership.ReturnedContents.Length };
        }

        // Every room, every hallway and every thing with its place, or in storage.
        private static string Describe(DetachedCanonicalSpatialSaveState spatial, System.Collections.Generic.IReadOnlyList<FineNativeRoomContent.Placement> placements)
        {
            var rooms = spatial.Floors.SelectMany(floor => floor.Layout.Rooms).Select(room =>
                "room " + room.RoomInstanceId + " " + room.RoomDefinitionId + " " + room.Anchor.X + "," + room.Anchor.Y + " " + room.Orientation);
            var halls = spatial.Floors.SelectMany(floor => floor.Layout.Edges).Select(edge => "hallway " + edge.EdgeId + " " + edge.SourceNodeId + " " +
                edge.DestinationNodeId + " " + string.Join(" ", edge.CorridorTiles.Select(tile => tile.X + "," + tile.Y)));
            var items = spatial.Floors.SelectMany(floor => floor.RoomContents.Assignments).Select(item => "item " + item.AssignmentId + " " + item.OptionId + " " + item.RoomInstanceId);
            var stored = spatial.LifecycleAndOwnership.ReturnedContents.Select(item => "stored " + item.AssignmentId + " " + item.OptionId);
            var places = (placements ?? Array.Empty<FineNativeRoomContent.Placement>()).Select(item => "place " + item.AssignmentId + " " +
                (item.InCustody ? "storage" : item.RoomInstanceId + item.EdgeId + " " + item.Local.X + "," + item.Local.Y + " " + item.Orientation));
            return string.Join("|", rooms.Concat(halls).Concat(items).Concat(stored).Concat(places).OrderBy(line => line, StringComparer.Ordinal));
        }

        // Every line is on its way to the disk before the program goes on. Ending the program does not take it back.
        // A line that was cut off by the end of the program stays alone.
        private void Write(Entry entry) => File.AppendAllText(journal, (entry.Event == "open" ? "\n" : "") + JsonUtility.ToJson(entry) + "\n");
    }
}
#endif
