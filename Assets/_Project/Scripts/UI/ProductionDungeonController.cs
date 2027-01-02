using System;
using System.Globalization;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;
using UnityEngine.EventSystems;

namespace DungeonBuilder.M0
{
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class ProductionDungeonController : MonoBehaviour
    {
        public DungeonPresentationPolicy presentationPolicy;
        private GameRoot root;
        private UIDocument document;
        private VisualElement safe, top, bottom, viewportElement, sheet, modal;
        private Label status;
        private DungeonFloorWorldView world;
        private Camera worldCamera;
        private Camera bootstrapCamera;
        private int bootstrapCameraMask;
        private Color bootstrapCameraColor;
        private DungeonViewport viewport;
        private readonly DungeonViewportGesture gesture = new DungeonViewportGesture();
        private IDungeonDraftStore store;
        private DungeonDraftContext draftContext;
        private SpatialContentValidationWorkloadLimits floorPresentationLimits;
        private MonsterRecoveryRules recoveryPresentationRules;
        private TransactionalDungeonDraft draft, recovery;
        private byte[] recoveryBytes;
        private string recoveryReason, feedback;
        private RoomContentAssignment selected;
        private string selectedRoomId;
        public string SelectedRoomInstanceId => selectedRoomId;
        private DungeonBuilder.M0.Economy.StructuralEconomyPreview economicPreview;
        private string movementConsequences;
        private string selectedFloor;
        private DetachedCanonicalSpatialSaveState renderState;
        private DungeonTextSize textSize = DungeonTextSize.Default;
        private bool initialized, moveMode, pointerDown, legacy, autoFit = true;
        private int primaryTouchId;
        private bool suppressTouch;
        private double lastWallet = double.NaN, lastHeat = double.NaN;
        private long lastTick = -1;
        private float pixelsPerPhysicalUnit;
        private Rect lastSafe;
        private Vector2 lastResolution;
        private Action confirm;
        private bool quiesced;
        public bool IsEditing => draft != null && !draft.IsClosed;
        public DungeonFloorWorldView World => world;
        public VisualElement SafeRoot => safe;

        private void Start() { root = GameRoot.Instance; }
        private void Update()
        {
            if (root == null) root = GameRoot.Instance;
            UpdateNativeTrouble();
            UpdateNativeClosing();
            if (!HasCanonicalRuntime()) return;
            if (!initialized)
            {
                if (root?.Save?.validatedCanonicalSpatialState == null || root.SaveService.DungeonDraftContext == null) return;
                Initialize();
            }
            if (draft?.Durability == DraftDurability.Pending) { draft.FlushNext(); Present(); }
            UpdateNative();
            if (lastWallet != root.Save.structureRuntime.ManaReserve || lastHeat != root.Save.structureRuntime.Heat || lastTick != root.Save.totalTicks)
            {
                // Wallet ticks update informative balances without replaying geometry or
                // normalization. Edit/recovery/review boundaries recalculate configured cost.
                PresentHud(); PresentEconomy();
                PresentSaveAvailability();
                PresentResearch();
                if (IsConstructing) PresentConstructionInformation();
                if (IsAuthoringRoute) PresentRouteBalance();
                if (IsPlacingContent) PresentAcquisitionInformation();
                if (MonsterSelection().Id != null) PresentMonsterology(document.rootVisualElement,
                    IsEditing && contentCategory != null && ContextRoomId != null);
            }
            RefreshFloorManagementIfNeeded();
            if (lastResolution != new Vector2(Screen.width, Screen.height) || lastSafe != Screen.safeArea) Layout();
            if (IsResearch && researchRecoveryRequired != root.SaveService.RequiresCanonicalRecovery) PresentResearch();
            if (!legacy && !IsAnalysis && !IsResearch)
            {
                // An ancestor can move the panel without changing the viewport's local layout.
                SyncViewportGeometry();
                ReadInput();
            }
            UpdateReplay();
            PresentForegroundActivity();
        }

        private bool HasCanonicalRuntime()
        {
            if (quiesced) return false;
            if (root?.Save != null) return true;
            if (initialized)
            {
                quiesced = true; gesture.Cancel(); pointerDown = false; confirm = null;
                draft = recovery = null; recoveryBytes = null; recoveryReason = null;
                selected = null; moveMode = false;
                world?.ClearPreview();
                if (world != null) world.gameObject.SetActive(false);
                if (worldCamera != null) worldCamera.enabled = false;
                if (document != null) document.enabled = false;
                enabled = false;
            }
            return false;
        }

        private void Initialize()
        {
            var floorLimits = ProductionSpatialContentWorkloadLimitParser.Parse(root.productionSpatialValidationLimits);
            if (!floorLimits.Success) throw new InvalidOperationException(StructuralEditService.WorkloadReason);
            floorPresentationLimits = floorLimits.Limits;
            recoveryPresentationRules = root.SaveService.MonsterRules ?? MonsterRecoveryRules.Capture(root.RunSimulationConfig);
            document = GetComponent<UIDocument>();
            if (presentationPolicy == null || presentationPolicy.Visuals?.IsComplete!=true || document.visualTreeAsset == null || document.panelSettings == null)
                throw new InvalidOperationException("production.dungeon.assets_missing");
            var ui = document.rootVisualElement;
            ui.pickingMode = PickingMode.Ignore;
            safe = ui.Q("safeRoot"); top = ui.Q("topChrome"); bottom = ui.Q("bottomChrome");
            foregroundActivityLabel = ui.Q<Label>("foregroundActivity");
            viewportElement = ui.Q("viewport"); sheet = ui.Q("contextSheet"); modal = ui.Q("modal"); status = ui.Q<Label>("status");
            // Overlay containers and empty ScrollView space are transparent to world input.
            // Individual floor buttons (and a visible scroll bar) retain normal UI picking.
            var rail = ui.Q("floorRail");
            foreach (var element in rail.Query<VisualElement>().ToList()) element.pickingMode = PickingMode.Ignore;
            ui.Q<Button>("collapseFloors").pickingMode = PickingMode.Position;
            foreach (var scroller in rail.Query<Scroller>().ToList())
                foreach (var element in scroller.Query<VisualElement>().ToList()) element.pickingMode = PickingMode.Position;
            draftContext = root.SaveService.DungeonDraftContext; store = root.SaveService.CreateDungeonDraftStore();
            viewport = new DungeonViewport(presentationPolicy);
            var worldObject = new GameObject("ProductionDungeonWorld"); worldObject.transform.SetParent(transform, false);
            worldObject.layer = presentationPolicy.WorldLayer;
            world = worldObject.AddComponent<DungeonFloorWorldView>(); world.Initialize(presentationPolicy);
            var cameraObject = new GameObject("ProductionDungeonCamera", typeof(Camera)); cameraObject.transform.SetParent(transform, false);
            worldCamera = cameraObject.GetComponent<Camera>(); worldCamera.orthographic = true;
            worldCamera.cullingMask = 1 << presentationPolicy.WorldLayer;
            bootstrapCamera = Camera.main;
            if (bootstrapCamera != null)
            { bootstrapCameraMask = bootstrapCamera.cullingMask; bootstrapCameraColor=bootstrapCamera.backgroundColor;
              bootstrapCamera.cullingMask &= ~worldCamera.cullingMask; bootstrapCamera.backgroundColor=presentationPolicy.GridColor; }
            worldCamera.clearFlags = CameraClearFlags.SolidColor; worldCamera.backgroundColor = presentationPolicy.GridColor;
            worldCamera.depth = 1;
            root.SaveService.CanonicalRuntimePublished += CanonicalPublished;
            initialized = true;
            pixelsPerPhysicalUnit = DungeonPhysicalUnits.PixelsPerUnit();
            Button("edit", EnterEdit); Button("save", ReviewSave); Button("discard", ReviewDiscard);
            Button("renovateRoutes", OpenRenovation);
            Button("buildFirstRoom", ReviewFirstRoom);
            Button("move", BeginContextualMove);
            Button("editActivity", () => { editActivityExpanded = !editActivityExpanded; PresentForegroundActivity(); }); Button("closeSheet", () => { CloseSheet(); Present(); }); Button("reset", FitFloor);
            Button("focusRoom", FocusRoom);
            Button("collapseFloors", ToggleFloorRail);
            Button("displaySettings", () => ui.Q("displayPopover").style.display =
                ui.Q("displayPopover").resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None);
            Button("closeDisplay", () => ui.Q("displayPopover").style.display = DisplayStyle.None);
            InitializeConstruction();
            InitializeRoomContent();
            InitializeReplay();
            InitializeFloorManagement();
            InitializeNativeBuilding();
            InitializeAnalysis();
            InitializeResearch();
            if (root.overlay != null) root.overlay.ResearchInteractionBlocked = () => this != null && ResearchInteractionBlocked;
            Button("retry", () => { if (!HasCanonicalRuntime()) return; if (IsNative) { RetryNative(); return; } draft?.FlushNext(); Present(); });
            Button("small", () => SetTextSize(DungeonTextSize.Small));
            Button("default", () => SetTextSize(DungeonTextSize.Default));
            Button("large", () => SetTextSize(DungeonTextSize.Large));
            Button("confirm", () => { var action = confirm; CloseModal(); action?.Invoke(); });
            Button("cancel", CancelModal);
            Button("legacy", ToggleLegacy);
            Button("startOver", ReviewStartOver);
            ui.Q<Button>("startOver").style.display = IsNative ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var label in ui.Query<Label>().ToList())
                if (!string.IsNullOrEmpty(label.tooltip)) { label.text = Text(label.tooltip); label.tooltip = label.text; }
            foreach (var button in ui.Query<Button>().ToList()) { button.text = Text(button.tooltip); button.tooltip = button.text; }
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
            if (IsNative) AddPreviewTools(); // After the line above, which gives every button of the screen its own text.
#endif
            foreach(var scroll in ui.Query<ScrollView>().ToList())
            { scroll.verticalScrollerVisibility=ScrollerVisibility.Hidden; scroll.horizontalScrollerVisibility=ScrollerVisibility.Hidden; }
            foreach (var strip in new[] { ui.Q("constructionOptions").GetFirstAncestorOfType<ScrollView>(),
                ui.Q("contentChoices").GetFirstAncestorOfType<ScrollView>(), ui.Q<ScrollView>("roomChoicesScroll") })
                strip.horizontalScrollerVisibility = ScrollerVisibility.Auto;
            ui.Q<ScrollView>("contextDetails").verticalScrollerVisibility = ScrollerVisibility.Auto;
            ui.Q<ScrollView>("analysisScroll").verticalScrollerVisibility = ScrollerVisibility.Auto;
            ui.Q<Button>("legacy").style.display = DevelopmentDiagnosticsPolicy.AreDiagnosticsEnabled(
                DevelopmentDiagnosticsPolicy.IsCurrentBuildDevelopment(), root.DevPanelEnabled) ? DisplayStyle.Flex : DisplayStyle.None;
            SetLegacy(false);
            renderState = draftContext.Copy(root.Save.validatedCanonicalSpatialState);
            selectedFloor = renderState.Floors.FirstOrDefault()?.FloorInstanceId;
            // A native draft belongs to the room editor, which reads it when it opens.
            if (!IsNative) try
            {
                recoveryBytes = store.Read();
                if (recoveryBytes != null) recovery = TransactionalDungeonDraft.Recover(recoveryBytes,
                    renderState, draftContext, store, out recoveryReason);
            }
            catch { recoveryReason = TransactionalDungeonDraft.RecoveryFailedReason; }
            RebuildFloor(true); Present(); Layout();
            if (recoveryBytes != null || recoveryReason != null) OfferRecovery();
        }

        private string Text(string key) => root.Content.GetString(key, root.Content.GetString("ui.dungeon.unavailable", string.Empty));
        private IFormatProvider Culture => PassiveManaPresenter.ResolveFormatProvider(root.Content.Strings?.language);
        private string Format(string key, params object[] args) => ProductionDungeonPresenter.Format(Text, Culture, key, args);
        private void Button(string name, Action action) => document.rootVisualElement.Q<Button>(name).clicked += action;
        private bool NeedsFirstRoom => root.Save?.validatedCanonicalSpatialState?.Floors.Length == 0;

        private bool CanOpenFirstRoomReview => NeedsFirstRoom && !IsEditing && !IsAnalysis && !IsResearch && !legacy &&
            recoveryBytes == null && recoveryReason == null && modal.style.display != DisplayStyle.Flex;

        private void ReviewFirstRoom()
        {
            if (!HasCanonicalRuntime() || !CanOpenFirstRoomReview) return;
            ShowModal("ui.dungeon.first_room.review", BuildFirstRoom, "ui.dungeon.first_room.action");
            document.rootVisualElement.Q<Button>("cancel").text = Text("ui.dungeon.first_room.cancel");
        }

        private void BuildFirstRoom()
        {
            if (!HasCanonicalRuntime() || !CanOpenFirstRoomReview) return;
            if (IsNative) { BuildNativeFirstRoom(); return; }
            bool built = root.TryMvpPlaceOrModifySelectedPlacement(MvpDungeonPlacementIds.RoomCategoryId,
                MvpDungeonPlacementIds.BasicRoomOptionId, out _, out _, out string reason);
            feedback = built ? null : reason;
            Present();
            document.rootVisualElement.Q<Button>(built ? "edit" : "buildFirstRoom").Focus();
        }

        public void EnterEdit()
        {
            if (!HasCanonicalRuntime()) return;
            if (IsAnalysis || IsResearch || IsEditing || fineRoomEditor != null || recoveryBytes != null || recoveryReason != null) return;
            if (IsNative) { EnterFineRoomEdit(); return; }
            string roomToRetain = ContextRoomId;
            draft = TransactionalDungeonDraft.Create(root.Save.validatedCanonicalSpatialState, draftContext, store);
            feedback = null; selected = null; moveMode = false; CloseSheet();
            RebuildFloor(true); Present();
            if (roomToRetain != null) { selectedRoomId = roomToRetain; OpenSheet(); world.SelectRoomFootprint(roomToRetain); Present(); }
        }
        public void BeginMove()
        {
            if (!HasCanonicalRuntime()) return;
            // Native play moves a room with its hallways, never without.
            if (IsNative || !IsEditing || selected == null && selectedRoomId == null) return;
            if (selected != null) { BeginContentReposition(); return; }
            moveMode = true; sheet.style.display = DisplayStyle.None;
            ClearConstructionSelection();
            world.ClearMoveGuidance();
            if (selectedRoomId != null)
            {
                world.ClearPreview();
                var guidance = StructuralRenovationService.GetMovementGuidance(draft.ReadModel, selectedFloor, selectedRoomId, draftContext, floorPresentationLimits);
                world.PresentMoveGuidance(guidance.ValidAnchors);
                feedback = guidance.Reason ?? (guidance.ValidAnchors.Length == 0 ? "ui.dungeon.room_move_none" : "ui.dungeon.room_move_hint");
            }
            else feedback = "ui.dungeon.move_hint";
            Present();
        }
        private void CloseSheet() { ClearContentSelection(); ClearConstructionSelection(); ClearRouteAuthoring(); selected = null; selectedRoomId = null; selectedFixedId = null; selectedEdgeId=null; moveMode = false; sheet.style.display = DisplayStyle.None; world?.ClearPreview(); world?.ClearMoveGuidance(); }
        public void TapWorld(TileCoordinate cell) => TapWorld(CellCenter(cell));

        private void TapWorld(Vector2 point)
        {
            var cell = new TileCoordinate(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.y));
            if (!initialized || !HasCanonicalRuntime() || legacy || IsAnalysis || IsResearch || modal.style.display == DisplayStyle.Flex) return;
            // What the view shows may be gone already. The player changes the new floor in the editor.
            if (ShowsEnteredFloor) { feedback = "ui.living.fine.changed_since"; Present(); return; }
            if (EditsFineContents) { TapFineRoom(point, cell); return; }
            if (IsEditing && corridorIntent != null) { PreviewCorridorTrap(cell); return; }
            if (IsEditing && reassigning != null) { SelectContentDestinationAt(cell); return; }
            if (IsPlacingContent) { PreviewRoomContent(cell); return; }
            if (constructionRequest != null && IsEditing) { PlaceConstructionAt(cell); return; }
            if (IsAuthoringRoute && TryRouteMap(point)) return;
            if (IsEditing && TrySelectInvalidConstruction(cell)) return;
            if (moveMode && selectedRoomId != null && IsEditing)
            {
                if (draft.MoveRoom(selectedFloor, selectedRoomId, cell))
                {
                    moveMode = false;
                    RebuildFloor(false);
                    feedback = draft.StructuralReason; moveMode = false; OpenSheet();
                    if (draft.IsStructurallyValid) world.SelectRoomFootprint(selectedRoomId);
                }
                else feedback = draft.Reason;
                Present(); return;
            }
            if (moveMode && selected != null && IsEditing)
            {
                bool valid = world.TryRoomLocal(selected, cell, out var local) &&
                    draft.Move(selectedFloor, selected.RoomInstanceId, selected.AssignmentId, local);
                if (valid)
                {
                    renderState = draft.ReadModel; RebuildFloor(false);
                    selected = renderState.Floors.Single(f => f.FloorInstanceId == selectedFloor).RoomContents.Assignments
                        .Single(a => a.AssignmentId == selected.AssignmentId);
                    feedback = null; moveMode = false; OpenSheet();
                }
                else feedback = draft.Reason ?? TransactionalDungeonDraft.InvalidReason;
                world.Preview(cell, valid); Present();
                return;
            }
            if (IsEditing && TryRouteMap(point)) return;
            world.ClearPreview();
            ClearContentSelection();
            feedback = null;
            // While rooms are built, a tap in native play means the room and not what stands in it.
            bool fine = IsNative && !IsEditing;
            selected = fine ? world.SelectFineRoomContent(point) : IsNative ? null : world.Select(cell);
            var fineCorridorContent = fine && selected == null ? world.SelectFineCorridorContent(point, corridorContents) : null;
            selectedFineCorridorAssignment = fineCorridorContent?.AssignmentId;
            selectedRoomId = selected == null && fineCorridorContent == null ? world.SelectRoom(cell, IsEditing && !CanRelocateStructures) : null;
            selectedFixedId = selected == null && selectedRoomId == null && CanRelocateStructures
                ? DraftSelectedFloor().FixedStructures.FirstOrDefault(value =>
                    world.TryRouteLocationBounds(value.FixedStructureInstanceId, out var bounds) && bounds.Contains(point))
                    ?.FixedStructureInstanceId : null;
            selectedEdgeId = selected == null && selectedRoomId == null && selectedFixedId == null
                ? fineCorridorContent?.EdgeId ?? world.SelectCorridor(cell) : null;
            selectedCorridorTile = selectedEdgeId == null ? (TileCoordinate?)null : cell;
            world.ClearMoveGuidance();
            if (selected == null && selectedRoomId == null && selectedEdgeId == null && selectedFixedId == null) CloseSheet();
            else
            {
                OpenSheet();
                if (selectedFixedId != null) world.SelectFixedStructureFootprint(selectedFixedId);
                else if (selectedRoomId != null) world.SelectRoomFootprint(selectedRoomId);
                else if (fine && selected != null) world.SelectFineContentFootprint(selected.AssignmentId);
                else if (selected != null) world.SelectContent(selected);
                else if (fineCorridorContent != null) world.SelectFineContentFootprint(fineCorridorContent.AssignmentId);
                else world.SelectCorridorFootprint(selectedEdgeId);
                if (LandscapeEditing) landscapeContext.scrollOffset = Vector2.zero;
            }
            Present();
        }
        private void OpenSheet()
        {
            detailsCollapsed = false;
            sheet.style.display = DisplayStyle.Flex;
            if (selectedFixedId != null)
            {
                var structure = DraftSelectedFloor().FixedStructures.Single(value => value.FixedStructureInstanceId == selectedFixedId);
                document.rootVisualElement.Q<Label>("selectedName").text = StructureName(structure);
                return;
            }
            if(selectedEdgeId!=null)
            {
                var edge=renderState.Floors.Single(f=>f.FloorInstanceId==selectedFloor).Layout.Edges.Single(e=>e.EdgeId==selectedEdgeId);
                document.rootVisualElement.Q<Label>("selectedName").text=SpatialName(draftContext.Production.Catalog.Corridors.Single(d=>d.CorridorDefinitionId==edge.CorridorDefinitionId).LocalizationKey);
                return;
            }
            if (selectedRoomId != null)
            {
                var floor = renderState.Floors.Single(f => f.FloorInstanceId == selectedFloor);
                var rooms = floor.Layout.Rooms.OrderBy(r => r.RoomInstanceId, StringComparer.Ordinal).ToArray();
                var room = rooms.Single(r => r.RoomInstanceId == selectedRoomId);
                var key = root.ProductionSpatialContent.Catalog.Rooms.Single(d => d.RoomDefinitionId == room.RoomDefinitionId).LocalizationKey;
                var language = root.ProductionSpatialContent.Languages.FirstOrDefault(t => t.language == root.Content.Strings?.language) ??
                    root.ProductionSpatialContent.Languages.Single(t => t.language == "en");
                var name = language.entries.Single(e => e.key == key).text;
                document.rootVisualElement.Q<Label>("selectedName").text = Format("ui.dungeon.room_selected", name, Array.IndexOf(rooms, room) + 1);
            }
            else document.rootVisualElement.Q<Label>("selectedName").text = ContentName(
                MonsterInspectionState()?.Records.SingleOrDefault(record => record.AssignmentId == selected.AssignmentId)?.ProfileOf(selected.OptionId) ??
                selected.OptionId);
        }
        private bool UnfinishedGeometry => structureDragging || monsterDragging || routeDragging && routeDrag != null ||
            draggingIndependentPlacement || PendingDoorways != null || manualRoute != null || attemptReason != null ||
            corridorIntent != null || corridorChoice.HasValue;

        private bool CanPublishDraft => draft?.CanSave == true && !UnfinishedGeometry && corridorRenovationBlocker == null &&
            economicPreview?.IsAffordable == true &&
            draftContext.Fingerprint(root.Save.validatedCanonicalSpatialState) == draft.BaselineFingerprint;

        private void PresentSaveAvailability() =>
            document.rootVisualElement.Q<Button>("save").SetEnabled(fineRoomEditor != null
                ? CanSaveFineRoom : CanPublishDraft);

        private void ReviewSave()
        {
            if (!HasCanonicalRuntime()) return;
            if (fineRoomEditor != null) { ReviewFineRoomSave(); return; }
            RefreshEconomy();
            if (!CanPublishDraft) { Present(); return; }
            bool consequential = economicPreview.ForfeitedInvestment > 0 || economicPreview.RefundBasis > 0 ||
                economicPreview.ContentAcquisitions > 0 || draft.ExplicitStructuralRetirements.Length != 0 ||
                draft.TrapRetirements().Length != 0 || draft.CorridorDispositions().Any();
            if (consequential) ShowDraftSaveReview();
            else Commit();
        }

        private void ShowDraftSaveReview()
        {
            ShowModal("ui.dungeon.commit_review", () => Commit(), "ui.dungeon.save");
            if (economicPreview != null) document.rootVisualElement.Q<Label>("modalText").text += "\n" +
                StructuralEconomyPresenter.Present(economicPreview, Text, root.PassiveManaPerHourForPresentation);
            if (movementConsequences != null) document.rootVisualElement.Q<Label>("modalText").text += "\n" + movementConsequences;
            if (economicPreview?.ContentAcquisitions > 0)
            {
                var eligibility = root.DungeonDraftPurchaseEligibility();
                if (!eligibility.Allowed) document.rootVisualElement.Q<Label>("modalText").text += "\n" + Text(eligibility.MessageKey);
            }
        }
        public bool Commit()
        {
            if (!HasCanonicalRuntime()) return false;
            if (fineRoomEditor != null) return CommitFineRoomEdit();
            if (UnfinishedGeometry || corridorRenovationBlocker != null) return false;
            var result = root.CommitProductionDungeonDraft(draft);
            if (!result.IsSuccess) { feedback = result.Reason; Present(); return false; }
            feedback = draft.Reason ?? "ui.dungeon.committed"; draft = null; CloseSheet(); detailsCollapsed=false;
            renderState = draftContext.Copy(root.Save.validatedCanonicalSpatialState); RebuildFloor(false); Present(); return true;
        }
        private void ReviewDiscard()
        {
            if (fineRoomEditor != null)
            {
                if (fineRoomEditor.Changes.Count == 0 && !fineRoomEditor.Unreadable) Discard();
                else ShowModal("ui.dungeon.discard_review", () => Discard(), "ui.dungeon.discard");
                return;
            }
            if (draft == null) return;
            if (!draft.HasChanges) Discard();
            else ShowModal("ui.dungeon.discard_review", () => Discard(), "ui.dungeon.discard");
        }
        public bool Discard()
        {
            if (!HasCanonicalRuntime()) return false;
            if (fineRoomEditor != null) return DiscardFineRoomEdit();
            if (draft == null || !draft.Discard()) { feedback = draft?.Reason; Present(); return false; }
            draft = null; feedback = "ui.dungeon.discarded"; CloseSheet(); detailsCollapsed=false;
            renderState = draftContext.Copy(root.Save.validatedCanonicalSpatialState); RebuildFloor(false); Present(); return true;
        }
        private void OfferRecovery()
        {
            ShowModal(feedback == TransactionalDungeonDraft.DeleteFailedReason ? feedback :
                recovery != null ? "ui.dungeon.recovery" : recoveryReason,
                recovery != null ? (Action)Resume : DiscardRecovery,
                recovery != null ? "ui.dungeon.resume" : "ui.dungeon.discard");
            var cancel = document.rootVisualElement.Q<Button>("cancel");
            cancel.text = Text(recovery != null ? "ui.dungeon.discard" : "ui.dungeon.continue");
            cancel.style.display = recovery != null ? DisplayStyle.Flex : DisplayStyle.None;
            confirm = recovery != null ? (Action)Resume : DiscardRecovery;
        }
        private void Resume()
        { if (!HasCanonicalRuntime()) return;
          draft = recovery; recovery = null; recoveryBytes = null; recoveryReason = null;
          renderState = draft.ReadModel; RebuildFloor(true); Present(); }
        private void DiscardRecovery()
        {
            if (!HasCanonicalRuntime()) return;
            if (!store.Delete(recoveryBytes))
            {
                // A failed deletion may have removed part of the recovered chain. Keep
                // resolution available, but never resume the pre-deletion read model.
                recovery = null; recoveryBytes = null; recoveryReason = TransactionalDungeonDraft.RecoveryFailedReason;
                feedback = TransactionalDungeonDraft.DeleteFailedReason; Present(); OfferRecovery(); return;
            }
            recovery = null; recoveryBytes = null; recoveryReason = null; feedback = "ui.dungeon.discarded"; CloseModal(); Present();
        }
        private void ShowModal(string key, Action action, string confirmKey)
        {
            navigationReview = false;
            document.rootVisualElement.Q<Label>("navigationStatus").text = string.Empty;
            document.rootVisualElement.Q<Button>("navigationDiscard").style.display = DisplayStyle.None;
            document.rootVisualElement.Q<Button>("confirm").SetEnabled(true);
            gesture.Cancel(); pointerDown = false; confirm = action;
            document.rootVisualElement.Q<Label>("modalText").text = Text(key);
            document.rootVisualElement.Q<Button>("confirm").text = Text(confirmKey);
            document.rootVisualElement.Q<Button>("cancel").text = Text("ui.dungeon.continue");
            document.rootVisualElement.Q<Button>("cancel").style.display = DisplayStyle.Flex;
            modal.style.display = DisplayStyle.Flex;
        }
        private void CloseModal()
        {
            navigationReview = false;
            discardForNavigation = null;
            document.rootVisualElement.Q<Button>("navigationDiscard").style.display = DisplayStyle.None;
            modal.style.display = DisplayStyle.None; confirm = null;
        }
        private void CancelModal()
        {
            if (recovery == null && (recoveryBytes != null || recoveryReason != null)) { OfferRecovery(); return; }
            if (recovery != null) { DiscardRecovery(); return; }
            CloseModal();
        }
        private void CanonicalPublished(SaveData save)
        {
            using var measurement = ForegroundQualificationMetrics.Measure(ForegroundQualificationMetrics.Area.Publication);
            if (!HasCanonicalRuntime()) return;
            floorPreviewSession = null;
            // The running dungeon names its layout. Comparing names costs nothing, and it publishes several times a second.
            bool layoutChanged = IsNative ? presentedNativeLayout != root.NativePicture.Layout :
                !IsEditing && draftContext.Fingerprint(renderState) != draftContext.Fingerprint(save.validatedCanonicalSpatialState);
            if (layoutChanged && !IsEditing && fineRoomEditor == null)
            {
                presentedNativeLayout = root.NativePicture?.Layout;
                renderState = draftContext.Copy(save.validatedCanonicalSpatialState);
                var floor=renderState.Floors.SingleOrDefault(f=>f.FloorInstanceId==selectedFloor);
                if ((selected!=null && floor?.RoomContents.Assignments.Any(a=>a.AssignmentId==selected.AssignmentId)!=true) ||
                    (selectedRoomId!=null && floor?.Layout.Rooms.Any(r=>r.RoomInstanceId==selectedRoomId)!=true) ||
                    (selectedEdgeId!=null && floor?.Layout.Edges.Any(e=>e.EdgeId==selectedEdgeId)!=true)) CloseSheet();
                else if(selected!=null) selected=floor.RoomContents.Assignments.Single(a=>a.AssignmentId==selected.AssignmentId);
                // An overview follows newly published geometry, including the first room.
                // Deliberate pan/zoom/focus remains retained.
                RebuildFloor(autoFit);
                // The same mark as after a tap: beneath the item, not around its whole tile.
                string fineItem = IsNative ? selected?.AssignmentId ?? selectedFineCorridorAssignment : null;
                if(selectedRoomId!=null) world.SelectRoomFootprint(selectedRoomId);
                else if(fineItem!=null) world.SelectFineContentFootprint(fineItem);
                else if(selected!=null) world.SelectContent(selected);
                else if(selectedEdgeId!=null) world.SelectCorridorFootprint(selectedEdgeId);
            }
            // The layout of a running dungeon changes only through the player, who is in the editor now.
            if (IsEditing && !IsNative && draftContext.Fingerprint(save.validatedCanonicalSpatialState) != draft.BaselineFingerprint)
                feedback = TransactionalDungeonDraft.StaleReason;
            if (IsEditing && draft.MonsterIntents().Any()) RefreshEconomy();
            if (!IsEditing && (!ReferenceEquals(displayedCorridor, save.corridorContent) ||
                !ReferenceEquals(displayedApparatus, save.trapApparatus)))
                RefreshCorridorContent();
            RefreshReplayAvailability();
            Present();
        }

        private void RebuildFloor(bool reset)
        {
            if (!initialized || !HasCanonicalRuntime()) return;
            if (reset) { autoFit = true; interactionFocus = null; }
            // A finished native draft is shown with the changes of its contents.
            bool finished = fineRoomEditor?.IsComplete == true && !fineRoomEditor.Calculating;
            if (IsEditing && !(IsNative && finished)) renderState = draft.ReadModel;
            else if (fineRoomEditor != null) renderState = draftContext.Copy(fineRoomEditor.Spatial);
            RefreshCorridorContent(showMarkers: false);
            var selectedValue = renderState.Floors.SingleOrDefault(f => f.FloorInstanceId == selectedFloor);
            if (selectedValue == null) { selectedValue = renderState.Floors.FirstOrDefault(); selectedFloor = selectedValue?.FloorInstanceId; }
            world.Render(ShowsEnteredFloor ? entered.Floor : selectedValue, root.ProductionSpatialContent, draftContext.Occupancy,
                root.SaveSpatialMigrationLimits.Canonical.Spatial.MaximumMaterializedTiles, floorPresentationLimits.MaximumMaterializedTiles, IsEditing);
            world.PresentFineContents(IsNative && IsEditing && !finished ? fineRoomEditor.FootprintsIn(renderState) :
                ShowsEnteredFloor ? entered.Footprints : fineRoomEditor?.Footprints ?? root.NativePicture?.Footprints);
            world.PresentCorridorContents(ShowsEnteredFloor ? entered.Corridors : corridorContents, root.Save.trapApparatus);
            world.PresentRoomIntents(draft?.InvalidMovements);
            world.PresentConstructionIntents(draft?.InvalidConstructions);
            RefreshRouteProposal();
            RefreshCorridorRenovationConsequences();
            PresentRouteMap();
            RefreshEconomy();
            viewport.Configure(RouteInteractionBounds, worldCamera.pixelRect.width > 0 ? worldCamera.pixelRect : new Rect(0, 0, Screen.width, Screen.height), reset);
            ApplyCamera();
            PresentFloorRail();
            SetTextSize(textSize);
            world.PresentReplay(replay, IsEditing || legacy);
        }
        public void SelectFloor(string id)
        {
            if (!HasCanonicalRuntime() || !renderState.Floors.Any(f => f.FloorInstanceId == id)) return;
            string carried = null, carriedCategory = null; int carriedTurns = 0;
            if (fineRoomEditor != null) carried = ReleaseFineSelection(out carriedCategory, out carriedTurns);
            var movingTrap = corridorIntent?.IsMove == true ? corridorIntent : null;
            selectedFloor = id; ClearConstructionSelection(); CloseSheet();
            corridorIntent = movingTrap;
            if (movingTrap != null) feedback = "ui.dungeon.trap.move_tile";
            CarryFineSelection(carried, carriedCategory, carriedTurns);
            RebuildFloor(true); Present(); Layout();
        }
        private void Present()
        {
            if (HoldsButton()) { presentWaits = true; return; }
            presentWaits = false;
            using var measurement = ForegroundQualificationMetrics.Measure(ForegroundQualificationMetrics.Area.Present);
            if (!initialized || !HasCanonicalRuntime()) return;
            var ui = document.rootVisualElement;
            PresentHud();
            ui.Q<Label>("mode").text = Text(IsEditing ? "ui.dungeon.edit_mode" : "ui.dungeon.normal");
            string statusKey = draft != null && draft.Durability != DraftDurability.Acknowledged ? draft.Reason :
                NativeStopKey ?? NativeSavingKey ?? feedback ?? corridorRenovationBlocker ?? ProductionDungeonPresenter.DraftStatus(draft);
            string structuralReason = draft?.StructuralReason;
            if (structuralReason == StructuralEditService.RequiredRouteReason && draft.DisconnectedRoomIds.Length > 0)
                structuralReason = "ui.dungeon.route.waiting";
            if (statusKey == StructuralEditService.RequiredRouteReason && draft?.DisconnectedRoomIds.Length > 0)
                statusKey = "ui.dungeon.route.waiting";
            status.text = IsAuthoringRoute ? string.Empty : (NativeRefusal(statusKey) ?? Text(ConstructionReason(statusKey)));
            if (!IsAuthoringRoute && structuralReason != null && structuralReason != statusKey)
                status.text += "\n" + Text(ConstructionReason(structuralReason));
            bool showFirstRoom = NeedsFirstRoom && !IsEditing;
            ui.Q<Button>("buildFirstRoom").style.display = showFirstRoom ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("buildFirstRoom").SetEnabled(recoveryBytes == null && recoveryReason == null);
            ui.Q<Button>("edit").style.display = IsEditing || showFirstRoom ? DisplayStyle.None : DisplayStyle.Flex;
            ui.Q("editActions").style.display = IsEditing ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("edit").SetEnabled(recoveryBytes == null && recoveryReason == null);
            var renovate = ui.Q<Button>("renovateRoutes");
            renovate.style.display = IsEditing && !IsAuthoringRoute ? DisplayStyle.Flex : DisplayStyle.None;
            renovate.SetEnabled(IsEditing && draft.Durability == DraftDurability.Acknowledged &&
                (IsNative || DraftSelectedFloor()?.ActivationState == FloorActivationState.Active));
            ui.Q<Button>("discard").SetEnabled(IsEditing);
            ui.Q<Button>("retry").style.display = IsEditing && draft.Durability == DraftDurability.Failed ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("move").SetEnabled(IsEditing && (selected != null || selectedRoomId != null || selectedFixedId != null) && draft.Durability != DraftDurability.Unknown);
            PresentEconomy();
            PresentSaveAvailability();
            var capacity = ui.Q<Label>("capacity"); capacity.style.display = IsEditing ? DisplayStyle.Flex : DisplayStyle.None;
            var floor = renderState.Floors.SingleOrDefault(f => f.FloorInstanceId == selectedFloor);
            if (floor != null && IsEditing)
            {
                var catalog = root.ProductionSpatialContent.Catalog;
                var definition = catalog.Floors.Single(f => f.FloorDefinitionId == floor.FloorDefinitionId);
                var validation = FloorLayoutValidator.Validate(floor.Layout, definition, catalog.Rooms, catalog.Corridors,
                    new SpatialValidationWorkloadLimits(root.SaveSpatialMigrationLimits.Canonical.Spatial.MaximumMaterializedTiles),
                    floor.FixedStructures, catalog.FixedStructures, CanonicalEditFloorTarget.Mode(floor));
                capacity.text = Format("ui.dungeon.capacity", validation.Capacity.UsedFloorSpaceCapacity,
                    validation.Capacity.RemainingFloorSpaceCapacity);
            }
            world.SetEdit(IsEditing || fineRoomEditor != null);
            world.PresentLiveMonsterHealth(root.Save.monsterContinuity, recoveryPresentationRules, fineRoomEditor?.DraftedMonsters);
            PresentConstruction();
            PresentComposition();
            PresentFloorManagement();
            PresentRoomContent();
            PresentCorridorTraps();
            if (IsEditing) replay?.Suspend();
            world.PresentReplay(replay, IsEditing || legacy);
            PresentReplayControls();
            PresentAnalysis();
            PresentResearch();
            if (EditsFineContents) PresentFineRoomEdit();
            PresentNativeLimits();
            SetTextSize(textSize);
        }
        private void PresentHud()
        {
            if (!HasCanonicalRuntime()) return;
            lastWallet = root.Save.structureRuntime.ManaReserve; lastHeat = root.Save.structureRuntime.Heat; lastTick = root.Save.totalTicks;
            var ui = document.rootVisualElement;
            var hud = ProductionDungeonPresenter.Hud(root.Save, root.RunSimulationConfig, root.PassiveManaPerHourForPresentation, Text, Culture, recoveryPresentationRules,
                root.ManaCapacityForPresentation);
            ui.Q<Label>("totalMana").text = hud.TotalMana; ui.Q<Label>("usableMana").text = hud.UsableMana;
            ui.Q<Label>("manaReserve").text = hud.Reserve;
            ui.Q<Label>("manaRate").text = hud.ManaPerHour; ui.Q<Label>("heat").text = hud.Heat;
        }
        private void RefreshEconomy()
        {
            // With changes of contents in the same native draft, the player reads what all of it costs.
            economicPreview = !IsEditing ? null : IsNative && fineRoomEditor.Quote != null && fineRoomEditor.IsComplete && !fineRoomEditor.Calculating &&
                fineRoomEditor.Changes.Count > fineRoomEditor.BuildingSteps.Length ? fineRoomEditor.Quote : root.SaveService.PreviewDungeonDraft(root.Save, draft);
            movementConsequences = null;
            if (economicPreview == null) return;
            var before = root.Save.validatedCanonicalSpatialState;
            var after = draft.ReadModel;
            var rooms = before.Floors.SelectMany(f => f.Layout.Rooms).ToDictionary(r => r.RoomInstanceId, StringComparer.Ordinal);
            var edges = before.Floors.SelectMany(f => f.Layout.Edges).ToDictionary(e => e.EdgeId, StringComparer.Ordinal);
            var terminals = before.Floors.SelectMany(f => f.FixedStructures).Where(s => s.Kind == FixedSpatialStructureKind.CompletionTerminal)
                .ToDictionary(s => s.FixedStructureInstanceId, StringComparer.Ordinal);
            movementConsequences = draft.HasStructuralIntent ? Format("ui.dungeon.room_movement_consequences",
                after.Floors.SelectMany(f => f.Layout.Rooms).Count(r => rooms.TryGetValue(r.RoomInstanceId, out var old) && !r.Anchor.Equals(old.Anchor)),
                after.Floors.SelectMany(f => f.Layout.Edges).Count(e => !edges.TryGetValue(e.EdgeId, out var old) || JsonUtility.ToJson(e) != JsonUtility.ToJson(old)),
                after.Floors.SelectMany(f => f.FixedStructures).Count(s => terminals.TryGetValue(s.FixedStructureInstanceId, out var old) && !s.Anchor.Equals(old.Anchor))) : null;
            int constructed = after.Floors.SelectMany(f => f.Layout.Rooms).Count(r => !rooms.ContainsKey(r.RoomInstanceId));
            if (constructed != 0) movementConsequences = Format("ui.dungeon.construction.review", constructed) + "\n" + movementConsequences;
            if (economicPreview.ContentAcquisitions > 0) movementConsequences += "\n" + Format("ui.dungeon.content.review",
                economicPreview.ContentAcquisitions, PlayerManaPresentationFormatter.FormatDiscreteAmount(economicPreview.ContentAcquisitionCost, Culture));
        }
        private void PresentEconomy()
        {
            root.SaveService.RefreshDraftPreviewBalance(economicPreview, root.Save);
            var economics = document.rootVisualElement.Q<Label>("economics");
            economics.style.display = IsEditing && economicPreview != null && draft.IsStructurallyValid &&
                contentCategory == null && !(selected != null && draft.HasContentIntent) ? DisplayStyle.Flex : DisplayStyle.None;
            economics.text = economicPreview == null ? string.Empty : Text("ui.dungeon.construction.current_draft") + "\n" + StructuralEconomyPresenter.Present(economicPreview, Text, root.PassiveManaPerHourForPresentation);
            if (movementConsequences != null) economics.text += "\n" + movementConsequences;
            var summary = document.rootVisualElement.Q<Label>("draftSummary");
            summary.style.display = IsEditing && draft.IsStructurallyValid ? DisplayStyle.Flex : DisplayStyle.None;
            summary.text = economicPreview == null ? Text("ui.dungeon.construction.draft_empty") : Format("ui.dungeon.construction.draft_quote",
                StructuralEconomyPresenter.FormatTransactionAmount(economicPreview.Cost - economicPreview.CreditedRefund),
                StructuralEconomyPresenter.FormatTransactionAmount(economicPreview.ResultingMana));
            if (economicPreview?.IsAffordable == false && economicPreview.Reason != null)
                summary.text += "\n" + Text(economicPreview.Reason);
        }
        public void SetTextSize(DungeonTextSize size)
        {
            textSize = size;
            if (!initialized) return;
            safe.EnableInClassList("large-text",size==DungeonTextSize.Large);
            float font = presentationPolicy.Text(size);
            SizeForReadingAndTouch(document.rootVisualElement);
            if (routeState != null)
            {
                routeState.style.minHeight = font * 2.4f;
                routeInstruction.style.minHeight = font * 1.2f;
                routeMetrics.style.minHeight = font * 2.4f;
                routeDetail.style.minHeight = font * 1.2f;
            }
        }
        // The letters that the player chose, and buttons that are big enough for a finger. Whatever is added later needs it too.
        private void SizeForReadingAndTouch(VisualElement part)
        {
            float font = presentationPolicy.Text(textSize);
            foreach (var text in part.Query<TextElement>().ToList()) text.style.fontSize = font;
            var platform = Application.platform == RuntimePlatform.Android ? DungeonTargetPlatform.Android :
                Application.platform == RuntimePlatform.IPhonePlayer ? DungeonTargetPlatform.IOS : DungeonTargetPlatform.Desktop;
            if (pixelsPerPhysicalUnit <= 0) pixelsPerPhysicalUnit = DungeonPhysicalUnits.PixelsPerUnit(); // A save that does not open at the start.
            float target = presentationPolicy.MinimumPanelUnitsFromNativeScale(platform, pixelsPerPhysicalUnit, document.panelSettings.scale);
            foreach (var button in part.Query<Button>().ToList())
            { button.style.minWidth = target; button.style.minHeight = target; }
        }
        public void ApplySafeArea(Rect area, Vector2 screenSize)
        {
            if (!initialized) return;
            float scale = document.panelSettings.scale;
            Rect rect = DungeonPresentationPolicy.SafePanelRect(area, screenSize.y, scale);
            safe.style.left = rect.x; safe.style.top = rect.y; safe.style.width = rect.width; safe.style.height = rect.height;
        }
        private void Layout()
        {
            lastSafe = Screen.safeArea; lastResolution = new Vector2(Screen.width, Screen.height);
            // Keep the existing pixel/panel transform explicit at every viewport boundary.
            document.panelSettings.scale = Mathf.Max(1, Mathf.Min(Screen.width,Screen.height) / presentationPolicy.ReferenceShortSide);
            ApplySafeArea(lastSafe, lastResolution); SetTextSize(textSize);
            safe.EnableInClassList("compact-hud", lastSafe.width / document.panelSettings.scale < presentationPolicy.ReferenceShortSide);
            safe.EnableInClassList("landscape", Screen.width > Screen.height);
            PresentPerformanceSummary();
            PlaceDevelopmentAction();
            PresentComposition();
            if (EditsFineContents) PresentFineRoomEdit();
            if (initialized) { PresentNativeLimits(); SetTextSize(textSize); }
            viewportElement.UnregisterCallback<GeometryChangedEvent>(ViewportGeometry);
            viewportElement.RegisterCallback<GeometryChangedEvent>(ViewportGeometry);
        }
        private void ViewportGeometry(GeometryChangedEvent evt) => SyncViewportGeometry();

        private void SyncViewportGeometry()
        {
            Rect panelRect = viewportElement.worldBound; float scale = document.panelSettings.scale;
            var rect = new Rect(panelRect.x * scale, Screen.height - panelRect.yMax * scale,
                panelRect.width * scale, panelRect.height * scale);
            if (rect.width < 1 || rect.height < 1 || rect == viewport.ScreenRect) return;
            worldCamera.pixelRect = rect; viewport.Configure(RouteInteractionBounds, rect, autoFit);
            if (interactionFocus.HasValue) viewport.Focus(interactionFocus.Value);
            ApplyCamera();
        }
        private void ApplyCamera()
        { worldCamera.orthographicSize = viewport.Size; worldCamera.transform.position = new Vector3(viewport.Center.x, viewport.Center.y, presentationPolicy.CameraDepth); }
        public bool IsChrome(Vector2 screenPoint, int pointerId = -1)
        {
            if (legacy || modal.style.display == DisplayStyle.Flex) return true;
            Vector2 panelPoint = RuntimePanelUtils.ScreenToPanel(document.rootVisualElement.panel,
                new Vector2(screenPoint.x, Screen.height - screenPoint.y));
            var picked = document.rootVisualElement.panel.Pick(panelPoint);
            // The retained EventSystem also raycasts the transparent UI Toolkit viewport.
            // Its own panel hit must not block world input; other canvases still do.
            if (picked != null && picked != viewportElement) return true;
            if (EventSystem.current?.currentInputModule is InputSystemUIInputModule module)
            {
                var hit = module.GetLastRaycastResult(pointerId);
                if (hit.gameObject != null && !(hit.module is PanelRaycaster panel && panel.panel == document.rootVisualElement.panel))
                    return true;
            }
            return false;
        }
        private void ReadInput()
        {
            var touchScreen = Touchscreen.current;
            bool pressed = false, touchPressed = false, cancelled = false; Vector2 point = default; Vector2? second = null, touchRelease = null; int id = 0, secondId = 0;
            if (touchScreen != null)
            {
                foreach (var touch in touchScreen.touches)
                {
                    int touchId = touch.touchId.ReadValue();
                    if (!touch.press.isPressed)
                    {
                        if (HasMapObjectDrag && dragIsTouch && touchId == primaryTouchId)
                        {
                            var phase = touch.phase.ReadValue();
                            cancelled = phase == UnityEngine.InputSystem.TouchPhase.Canceled;
                            if (phase == UnityEngine.InputSystem.TouchPhase.Ended) touchRelease = touch.position.ReadValue();
                        }
                        continue;
                    }
                    if (!pressed && (!pointerDown || primaryTouchId == touchId))
                    { pressed = touchPressed = true; point = touch.position.ReadValue(); id = touchId; }
                    else if (!second.HasValue) { second = touch.position.ReadValue(); secondId = touchId; }
                }
            }
            if (suppressTouch)
            { if (!pressed && !second.HasValue) suppressTouch = false; else return; }
            if (pointerDown && primaryTouchId != 0 && !pressed && second.HasValue)
            {
                gesture.Cancel(); pointerDown = false; draggingIndependentPlacement = false;
                if (routeDrag != null && routeDragging) CancelRouteAdjustment();
                routeDrag = null; CancelStructureDrag(); suppressTouch = true; return;
            }
            if (!pressed && !second.HasValue && Mouse.current != null)
            {
                point = Mouse.current.position.ReadValue(); pressed = Mouse.current.leftButton.isPressed; id = Mouse.current.deviceId;
                float wheel = Mouse.current.scroll.ReadValue().y;
                if (wheel != 0 && !IsChrome(point, id) && viewport.ScreenRect.Contains(point))
                {
                    bool nativeWindowsRange = InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange &&
                        (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor);
                    autoFit = false; interactionFocus = null; viewport.Zoom(presentationPolicy.WheelZoomRatio(wheel, nativeWindowsRange), point); ApplyCamera();
                }
            }
            if (pressed && !pointerDown)
            {
                primaryTouchId = id;
                pointerDown = true;
                if (!second.HasValue && TryBeginIndependentPlacementDrag(point, id)) return;
                bool chrome = IsChrome(point, id) || !viewport.ScreenRect.Contains(point);
                if (!chrome && IsAuthoringRoute && !second.HasValue)
                {
                    var handle = RouteHandleAt(viewport.ScreenToWorld(point));
                    if (CanSelectRouteTarget(handle) && (handle.IsPassage || handle.Kind == RouteTargetKind.Doorway))
                    {
                        routeDrag = handle;
                        routeDragStart = routeDragEnd = point;
                        routeDragViewport = viewport.ScreenRect;
                        routeDragCameraCenter = viewport.Center;
                        routeDragCameraSize = viewport.Size;
                        routeDragging = false;
                        return;
                    }
                }
                if (!chrome && !second.HasValue && TryBeginStructureDrag(point, touchPressed)) return;
                gesture.Begin(point, chrome);
            }
            if (HasMapObjectDrag && ReadStructureDrag(point, pressed, second, id, touchRelease, cancelled)) return;
            if (draggingIndependentPlacement)
            {
                if (second.HasValue)
                {
                    draggingIndependentPlacement = false;
                    gesture.Cancel();
                    return;
                }
                if (pressed) { placementDragPoint = point; return; }
                draggingIndependentPlacement = false;
                pointerDown = false;
                if (viewport.ScreenRect.Contains(placementDragPoint) && !IsChrome(placementDragPoint, primaryTouchId))
                {
                    var cell = ScreenCell(placementDragPoint);
                    PlaceConstructionAt(new TileCoordinate(cell.X + dragAnchorOffset.X, cell.Y + dragAnchorOffset.Y));
                }
                return;
            }
            if (routeDrag != null)
            {
                if (second.HasValue || routeDragViewport != viewport.ScreenRect ||
                    routeDragCameraCenter != viewport.Center || routeDragCameraSize != viewport.Size)
                {
                    if (routeDragging) CancelRouteAdjustment();
                    routeDrag = null;
                    gesture.Cancel();
                    return;
                }

                if (pressed)
                {
                    routeDragEnd = point;
                    float slop = presentationPolicy.TapSlopPhysicalUnits * pixelsPerPhysicalUnit;
                    if (!routeDragging && (point - routeDragStart).sqrMagnitude > slop * slop)
                    {
                        routeDragging = true;
                        SelectRouteTarget(routeDrag);
                    }
                    if (routeDragging && viewport.ScreenRect.Contains(point) && !IsChrome(point, primaryTouchId))
                    {
                        if (routeDrag.Kind == RouteTargetKind.Doorway)
                        {
                            var handle = RouteHandleAt(viewport.ScreenToWorld(point));
                            if (handle?.Kind == RouteTargetKind.Replacement &&
                                (attemptedMarker == null || attemptedMarker.Value != handle.Position))
                            {
                                AdjustRoute(routeDrag, ScreenCell(point), handle);
                                PresentAdjustment();
                            }
                            else if (handle?.Kind != RouteTargetKind.Replacement && attemptedMarker.HasValue)
                            {
                                ClearRouteAttempt();
                                PresentAdjustment();
                            }
                        }
                        else
                        {
                            var destination = ScreenCell(point);
                            if (!attemptedCell.Equals(destination))
                            {
                                AdjustRoute(routeDrag, destination);
                                PresentAdjustment();
                            }
                        }
                    }
                    return;
                }

                routeDrag = null;
                pointerDown = false;
                if (!viewport.ScreenRect.Contains(routeDragEnd) || IsChrome(routeDragEnd, primaryTouchId))
                {
                    if (routeDragging) CancelRouteAdjustment();
                    return;
                }
                if (routeDragging)
                {
                    if (routeSelection.IsPassage && attemptedRoute == null && attemptReason == null)
                        AdjustRoute(routeSelection, ScreenCell(routeDragEnd));
                    CompleteRouteAdjustment();
                }
                else TryRouteMap(viewport.ScreenToWorld(routeDragStart));
                return;
            }
            if (pressed && pointerDown)
            {
                var beforeCenter = viewport.Center; float beforeSize = viewport.Size;
                gesture.Update(viewport, point, second, second.HasValue && IsChrome(second.Value, secondId),
                    presentationPolicy.TapSlopPhysicalUnits * pixelsPerPhysicalUnit);
                if (beforeCenter != viewport.Center || beforeSize != viewport.Size) { autoFit = false; interactionFocus = null; }
                ApplyCamera();
            }
            if (!pressed && pointerDown)
            {
                pointerDown = false;
                if (gesture.End(out var tap))
                    TapWorld(viewport.ScreenToWorld(tap));
            }
        }
        private void ToggleLegacy() { SetLegacy(!legacy); }
        private void PlaceDevelopmentAction()
        {
            if (legacy) return;
            var ui = document.rootVisualElement;
            var button = ui.Q<Button>("legacy");
            var host = IsEditing ? ui.Q("displayPopover") : ui.Q("sessionActions");
            if (button.parent != host) host.Add(button);
        }
        private void SetLegacy(bool value)
        {
            legacy = value;
            document.rootVisualElement.Q("displayPopover").style.display = DisplayStyle.None;
            var legacyButton=document.rootVisualElement.Q<Button>("legacy");
            if(value) safe.Add(legacyButton);
            else document.rootVisualElement.Q("sessionActions").Add(legacyButton);
            PlaceDevelopmentAction();
            legacyButton.EnableInClassList("legacy-overlay",value);
            if (root.overlay != null)
            { root.overlay.enabled = value; if (root.overlay.overlayText != null) root.overlay.overlayText.gameObject.SetActive(value); }
            top.style.display = bottom.style.display = value ? DisplayStyle.None : DisplayStyle.Flex;
            document.rootVisualElement.Q("floorRail").style.display = value ? DisplayStyle.None : DisplayStyle.Flex;
            legacyButton.text = Text(value ? "ui.dungeon.return" : "ui.dungeon.legacy");
        }
        private void OnApplicationFocus(bool focused)
        {
            if (!focused && HasMapObjectDrag) { CancelStructureDrag(); gesture.Cancel(); }
        }
        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            OnApplicationFocus(false);
            Flush();
        }
        private void OnApplicationQuit() { Flush(); }
        private void Flush()
        { if (!HasCanonicalRuntime()) return;
          while (draft != null && draft.Durability == DraftDurability.Pending) if (!draft.FlushNext()) break; }
        private void OnDestroy()
        {
            replay?.Close();
            if (bootstrapCamera != null) { bootstrapCamera.cullingMask = bootstrapCameraMask; bootstrapCamera.backgroundColor=bootstrapCameraColor; }
            if (root?.SaveService != null) root.SaveService.CanonicalRuntimePublished -= CanonicalPublished;
        }
    }
}
