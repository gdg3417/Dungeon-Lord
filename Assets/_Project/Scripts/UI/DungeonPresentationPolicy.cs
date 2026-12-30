using UnityEngine;

namespace DungeonBuilder.M0
{
    public enum DungeonTextSize { Small, Default, Large }
    public enum DungeonTargetPlatform { Desktop, Android, IOS }

    /// <summary>Presentation units only. No gameplay, occupancy, or spatial capacity tuning.</summary>
    [CreateAssetMenu(menuName = "Dungeon Lord/Production Dungeon Presentation")]
    public sealed class DungeonPresentationPolicy : ScriptableObject
    {
        public DungeonVisualCatalog Visuals;
        public float ReplayMovementSeconds = .22f, ReplayInteractionSeconds = .85f;
        public float ReplayPartySize = .5f, ReplayMarkerSize = .85f;
        public int MaximumReplaySteps = 8192;
        public Color ReplayPartyColor = new Color(.98f, .94f, .78f);
        public float ReplayMonsterTileSeconds = .3f, ReplayDamageSeconds = 1.6f;
        public float ReplayStateBadgeSize = .32f, ReplayCasualtySize = .3f;
        public int MaximumReplayMarkers = 256;
        public Color ReplayEngagingColor = new Color(1, .65f, .25f);
        public Color ReplayResolvedColor = new Color(.48f, .62f, .72f);
        public Color ReplayTriggeredColor = new Color(1, .58f, .22f);
        public Color ReplayLootReachedColor = new Color(.48f, .8f, .5f);
        public Color ReplayDamageColor = new Color(1, .75f, .55f), ReplayCasualtyColor = new Color(1, .35f, .4f);
        public Color ReplayMitigatedColor = new Color(.65f, 1, .85f);
        public float ReplayFeedbackTextSize = 20, ReplayFeedbackWidth = 260, ReplayFeedbackOffset = 38;
        public float ReplayDescriptionHeight = 100;
        public float ReplayCombatActionSeconds = 1.2f;
        public int MaximumReplayCombatEvents = 32768, MaximumReplayCombatActors = 64;
        public int MaximumReplayCombatStateChanges = 131072;
        public float ReplayAttackWidth = .08f, ReplayActorLabelWidth = 140, ReplayActorLabelOffset = 6;
        public float ReplayActorTextSize = 14, ReplayActorTextScale = .65f;
        public float ReplayCombatFeedbackWidth = 110, ReplayCombatFeedbackTextSize = 20, ReplayCombatFeedbackTextScale = .85f;
        public float ReplayPartyInfoWidth = 210, ReplayPartyTextSize = 16, ReplayPartyTextScale = .8f;
        public int ReplayPartyPlacementPasses = 4;
        public float ReplayPartyMaximumGap = 96;
        public float ReplayDamageRise = 12, ReplayDamageFloatSeconds = .9f, ReplayDamageEndOpacity = .45f;
        public Color ReplayCombatDamageColor = new Color(1,.3f,.35f);
        public float ReplayDeathMarkerSize = .48f, ReplayCasualtyCountTextSize = 16;
        public Vector2 ReplayMonsterDefeatOffset = new Vector2(.4f,.05f);
        public Color ReplayDefeatedMonsterColor = new Color(.32f,.32f,.4f,.65f);
        // Pictures on the map. Pixels are those of a screen with the default text size and grow with the text setting.
        // Symbols stand for the pictures until the map is SymbolZoom times larger than in the view of the whole floor. A small floor
        // keeps its pictures even there, when a tile has at least PictureTilePixels. The factor keeps both from flickering.
        public float SymbolZoom = 1.1f, PictureTilePixels = 70, PictureReturnFactor = 1.1f;
        public float MarkerPixels = 14, ClassMinimumPixels = 18, ActingSymbolFactor = 1.35f;
        public float OutlinePixels = 1.5f, ActingOutlinePixels = 3.5f, OutlineShare = .04f;
        public Color OutlineColor = new Color(1, .96f, .84f, .85f);
        public Color MonsterOutlineColor = new Color(1, .36f, .3f), AdventurerOutlineColor = new Color(.4f, .78f, 1);
        public Color MonsterMarkerColor = new Color(1, .318f, .463f), TrapMarkerColor = new Color(1, .859f, .302f);
        public Color LootMarkerColor = new Color(.314f, 1, .604f), UsedTrapMarkerColor = new Color(.62f, .62f, .66f);
        public Color DefeatedPictureColor = new Color(.42f, .42f, .46f, .85f), UsedTrapColor = new Color(.3f, .3f, .33f, .9f);
        public Color DefeatedMarkColor = new Color(1, .35f, .4f), UsedMarkColor = new Color(.8f, .8f, .84f);
        // A visit while it happens.
        public float LiveAttackSeconds = .8f, LiveDamageSeconds = 1.2f, LiveTrapSeconds = 1.5f, LiveStaggerSeconds = .12f;
        public float LiveAttackPixels = 3, LiveDamagePixels = 26, LiveDamageRisePixels = 26, LiveBlockedPixels = 20;
        public float LiveArrowPixels = 15, LiveArrowMinimumPixels = 26, LiveTargetPixels = 8, LiveSmallestArrow = .6f;
        public float LiveLevelPixels = 20, LiveHealthPixels = 4, LiveClassPixels = 15, LiveDetailPixels = 80, LiveHealthMinimumPixels = 16;
        public Color LiveDamageColor = new Color(1, .08f, .1f);
        public Color LiveAdventurerAttackColor = new Color(.4f, .78f, 1), LiveMonsterAttackColor = new Color(1, .36f, .3f);
        // Help for a friend: the line and the name of the ability, and the ring that stays while the help lasts.
        public Color LiveHelpColor = new Color(.8f, .6f, 1);
        public float LiveAbilityPixels = 15, LiveHelpRingPixels = 9, LiveStrongAttack = 2;
        // The star of an elite visitor, near and far.
        public Color LiveEliteColor = new Color(1, .84f, .2f);
        public float LiveElitePixels = 18;
        public float ReferenceShortSide = 720;
        public Color SelectionColor = new Color(.96f,.76f,.37f);
        public float SmallText = 16, DefaultText = 20, LargeText = 26;
        public float AndroidMinimumDp = 48, IOSMinimumPoints = 44, DesktopMinimumPixels = 48;
        public float AndroidBaselineDpi = 160, IOSPointsPerInch = 163;
        public float FallbackDpi = 160;
        public float Padding = 12, TapSlopPhysicalUnits = 8;
        public float FitMargin = 1.15f, MinimumViewSize = 2, MaximumZoomFactor = 8;
        // Input System uniform wheel units are one per notch, independent of physical DPI.
        public float WheelZoomExponentPerUnit = .22314355f;
        public float NativeWindowsWheelUnitsPerNotch = 120;
        public float WheelZoomRatio(float delta, bool nativeWindowsRange) =>
            Mathf.Exp(Mathf.Clamp(delta / (nativeWindowsRange ? NativeWindowsWheelUnitsPerNotch : 1) *
                WheelZoomExponentPerUnit, -Mathf.Log(MaximumZoomFactor), Mathf.Log(MaximumZoomFactor)));
        public float EntitySize = 0.65f, TileSize = 0.92f, PreviewSize = 0.98f;
        public float GridTileSize = 0.96f, FloorBoundaryWidth = 0.04f, MoveAnchorSize = 0.45f;
        public float CameraDepth = -10;
        [Range(0, 31)] public int WorldLayer = 31;
        public Color RoomColor = new Color(0.24f, 0.31f, 0.39f);
        public Color FixedColor = new Color(0.38f, 0.40f, 0.32f);
        public Color CorridorColor = new Color(0.35f, 0.30f, 0.24f);
        public Color MonsterColor = new Color(0.68f, 0.83f, 0.98f);
        public Color TrapColor = new Color(1, 0.72f, 0.35f);
        public Color LootColor = new Color(0.74f, 0.94f, 0.56f);
        public Color ValidColor = new Color(0.45f, 0.92f, 0.75f);
        public Color InvalidColor = new Color(1, 0.47f, 0.48f);
        public Color GridColor = new Color(0.12f, 0.16f, 0.20f);
        public Color FloorBoundaryColor = new Color(0.35f, 0.48f, 0.58f);
        public Color RoomPlacementGridColor = new Color(0.86f, 0.79f, 0.57f);
        public Color EditorGridColor = new Color(0.18f, 0.23f, 0.28f);

        public float Text(DungeonTextSize size) => size == DungeonTextSize.Small ? SmallText :
            size == DungeonTextSize.Large ? LargeText : DefaultText;
        public float PhysicalScale(DungeonTargetPlatform platform, float dpi) =>
            platform == DungeonTargetPlatform.Desktop ? 1 : (dpi > 0 ? dpi : FallbackDpi) /
            (platform == DungeonTargetPlatform.IOS ? IOSPointsPerInch : AndroidBaselineDpi);
        public float MinimumPixels(DungeonTargetPlatform platform, float dpi) =>
            (platform == DungeonTargetPlatform.Android ? AndroidMinimumDp :
             platform == DungeonTargetPlatform.IOS ? IOSMinimumPoints : DesktopMinimumPixels) * PhysicalScale(platform, dpi);
        public float MinimumPanelUnits(DungeonTargetPlatform platform, float dpi, float panelScale) =>
            MinimumPixels(platform, dpi) / Mathf.Max(panelScale, float.Epsilon);
        public float MinimumPanelUnitsFromNativeScale(DungeonTargetPlatform platform, float pixelsPerUnit, float panelScale) =>
            (platform == DungeonTargetPlatform.Android ? AndroidMinimumDp : platform == DungeonTargetPlatform.IOS ?
                IOSMinimumPoints : DesktopMinimumPixels) * pixelsPerUnit / Mathf.Max(panelScale, float.Epsilon);

        // Screen bottom-left coordinates to UI Toolkit top-left, then actual panel units.
        public static Rect SafePanelRect(Rect safeArea, float screenHeight, float panelScale) =>
            new Rect(safeArea.x / panelScale, (screenHeight - safeArea.yMax) / panelScale,
                safeArea.width / panelScale, safeArea.height / panelScale);
    }

    /// <summary>Pure orthographic viewport calculations; device reads live in the component.</summary>
    public sealed class DungeonViewport
    {
        private readonly DungeonPresentationPolicy policy;
        private Rect bounds;
        public Rect ScreenRect { get; private set; }
        public Vector2 Center { get; private set; }
        public float Size { get; private set; }
        public float FitSize { get; private set; }
        public DungeonViewport(DungeonPresentationPolicy policy) { this.policy = policy; }
        public void Configure(Rect floorBounds, Rect screenRect, bool reset)
        {
            bounds = floorBounds; ScreenRect = screenRect;
            float aspect = screenRect.width / Mathf.Max(screenRect.height, 1);
            FitSize = Mathf.Max(policy.MinimumViewSize,
                Mathf.Max(bounds.height, bounds.width / aspect) * 0.5f * policy.FitMargin);
            if (reset) { Center = bounds.center; Size = FitSize; }
            Clamp();
        }
        public Vector2 ScreenToWorld(Vector2 screen)
        {
            float scale = 2 * Size / Mathf.Max(ScreenRect.height, 1);
            return Center + (screen - ScreenRect.center) * scale;
        }
        public void Pan(Vector2 delta) { Center -= delta * (2 * Size / Mathf.Max(ScreenRect.height, 1)); Clamp(); }
        public void Zoom(float ratio, Vector2 anchor)
        {
            if (!float.IsFinite(ratio) || ratio <= 0) return;
            Vector2 before = ScreenToWorld(anchor);
            Size /= ratio; Clamp();
            Center += before - ScreenToWorld(anchor); Clamp();
        }
        public void Reset() { Center = bounds.center; Size = FitSize; Clamp(); }
        public void Focus(Rect geometry)
        {
            float aspect = ScreenRect.width / Mathf.Max(ScreenRect.height, 1);
            Center = geometry.center;
            Size = Mathf.Max(geometry.height, geometry.width / aspect) * 0.5f * policy.FitMargin;
            Clamp();
        }
        private void Clamp()
        {
            Size = Mathf.Clamp(Size, Mathf.Max(policy.MinimumViewSize, FitSize / policy.MaximumZoomFactor), FitSize);
            float halfWidth = Size * ScreenRect.width / Mathf.Max(ScreenRect.height, 1);
            Center = new Vector2(ClampCenter(Center.x, bounds.xMin, bounds.xMax, halfWidth),
                ClampCenter(Center.y, bounds.yMin, bounds.yMax, Size));
        }
        private static float ClampCenter(float value, float min, float max, float half) =>
            max - min <= half * 2 ? (min + max) * 0.5f : Mathf.Clamp(value, min + half, max - half);
    }

    public sealed class DungeonViewportGesture
    {
        private bool active, blocked, dragged, pinched;
        private Vector2 origin, previous;
        private float previousDistance;
        public void Begin(Vector2 point, bool overChrome)
        { active = true; blocked = overChrome; dragged = pinched = false; origin = previous = point; previousDistance = 0; }
        public void Update(DungeonViewport viewport, Vector2 point, Vector2? second, bool secondOverChrome, float tapSlop)
        {
            if (!active) return;
            if (second.HasValue && secondOverChrome) blocked = true;
            if (!blocked)
            {
                if (second.HasValue)
                {
                    float distance = Vector2.Distance(point, second.Value);
                    if (previousDistance > 0) viewport.Zoom(distance / previousDistance, (point + second.Value) * 0.5f);
                    previousDistance = distance; pinched = true;
                }
                else
                {
                    if (Vector2.Distance(origin, point) > tapSlop) dragged = true;
                    if (dragged && !pinched) viewport.Pan(point - previous);
                }
            }
            previous = point;
        }
        public bool End(out Vector2 tap)
        { tap = previous; bool accepted = active && !blocked && !dragged && !pinched; active = false; return accepted; }
        public void Cancel() { active = false; }
    }
}
