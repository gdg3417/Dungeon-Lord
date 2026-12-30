using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>
    /// The running native dungeon and its timed saves (design 2026-12-22, section 3). Only the native preview creates one.
    ///
    /// The dungeon thread owns the running dungeon and is the only code that changes a saved value; every change from
    /// elsewhere reaches it as an action. The saver thread builds and writes one save at a time from a complete copy.
    /// The main thread reads finished pictures, asks for actions, and calls <see cref="Watch"/> on every frame.
    /// </summary>
    internal sealed class FineLiveDungeon : IDisposable
    {
        internal enum State { Running, Paused, Stopped, Closed }
        internal enum StopReason { None, SavesFail, SaveUnknown, EventFailed, ThreadFailed }
        internal enum ActionState { Waiting, Done, Refused, NotSaved, Unknown }

        // A finished view of the dungeon. Nothing in it changes after it is published.
        internal sealed class Picture
        {
            internal FineOuterTime At;
            internal IReadOnlyDictionary<string, FineDetachedForeground.FloorObservation> OccupiedFloors;
            // Where the monsters of empty floors are that still walk back to their posts.
            internal IReadOnlyDictionary<string, FineCell[]> Walking;
            internal int FinishedRuns;
            // The latest blows and trap effects, oldest first. Only the map shows them.
            internal IReadOnlyList<FineDetachedForeground.Sight> Sights;
            // Refreshed less often than the floors: the values panels show, and what a draft is tied to.
            internal SaveData Runtime;
            internal string Layout;
            internal IReadOnlyList<FineNativeRoomContent.Placement> Placements;
            internal StructuralInvestmentRecord[] Investment;
            internal IReadOnlyDictionary<string, IReadOnlyList<FineCell>> Footprints;
            // The latest absence that the player is told about. A new one is a new object.
            internal AwayReport Away;
            // Why nobody comes, as a key of the string table. Null while visitors are on their way.
            internal string NoVisitors;
            // Every bit of mana is kept for healing, so nothing can be bought.
            internal bool NoFreeMana;
            // Monsters that a party can still meet. Until then they keep their level and their class.
            internal HashSet<string> StillMet;
            // What adventurers say, and who is expected because of it. A new one is a new object.
            internal FineDetachedForeground.ToldDungeon Told;
        }

        internal sealed class AwayReport
        {
            internal long Seconds;
            // The PC clock showed an earlier time than before, so nothing could be credited.
            internal bool ClockMovedBack;
            // From this moment on the PC clock counts again. Only after `ClockMovedBack`.
            internal UnixTimePoint CountsFrom;
            internal FineDetachedForeground.Absence Changes;
        }

        internal sealed class PlayerAction
        {
            internal readonly FineNativeBootstrap.PlayerActionKind Kind;
            internal readonly byte[] Journal;
            internal readonly FileDungeonDraftStore Draft;
            // A start or a claim of research: the rules that change the dungeon, and what they answered.
            internal Func<SaveData, PlayerResearchActionResult> Research;
            internal PlayerResearchActionResult ResearchResult { get; private set; }
            private int state, shown;

            internal PlayerResearchActionResult StageResearch(SaveData runtime) => ResearchResult = Research(runtime);

            internal PlayerAction(FineNativeBootstrap.PlayerActionKind kind, byte[] journal, FileDungeonDraftStore draft)
            { Kind = kind; Journal = journal; Draft = draft; }

            internal ActionState State => (ActionState)Volatile.Read(ref state);
            /// <summary>The latest picture contains this finished action. It follows Done by a moment.</summary>
            internal bool Shown => Volatile.Read(ref shown) != 0;
            /// <summary>The stable reason of a refusal. Null unless the action was refused.</summary>
            internal string Reason { get; private set; }
            /// <summary>What the player is shown while the action has no refusal reason of its own.</summary>
            internal string MessageKey => State switch
            {
                ActionState.Waiting => "ui.living.save_pending",
                ActionState.NotSaved => "ui.living.save_not_done",
                ActionState.Unknown => "ui.living.save_unknown",
                _ => null
            };

            // Diagnostics: the dungeon time and the preceding save the action was applied at, and the waiting time.
            internal long AppliedAt { get; set; } = -1;
            internal string AppliedAfter { get; set; }
            internal double RequestedAt { get; set; }
            internal double AnsweredAt { get; private set; }

            internal void Answer(ActionState value, double now, string reason = null)
            { Reason = reason; AnsweredAt = now; Volatile.Write(ref state, (int)value); }
            internal void Show() => Volatile.Write(ref shown, 1);
        }

        internal sealed class PreviewRequest
        {
            internal readonly DungeonDraftCommand[] Changes;
            private int done;

            internal PreviewRequest(DungeonDraftCommand[] changes) { Changes = changes; }
            internal bool Done => Volatile.Read(ref done) != 0;
            /// <summary>The dungeon after the last change, and what each change costs.</summary>
            internal FineNativeRoomContent.Effect Effect { get; private set; }
            internal Economy.StructuralEconomyPreview[] Quotes { get; private set; }
            internal string Reason { get; private set; }
            /// <summary>What still keeps the draft from being saved, although it could be calculated.</summary>
            internal string Obstacle { get; private set; }

            internal void Answer(FineNativeRoomContent.Effect[] effects, string reason, string obstacle = null)
            {
                Obstacle = obstacle;
                Effect = effects?[effects.Length - 1]; Quotes = effects?.Select(effect => effect.Quote).ToArray();
                Reason = reason; Volatile.Write(ref done, 1);
            }
        }

        /// <summary>What another action would do now. The rules of the action itself answer, on a copy that is thrown away.</summary>
        internal sealed class TrialRequest
        {
            internal readonly FineNativeBootstrap.PlayerActionKind Kind;
            internal readonly byte[] Journal;
            private int done;

            internal TrialRequest(FineNativeBootstrap.PlayerActionKind kind, byte[] journal) { Kind = kind; Journal = journal; }
            internal bool Done => Volatile.Read(ref done) != 0;
            internal double Cost { get; private set; }
            /// <summary>Null when the action is possible.</summary>
            internal string Reason { get; private set; }

            internal void Answer(double cost, string reason) { Cost = cost; Reason = reason; Volatile.Write(ref done, 1); }
        }

        private sealed class SaveJob
        {
            internal FineNativeBootstrap.RunningDungeon Copy;
            internal FineAcceptedInputReceipt Previous;
            internal UnixTimePoint Wall;
            internal double CopiedAt;
            internal bool Automatic, SettleOnly;
            // Under the gate: a save may be cancelled only until it starts to write.
            internal bool Cancel, Writing, Finished;
            // Until the saver answers, nothing is known about the result.
            internal TimedSaveOutcome Outcome = TimedSaveOutcome.Unknown;
            internal FineNativeBootstrap.SavedDungeon Saved;
            internal string Diagnostic;
            internal SaveTiming Timing;
        }

        /// <summary>How long one save took, and which file step waited the longest. Diagnostics.</summary>
        internal sealed class SaveTiming
        {
            internal double Milliseconds;
            internal WindowsSpatialMigrationFileSystem.FileStep Slowest;
            public override string ToString() => Math.Round(Milliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " ms" + (Slowest == null ? string.Empty : ", longest file step: " + Slowest);
        }

        private sealed class SaveCancelledException : Exception { }

        private readonly SaveSpatialMigrationLimitsProfile limits;
        private readonly TimedSaveSettings settings;
        private readonly SimulationClock clock;
        private readonly ExactCompleteSaveAtomicPersistence.TimedSaveWriter writer;
        private readonly Thread dungeonThread, saverThread;
        private readonly FineStoreSession store;
        private readonly WindowsSpatialMigrationFileSystem windows; // Only for the timing. Null with another file system.

        // Shared. The lists and flags are used only under the gate; the rest is volatile or interlocked.
        private readonly object gate = new object();
        private readonly List<PlayerAction> actions = new List<PlayerAction>();
        private readonly List<PreviewRequest> previews = new List<PreviewRequest>();
        private readonly List<TrialRequest> trials = new List<TrialRequest>();
        private SaveJob job;
        private double closeUntil;
        private bool closing, quitting, pauseWanted, flushWanted, flushed, retryWanted;
        private volatile Picture picture;
        private int state = (int)State.Running, stop = (int)StopReason.None;
        private long playedThrough, savedThrough; // Dungeon milliseconds: the present, and the last completed save.
        private int dungeonBeats, saverBeats;
        private double savingSince = -1; // Since when the saver works on one save, or below zero.
        private double deletingSince = -1; // Since when the dungeon thread deletes the draft of a saved action, or below zero.
        private int writing; // The saver waits for the drive.
        private volatile SaveTiming lastSave, slowSave;

        // Owned by the main thread: what it has seen of the two threads.
        private double lastWatch, dungeonSilent, saverSilent;
        private int seenDungeonBeats, seenSaverBeats;

        // Owned by the dungeon thread.
        private FineNativeBootstrap.RunningDungeon running;
        private FineAcceptedInputReceipt head;
        private UnixTimePoint wall;
        // Since when nobody plays, or null while the dungeon plays. Every save made meanwhile carries this time, so the
        // absence stays open until it is settled, and a crash before the next save settles it at the next start.
        private UnixTimePoint awayFrom;
        private AwayReport away;
        private bool clockReported;
        private double owed, nextSave, nextPanels;
        private bool panelsStale, layoutChanged = true;
        private FineNativeBootstrap.RunningDungeon unknownCopy;
        private List<PlayerAction> unknownActions;
        private readonly List<PlayerAction> unshown = new List<PlayerAction>(); // Done, and not in a picture yet.

        internal FineLiveDungeon(string path, IFineStoreFileSystem files, FineStoreSession store, DetachedCurrentTargetValidationContext context,
            SaveSpatialMigrationLimitsProfile limits, TimedSaveSettings settings, SimulationClock clock,
            FineNativeBootstrap.RunningDungeon dungeon, FineAcceptedInputReceipt receipt, FineSavePublicationBinding binding,
            IReadOnlyCollection<string> records, DetachedCompleteSaveValidationResult validated)
        {
            this.limits = limits ?? throw new ArgumentNullException(nameof(limits));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            running = dungeon ?? throw new InvalidOperationException(FineNativeBootstrap.RootUnsupported);
            this.store = store;
            windows = files as WindowsSpatialMigrationFileSystem;
            writer = new ExactCompleteSaveAtomicPersistence.TimedSaveWriter(path, files, store, context.FineRootLimits.Store,
                context.Limits.Serialized, receipt, binding, records);
            head = receipt;
            wall = receipt.Wall;
            awayFrom = wall;
            try
            {
                // Finish time an older save still owes. Then the time since that save was made.
                running.Advance(running.Core.AcceptedThrough.Milliseconds, () => validated);
                ComeBack();
                var ready = running.Copy();
                ready.StartVisitors(() => validated);
                running = ready;
            }
            catch (Exception error)
            {
                // An event of the game that fails must not lock the player out of the save. The dungeon opens stopped, as if
                // the event had failed in play: Retry works, and the save can be reset or replaced by the copy.
                Stop(StopReason.EventFailed, error.ToString());
            }
            double now = Now();
            lastWatch = now;
            playedThrough = running.PlayedThrough;
            savedThrough = receipt.Closed;
            nextSave = now + Interval();
            Publish(now, true);
            dungeonThread = new Thread(() => Occupy(DungeonLoop)) { IsBackground = true, Name = "Native dungeon" };
            saverThread = new Thread(() => Occupy(SaverLoop)) { IsBackground = true, Name = "Native dungeon saver" };
        }

        /// <summary>Starts play. Called once, after the lease that made this dungeon has ended.</summary>
        internal void Start()
        {
            // The threads end before the engine shuts down. Close saves first; this is the last resort without it.
            UnityEngine.Application.quitting += Dispose;
#if UNITY_EDITOR
            // Leaving play mode or reloading scripts in the Editor does not end the process.
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
            UnityEditor.EditorApplication.quitting += Dispose;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Dispose;
#endif
            store.Occupy(2);
            StartThread(saverThread);
            StartThread(dungeonThread);
        }

        private void StartThread(Thread thread)
        {
            try { thread.Start(); }
            catch
            {
                // Neither this thread nor, for the first one, the second will run.
                store.Vacate();
                if (thread == saverThread) store.Vacate();
                Dispose();
                throw;
            }
        }

        // Until its last line, the thread counts as using the save: nobody else opens it and its lock stays held.
        private void Occupy(ThreadStart loop)
        {
            try { loop(); }
            finally { store.Vacate(); }
        }

        // ---- Main thread ---------------------------------------------------------------------------------

        internal Picture Latest => picture;
        internal StopReason Stopped => (StopReason)Volatile.Read(ref stop);
        internal State Status
        {
            get
            {
                var current = (State)Volatile.Read(ref state);
                return current != State.Closed && Stopped != StopReason.None ? State.Stopped : current;
            }
        }
        internal string StopMessageKey => Stopped switch
        {
            StopReason.None => null,
            StopReason.SavesFail => "ui.living.save_stopped",
            StopReason.SaveUnknown => "ui.living.save_unknown",
            _ => "ui.living.play_stopped"
        };
        internal string Diagnostic { get; private set; }
        internal int AutomaticSaves { get; private set; }
        internal int CancelledSaves { get; private set; }
        /// <summary>The last save, and the last one that took so long that the player was told.</summary>
        internal SaveTiming LastSave => lastSave;
        internal SaveTiming SlowSave => slowSave;

        /// <summary>A save has been under way for so long that the player is told. Windows can hold every write for some
        /// seconds, for example while it makes a restore point.</summary>
        internal bool SavesSlowly
        {
            get
            {
                if (Status == State.Closed) return false;
                double now = Now();
                bool Slow(double since) => since >= 0 && (now - since) * 1000 > settings.SlowSaveMilliseconds;
                return Slow(Volatile.Read(ref savingSince)) || Slow(Volatile.Read(ref deletingSince));
            }
        }

        /// <summary>Called on every frame. The limit on unsaved play and the health of both threads are judged here, so
        /// that a failed or hung thread cannot leave the game playing without saving.</summary>
        internal void Watch()
        {
            double now = Now();
            // When the whole game stood still, for example while the PC slept, the threads could not answer either. One
            // gap between two frames therefore counts as at most a part of the limit.
            double seen = Math.Min(Math.Max(0, now - lastWatch), settings.ThreadStallSeconds / 4.0);
            lastWatch = now;
            if (Status != State.Running) { dungeonSilent = saverSilent = 0; return; }
            // Whether a thread waits for the drive is read before its signs of life. A thread gives one before it says that the
            // waiting is over, so the time it waited is never held against it.
            bool writes = Volatile.Read(ref writing) != 0, deletes = Volatile.Read(ref deletingSince) >= 0;
            int beats = Volatile.Read(ref dungeonBeats);
            dungeonSilent = beats == seenDungeonBeats ? dungeonSilent + seen : 0;
            seenDungeonBeats = beats;
            beats = Volatile.Read(ref saverBeats);
            saverSilent = beats == seenSaverBeats ? saverSilent + seen : 0;
            seenSaverBeats = beats;
            // A drive that answers late is no failed thread: the save still ends well. Only the limit on unsaved play counts then.
            // A failed thread would cost the player the change that is being saved.
            int Limit(bool drive) => drive ? Math.Max(settings.ThreadStallSeconds, settings.MaximumUnsavedSeconds) : settings.ThreadStallSeconds;
            if (!dungeonThread.IsAlive || !saverThread.IsAlive || dungeonSilent > Limit(deletes) || saverSilent > Limit(writes))
                Stop(StopReason.ThreadFailed, "A background thread ended or stopped responding.");
            else if (Interlocked.Read(ref playedThrough) - Interlocked.Read(ref savedThrough) > settings.MaximumUnsavedSeconds * 1000L)
                Stop(StopReason.SavesFail, null);
        }

        /// <summary>Asks for a player action. It goes ahead of an automatic save, and its state becomes Done only after
        /// the save that contains it is on disk. An action that buys something needs the purchase permission.</summary>
        internal PlayerAction Request(FineNativeBootstrap.PlayerActionKind kind, byte[] journal = null, FileDungeonDraftStore draft = null,
            GateEvaluationInput? permission = null, Func<SaveData, PlayerResearchActionResult> research = null)
        {
            var action = new PlayerAction(kind, (byte[])journal?.Clone(), draft) { RequestedAt = Now(), Research = research };
            string refusal = DetachedCanonicalWriteAuthority.FineActionRefusal(kind, journal, permission);
            if (refusal != null) { action.Answer(ActionState.Refused, Now(), refusal); return action; }
            lock (gate)
            {
                if (closing || Stopped != StopReason.None) action.Answer(ActionState.Refused, Now(), FineLiveReason.Stopped);
                else { actions.Add(action); Monitor.PulseAll(gate); }
            }
            return action;
        }

        /// <summary>Nobody has to wait for this action any longer: it was refused, it was not saved, or it is saved and
        /// shown. A dungeon that stopped with an action unanswered settles it with Retry, so that one is still open.</summary>
        internal bool Settled(PlayerAction action) => action.State switch
        {
            ActionState.Refused => true,
            ActionState.NotSaved => true,
            // The save is on disk. A dungeon that no longer runs may never publish another picture.
            ActionState.Done => action.Shown || Status == State.Stopped || Status == State.Closed,
            _ => Status == State.Closed
        };

        /// <summary>What these room changes would do now, one after another. Nothing is changed or saved.</summary>
        internal PreviewRequest Preview(params FineRoomContentIntent[] changes) =>
            Preview(changes?.Select((change, index) => change.Command(index + 1L)).ToArray());

        /// <summary>The same for a whole draft, building included.</summary>
        internal PreviewRequest Preview(DungeonDraftCommand[] changes)
        {
            if (changes == null || changes.Length == 0) throw new ArgumentException(TransactionalDungeonDraft.InvalidReason);
            var request = new PreviewRequest(changes.Select(change => change.Copy()).ToArray());
            lock (gate)
            {
                if (closing) request.Answer(null, FineLiveReason.Stopped);
                else { previews.Add(request); Monitor.PulseAll(gate); }
            }
            return request;
        }

        /// <summary>Whether an action is possible now, and what it costs. Nothing is changed or saved.</summary>
        internal TrialRequest Try(FineNativeBootstrap.PlayerActionKind kind, byte[] journal = null)
        {
            var request = new TrialRequest(kind, (byte[])journal?.Clone());
            lock (gate)
            {
                if (closing) request.Answer(0, FineLiveReason.Stopped);
                else { trials.Add(request); Monitor.PulseAll(gate); }
            }
            return request;
        }

        /// <summary>Stops play and saves now. Waits for the save, up to the configured limit. True when everything is
        /// saved. Once the game is closing, the last save is under way or has ended, so this changes nothing.</summary>
        internal bool Pause() => Flush(settings.PauseWaitSeconds, false);

        internal void Resume()
        {
            lock (gate) { if (quitting) return; pauseWanted = false; Monitor.PulseAll(gate); }
        }

        /// <summary>Tries again after play has stopped. An unknown save is settled first.</summary>
        internal void Retry()
        {
            lock (gate) { retryWanted = true; Monitor.PulseAll(gate); }
        }

        /// <summary>Stops play and starts the last save without waiting for it, so that the screen can say what is going on.
        /// <see cref="Close"/> follows when <see cref="CloseFinished"/> says so.</summary>
        internal void BeginClose()
        {
            lock (gate)
            {
                if (closing || quitting) return;
                pauseWanted = flushWanted = quitting = true;
                flushed = false;
                closeUntil = Now() + settings.QuitWaitSeconds;
                Monitor.PulseAll(gate);
            }
        }

        /// <summary>Everything is saved since <see cref="BeginClose"/>. It can also become true after the waiting has ended.</summary>
        internal bool ClosedSaved { get { lock (gate) return quitting && flushed; } }

        /// <summary>Whether trying the last save once more makes sense.</summary>
        internal bool CanCloseAgain => dungeonThread.IsAlive && saverThread.IsAlive && Stopped != StopReason.ThreadFailed;

        /// <summary>The time played since the last completed save, in seconds.</summary>
        internal double UnsavedSeconds => Math.Max(0, Interlocked.Read(ref playedThrough) - Interlocked.Read(ref savedThrough)) / 1000d;

        /// <summary>The player wants the last save tried once more, or waited for longer when it is still under way.</summary>
        internal void CloseAgain()
        {
            lock (gate)
            {
                if (closing || !quitting || flushed) return;
                flushWanted = true;
                closeUntil = Now() + settings.QuitWaitSeconds;
                Monitor.PulseAll(gate);
            }
        }

        /// <summary>The last save has ended, or waiting for it longer makes no sense.</summary>
        internal bool CloseFinished
        {
            get
            {
                lock (gate) return closing || !flushWanted || Now() >= closeUntil || !dungeonThread.IsAlive || !saverThread.IsAlive ||
                    Stopped == StopReason.ThreadFailed;
            }
        }

        /// <summary>Saves now and ends both threads. A dungeon that had stopped finishes a save that is still open and tries
        /// once more. After <see cref="BeginClose"/> it only waits for what is left of that time. True when everything is saved.</summary>
        internal bool Close()
        {
            bool saved = Flush(settings.QuitWaitSeconds, true);
            Dispose();
            return saved;
        }

        public void Dispose()
        {
            UnityEngine.Application.quitting -= Dispose;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            UnityEditor.EditorApplication.quitting -= Dispose;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
#endif
            lock (gate) { closing = true; Monitor.PulseAll(gate); }
            Volatile.Write(ref state, (int)State.Closed);
            // Both are background threads, so a stuck save cannot keep the process alive.
            if (dungeonThread.IsAlive) dungeonThread.Join(settings.ThreadEndWaitMilliseconds);
            if (saverThread.IsAlive) saverThread.Join(settings.ThreadEndWaitMilliseconds);
        }

#if UNITY_EDITOR
        private void OnPlayModeChanged(UnityEditor.PlayModeStateChange change)
        { if (change == UnityEditor.PlayModeStateChange.ExitingPlayMode) Dispose(); }
#endif

        private bool Flush(int seconds, bool quit)
        {
            lock (gate)
            {
                if (closing) return false;
                if (quitting && !quit) return flushed;
                double until = closeUntil;
                if (!quit || !quitting) // Otherwise BeginClose has asked, and nothing has moved since.
                {
                    pauseWanted = flushWanted = true;
                    quitting = quit;
                    flushed = false;
                    Monitor.PulseAll(gate);
                    until = Now() + seconds;
                }
                while (flushWanted && Now() < until && dungeonThread.IsAlive && saverThread.IsAlive &&
                    (Stopped == StopReason.None || quit && Stopped != StopReason.ThreadFailed)) Monitor.Wait(gate, 20);
                return flushed;
            }
        }

        // ---- Dungeon thread ------------------------------------------------------------------------------

        private void DungeonLoop()
        {
            ForegroundQualificationMetrics.SuppressedOnThisThread = true;
            double last = Now();
            try
            {
                while (true)
                {
                    List<PlayerAction> batch = null;
                    List<PreviewRequest> asked = null;
                    List<TrialRequest> tried = null;
                    try
                    {
                        Interlocked.Increment(ref dungeonBeats);
                        bool pause, flush, retry, quit;
                        lock (gate)
                        {
                            if (closing) break;
                            if (actions.Count > 0) { batch = new List<PlayerAction>(actions); actions.Clear(); }
                            if (previews.Count > 0) { asked = new List<PreviewRequest>(previews); previews.Clear(); }
                            if (trials.Count > 0) { tried = new List<TrialRequest>(trials); trials.Clear(); }
                            pause = pauseWanted; flush = flushWanted; retry = retryWanted; retryWanted = false;
                            quit = flush && quitting;
                        }
                        double now = Now();
                        if (pause && awayFrom == null) awayFrom = NextWall();
                        CollectAutomaticSave();
                        if ((retry || quit) && Stopped != StopReason.None)
                        {
                            // Whoever asked before play stopped gets an answer first. What they saw may change now.
                            batch?.ForEach(Refuse);
                            asked?.ForEach(request => request.Answer(null, FineLiveReason.Stopped));
                            tried?.ForEach(request => request.Answer(0, FineLiveReason.Stopped));
                            try { TryAgain(); }
                            finally { if (quit) Flushed(Stopped == StopReason.None); }
                            last = Now();
                            continue;
                        }
                        // The player is back. What they ask for now is answered by the dungeon as it is after the absence.
                        if (!pause && awayFrom != null && Stopped == StopReason.None)
                        {
                            ComeBack();
                            Publish(now, true);
                        }
                        asked?.ForEach(Answer);
                        tried?.ForEach(Answer);
                        if (Stopped != StopReason.None)
                        {
                            batch?.ForEach(Refuse);
                            last = now;
                            // Nobody waits for a pause of a dungeon that has stopped. Only closing it tries once more.
                            lock (gate) if (flushWanted && !quitting) { flushed = flushWanted = false; Monitor.PulseAll(gate); }
                            Rest(20);
                            continue;
                        }
                        if (batch != null) { Act(batch); continue; } // Time passes meanwhile, up to the allowed lag.
                        if (flush) { SaveAndPause(); last = Now(); continue; }
                        if (pause) { last = now; Rest(20); continue; }
                        if (Status == State.Paused)
                        {
                            Interlocked.CompareExchange(ref state, (int)State.Running, (int)State.Paused);
                            last = now; owed = 0; nextSave = now + Interval();
                        }

                        // Time beyond the allowed lag is dropped: it is neither played now nor credited later.
                        owed = Math.Min(owed + Math.Max(0, now - last) * 1000, settings.MaximumLagMilliseconds);
                        last = now;
                        long step = Math.Min((long)owed, settings.StepMilliseconds);
                        if (step > 0)
                        {
                            owed -= step;
                            int events;
                            try { events = running.Advance(checked(running.Core.AcceptedThrough.Milliseconds + step), ValidateNow); }
                            catch (Exception error)
                            {
                                // The failed event changed nothing. What happened before it is kept, and is saved now.
                                Stop(StopReason.EventFailed, error.ToString());
                                Publish(now, true);
                                StartAutomaticSave(now);
                                continue;
                            }
                            Interlocked.Exchange(ref playedThrough, running.PlayedThrough);
                            panelsStale |= events > 0;
                            if (events > 0 || panelsStale && now >= nextPanels) Publish(now, panelsStale && now >= nextPanels);
                        }
                        if (now >= nextSave) StartAutomaticSave(now);
                        if (owed < settings.StepMilliseconds) Rest(Math.Max(1, (int)(settings.StepMilliseconds - owed)));
                    }
                    catch (Exception error)
                    {
                        // Something no rule expects. Play stops, everyone who waits gets an answer, and Retry still works.
                        Stop(StopReason.EventFailed, error.ToString());
                        Abandon(batch, asked);
                        tried?.ForEach(request => { if (!request.Done) request.Answer(0, FineLiveReason.Stopped); });
                        panelsStale = true;
                        Rest(20);
                    }
                }
            }
            catch (Exception error) { Stop(StopReason.ThreadFailed, error.ToString()); }
            finally
            {
                lock (gate)
                {
                    actions.ForEach(Refuse); actions.Clear();
                    previews.ForEach(request => request.Answer(null, FineLiveReason.Stopped)); previews.Clear();
                    trials.ForEach(request => request.Answer(0, FineLiveReason.Stopped)); trials.Clear();
                }
            }
        }

        private void Refuse(PlayerAction action) => action.Answer(ActionState.Refused, Now(), FineLiveReason.Stopped);

        // After an unexpected error. An action whose save was tried has its answer already, so nothing of the others is saved.
        private static void Abandon(List<PlayerAction> batch, List<PreviewRequest> asked)
        {
            if (batch != null)
                foreach (var action in batch) if (action.State == ActionState.Waiting) action.Answer(ActionState.NotSaved, action.RequestedAt);
            if (asked != null)
                foreach (var request in asked) if (!request.Done) request.Answer(null, FineLiveReason.Stopped);
        }

        private void Rest(int milliseconds)
        {
            lock (gate)
                if (!closing && actions.Count == 0 && previews.Count == 0 && trials.Count == 0 && !retryWanted && !flushWanted) Monitor.Wait(gate, milliseconds);
        }

        private DetachedCompleteSaveValidationResult ValidateNow() => Validate(running);

        private DetachedCompleteSaveValidationResult Validate(FineNativeBootstrap.RunningDungeon dungeon) =>
            dungeon.BuildSave(head, NextWall(), limits, () => { }).Validated;

        private void Answer(PreviewRequest request)
        {
            try { var effects = running.PreviewDraft(request.Changes, out string obstacle); request.Answer(effects, null, obstacle); }
            catch (Exception error) when (IsRefusal(error)) { request.Answer(null, error.Message); }
        }

        private void Answer(TrialRequest request)
        {
            try
            {
                var trial = running.Copy();
                double Mana() => trial.Core.CaptureNativeRuntime().structureRuntime.ManaReserve;
                double before = Mana();
                trial.Apply(request.Kind, request.Journal, () => Validate(running));
                request.Answer(before - Mana(), null);
            }
            catch (Exception error) when (IsRefusal(error))
            { request.Answer(error.Data[FineNativeBootstrap.CostKey] as double? ?? 0, error.Message); }
        }

        private static bool IsRefusal(Exception error) => error is InvalidDataException || error is InvalidOperationException ||
            error is ArgumentException || error is OverflowException || error is FormatException;

        // Applies every waiting action to one copy and saves it. An action that the rules refuse is refused alone. The
        // dungeon continues from the copy only when its save is on disk.
        private void Act(List<PlayerAction> batch)
        {
            int cancelled = CancelledSaves;
            FinishAutomaticSave(cancel: true);
            if (Stopped != StopReason.None) { batch.ForEach(Refuse); return; }
            var next = running;
            var applied = new List<PlayerAction>();
            foreach (var action in batch)
            {
                var before = next;
                var trial = before.Copy();
                try
                {
                    trial.Apply(action.Kind, action.Journal, () => Validate(before), action.Research == null ? null : action.StageResearch);
                    action.AppliedAt = trial.PlayedThrough;
                    action.AppliedAfter = head.Candidate;
                    next = trial;
                    applied.Add(action);
                }
                catch (Exception error) when (IsRefusal(error)) { action.Answer(ActionState.Refused, Now(), error.Message); }
            }
            if (applied.Count == 0)
            {
                // Nothing replaces the automatic save that made way for these actions, so it starts again.
                if (CancelledSaves != cancelled) StartAutomaticSave(Now());
                return;
            }
            var saved = SaveWithRetries(next);
            if (saved.Outcome == TimedSaveOutcome.Done) { Adopt(next, saved.Saved.Validated, applied); return; }
            if (saved.Outcome == TimedSaveOutcome.Unknown) { unknownCopy = next; unknownActions = applied; }
            Answer(applied, saved.Outcome == TimedSaveOutcome.Unknown ? ActionState.Unknown : ActionState.NotSaved);
        }

        private void Adopt(FineNativeBootstrap.RunningDungeon next, DetachedCompleteSaveValidationResult validated, List<PlayerAction> applied)
        {
            // The save is on disk, so the actions are done, whatever happens after this line. The picture follows.
            running = next;
            Answer(applied, ActionState.Done);
            unshown.AddRange(applied);
            layoutChanged = true;
            running.StartVisitors(() => validated ?? ValidateNow());
            // The draft of a finished action is no longer needed. If it cannot be deleted now, its baseline no longer
            // matches the layout, so it can only be discarded.
            Volatile.Write(ref deletingSince, Now());
            try
            {
                foreach (var action in applied) action.Draft?.Delete(action.Journal);
            }
            finally
            {
                Interlocked.Increment(ref dungeonBeats);
                Volatile.Write(ref deletingSince, -1d);
            }
            Publish(Now(), true);
        }

        private void Answer(List<PlayerAction> applied, ActionState result)
        {
            // The time is a diagnostic. An answer never depends on being able to read it.
            double now = 0;
            try { now = Now(); }
            catch (Exception) { }
            foreach (var action in applied) action.Answer(result, now);
        }

        // The time since `awayFrom` passes for mana and research, on a copy that is adopted when all of it worked. The next
        // save holds the result together with its own wall time, so nothing is credited twice and nothing is lost.
        private void ComeBack()
        {
            var since = Later(awayFrom, wall);
            var now = ReadClock();
            long elapsed = now == null || now.CompareTo(since) < 0 ? 0 : now.Elapsed100nsSince(since);
            bool back = now != null && since.CompareTo(now.Add100ns(clock.ClockSkewThresholdSeconds * UnixTimePoint.UnitsPerSecond)) > 0;
            var next = running.Copy();
            // An event that failed before may have left a part of a moment to finish.
            next.Advance(next.Core.AcceptedThrough.Milliseconds, () => Validate(next));
            var changes = next.Core.SettleAbsence(elapsed);
            running = next;
            if (elapsed > 0) wall = now;
            awayFrom = null;
            // A wrong clock is reported once, not at every change of the window.
            bool tell = back && !clockReported;
            clockReported |= back;
            if (tell || elapsed >= settings.AwayMessageSeconds * UnixTimePoint.UnitsPerSecond)
                away = new AwayReport { Seconds = elapsed / UnixTimePoint.UnitsPerSecond, ClockMovedBack = back,
                    CountsFrom = back ? since : null, Changes = changes };
        }

        private void Flushed(bool saved)
        {
            lock (gate) { flushed = saved; flushWanted = false; Monitor.PulseAll(gate); }
        }

        // Pause and quit: play stops, and everything up to now is saved.
        private void SaveAndPause()
        {
            bool saved = false;
            try
            {
                FinishAutomaticSave(cancel: true);
                saved = Stopped == StopReason.None && SaveWithRetries(running).Outcome == TimedSaveOutcome.Done;
            }
            finally
            {
                Interlocked.CompareExchange(ref state, (int)State.Paused, (int)State.Running); // A closed dungeon stays closed.
                // When the game ends and the dungeon stopped only now, the loop tries once more.
                bool again;
                lock (gate) again = quitting && !saved && Stopped != StopReason.None;
                if (!again) Flushed(saved);
            }
        }

        // The player's Retry. What is on disk is settled first, whatever stopped play: a save can also end unknown after
        // something else had stopped it. Then the dungeon is saved, and play continues only when that works. After a
        // failed event play simply continues, and stops again if it fails again.
        private void TryAgain()
        {
            FinishAutomaticSave(cancel: false);
            var settled = RunJob(new SaveJob { SettleOnly = true });
            if (settled.Outcome == TimedSaveOutcome.Unknown) return;
            head = writer.Head;
            wall = Later(wall, head.Wall);
            if (unknownCopy != null)
            {
                var copy = unknownCopy; var waiting = unknownActions;
                unknownCopy = null; unknownActions = null;
                if (settled.Outcome == TimedSaveOutcome.Done) Adopt(copy, null, waiting);
                else Answer(waiting, ActionState.NotSaved);
            }
            if (SaveWithRetries(running).Outcome != TimedSaveOutcome.Done) return;
            owed = 0;
            nextSave = Now() + Interval();
            Volatile.Write(ref stop, (int)StopReason.None);
        }

        private void StartAutomaticSave(double now)
        {
            lock (gate) if (job != null) return;
            var next = new SaveJob { Copy = running.Copy(), Previous = head, Wall = NextWall(), CopiedAt = now, Automatic = true };
            nextSave = now + Interval();
            lock (gate) { job = next; Monitor.PulseAll(gate); }
        }

        private void CollectAutomaticSave()
        {
            SaveJob finished;
            lock (gate)
            {
                if (job == null || !job.Finished) return;
                finished = job;
                job = null;
            }
            Collect(finished);
        }

        // Waits for an automatic save that is under way. One that has not started to write is cancelled: the save that
        // comes next contains everything it would have saved.
        private void FinishAutomaticSave(bool cancel)
        {
            lock (gate)
            {
                if (job == null) return;
                if (cancel && !job.Writing) job.Cancel = true;
            }
            WaitForSaver();
            CollectAutomaticSave();
        }

        // Nothing changes `dungeon` while its own thread waits here, so it needs no further copy.
        private SaveJob SaveWithRetries(FineNativeBootstrap.RunningDungeon dungeon)
        {
            for (int attempt = 1; ; attempt++)
            {
                var saved = RunJob(new SaveJob { Copy = dungeon, Previous = head, Wall = NextWall(), CopiedAt = Now() });
                if (saved.Outcome != TimedSaveOutcome.Failed || attempt >= settings.ActionSaveAttempts) return saved;
                double until = Now() + settings.ActionRetryMilliseconds / 1000.0;
                lock (gate) while (!closing && Now() < until) { Interlocked.Increment(ref dungeonBeats); Monitor.Wait(gate, 10); }
            }
        }

        private SaveJob RunJob(SaveJob next)
        {
            lock (gate) { job = next; Monitor.PulseAll(gate); }
            WaitForSaver();
            lock (gate) if (next.Finished) job = null;
            if (next.Finished && !next.SettleOnly) Collect(next);
            return next;
        }

        private void WaitForSaver()
        {
            lock (gate)
                while (job != null && !job.Finished && !closing) { Interlocked.Increment(ref dungeonBeats); Monitor.Wait(gate, 50); }
        }

        private void Collect(SaveJob finished)
        {
            if (finished.Cancel && !finished.Writing) { CancelledSaves++; return; }
            lastSave = finished.Timing;
            if (finished.Timing?.Milliseconds > settings.SlowSaveMilliseconds) slowSave = finished.Timing;
            if (finished.Outcome == TimedSaveOutcome.Done)
            {
                head = finished.Saved.Receipt;
                wall = Later(wall, finished.Wall);
                Interlocked.Exchange(ref savedThrough, finished.Saved.Receipt.Closed);
                if (finished.Automatic) AutomaticSaves++;
                nextSave = Math.Max(nextSave, finished.CopiedAt + Interval());
                return;
            }
            Diagnostic = finished.Diagnostic;
            if (finished.Outcome == TimedSaveOutcome.Unknown) Stop(StopReason.SaveUnknown, finished.Diagnostic);
            else nextSave = Now() + settings.SaveRetrySeconds;
        }

        private int Interval() => settings.SaveIntervalSeconds(running.Core.ActiveFloorCount);

        // The later of the last saved wall time and now, or since when nobody plays. A clock that moved back, or cannot be
        // read, blocks nothing.
        private UnixTimePoint NextWall()
        {
            var now = awayFrom ?? ReadClock();
            return now == null ? wall : Later(now, wall);
        }

        // An absence that was credited never becomes open again, whatever is saved or read afterwards.
        private static UnixTimePoint Later(UnixTimePoint one, UnixTimePoint other) => one.CompareTo(other) < 0 ? other : one;

        private UnixTimePoint ReadClock()
        {
            try { var now = clock.CaptureUtc(); return now.Seconds <= 0 ? null : now; }
            catch (Exception error) when (IsRefusal(error)) { return null; }
        }

        private void Publish(double now, bool panels)
        {
            var before = picture;
            var next = new Picture {
                At = running.Core.ProcessedThrough, OccupiedFloors = running.Core.ObserveOccupiedFloors(),
                Walking = running.Core.ObserveMonstersOnTheirWay(), Sights = running.Core.RecentSights,
                FinishedRuns = running.Core.NativeTerminalCount, Runtime = before?.Runtime, Layout = before?.Layout,
                Placements = before?.Placements, Investment = before?.Investment, Footprints = before?.Footprints, Away = away,
                NoVisitors = before?.NoVisitors, NoFreeMana = before?.NoFreeMana == true, StillMet = before?.StillMet,
                Told = before?.Told
            };
            if (panels || layoutChanged)
            {
                next.NoVisitors = running.Core.WhyNobodyComes();
                next.NoFreeMana = running.Core.KeepsAllManaForHealing();
                next.StillMet = running.Core.ObserveMonstersStillMet();
                next.Told = running.Core.ObserveToldDungeon();
            }
            if (panels)
            {
                next.Runtime = running.Core.DescribeNativeVisits(running.Core.CaptureNativeRuntime());
                // The screens read monster health and trap condition where every save shows them.
                next.Runtime.monsterContinuity = running.Core.NativeContinuity;
                next.Runtime.trapApparatus = running.Core.NativeApparatus;
                nextPanels = now + settings.PanelRefreshMilliseconds / 1000.0;
                panelsStale = false;
            }
            if (layoutChanged)
            {
                next.Layout = running.Layout();
                next.Placements = running.Placements;
                next.Investment = running.Investment;
                next.Footprints = running.Footprints;
                layoutChanged = false;
            }
            picture = next;
            unshown.ForEach(action => action.Show());
            unshown.Clear();
        }

        private void Stop(StopReason reason, string diagnostic)
        {
            if (Interlocked.CompareExchange(ref stop, (int)reason, (int)StopReason.None) == (int)StopReason.None && diagnostic != null)
                Diagnostic = diagnostic;
        }

        // ---- Saver thread --------------------------------------------------------------------------------

        private void SaverLoop()
        {
            ForegroundQualificationMetrics.SuppressedOnThisThread = true;
            try
            {
                while (true)
                {
                    SaveJob next;
                    Interlocked.Increment(ref saverBeats);
                    lock (gate)
                    {
                        if (closing) return;
                        if (job == null || job.Finished) { Monitor.Wait(gate, 200); continue; }
                        next = job;
                    }
                    double began = Now();
                    windows?.TakeSlowestStep();
                    Volatile.Write(ref savingSince, began);
                    var outcome = TimedSaveOutcome.Failed;
                    try
                    {
                        if (next.SettleOnly)
                        {
                            Volatile.Write(ref writing, 1);
                            outcome = writer.Settle();
                        }
                        else
                        {
                            next.Saved = next.Copy.BuildSave(next.Previous, next.Wall, limits, () => Checkpoint(next));
                            lock (gate)
                            {
                                if (next.Cancel) throw new SaveCancelledException();
                                next.Writing = true;
                            }
                            Volatile.Write(ref writing, 1);
                            outcome = writer.Write(next.Saved);
                            next.Diagnostic = writer.Diagnostic;
                        }
                    }
                    catch (SaveCancelledException) { next.Diagnostic = FineLiveReason.Cancelled; }
                    catch (Exception error)
                    {
                        // A save that cannot be built has written nothing, so the old one is still there.
                        next.Diagnostic = error.ToString();
                        if (next.Writing) outcome = TimedSaveOutcome.Unknown;
                    }
                    Interlocked.Increment(ref saverBeats); // Before the mark goes, see Watch.
                    Volatile.Write(ref writing, 0);
                    Volatile.Write(ref savingSince, -1d);
                    next.Timing = new SaveTiming { Milliseconds = (Now() - began) * 1000, Slowest = windows?.TakeSlowestStep() };
                    lock (gate) { next.Outcome = outcome; next.Finished = true; Monitor.PulseAll(gate); }
                }
            }
            catch (Exception error) { Stop(StopReason.ThreadFailed, error.ToString()); }
        }

        private void Checkpoint(SaveJob current)
        {
            Interlocked.Increment(ref saverBeats);
            lock (gate) if (current.Cancel) throw new SaveCancelledException();
        }

        private double Now() => clock.MonotonicSeconds;
    }
}
