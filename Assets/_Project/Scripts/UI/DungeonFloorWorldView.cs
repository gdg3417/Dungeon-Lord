using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DungeonBuilder.M0
{
    /// <summary>Read-only presentation projection; neither a saved edge nor a traversal rule.</summary>
    public readonly struct DungeonConnectionVisual
    {
        public readonly string EdgeId;
        public readonly FloorRouteConnectionKind Kind;
        public readonly TileCoordinate Socket;
        public readonly CardinalOrientation Facing;
        public readonly Vector3 Center;
        public DungeonConnectionVisual(string edgeId, FloorRouteConnectionKind kind, TileCoordinate socket, CardinalOrientation facing, Vector3 center)
        { EdgeId=edgeId; Kind=kind; Socket=socket; Facing=facing; Center=center; }
    }
    /// <summary>Presentation only. Tilemaps and sprite views never supply placement or simulation state.</summary>
    public sealed partial class DungeonFloorWorldView : MonoBehaviour
    {
        private Tilemap rooms, fixedStructures, corridors, grid, invalidRooms, selectedRoom, moveAnchors, constructionPreview, invalidConstruction, perimeter, surrounding;
        private readonly List<SpriteRenderer> fixedPool = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> connectionPool = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> corridorContentPool = new List<SpriteRenderer>();
        private readonly List<DungeonConnectionVisual> connections = new List<DungeonConnectionVisual>();
        public IReadOnlyList<DungeonConnectionVisual> ConnectionVisuals => connections;
        private Dictionary<(string, TileCoordinate), int> roomPassages = new Dictionary<(string, TileCoordinate), int>();
        private readonly Dictionary<(Sprite, Color, float), Tile> cachedTiles = new Dictionary<(Sprite, Color, float), Tile>();
        public int ReconstructionCount { get; private set; }
        private readonly SpriteRenderer[] floorBoundary = new SpriteRenderer[4];
        private Texture2D anchorTexture;
        private Sprite anchorSprite;
        private Texture2D placementGridTexture;
        private Sprite placementGridSprite;
        public Rect LegalBounds { get; private set; }
        public int GridTileCount { get; private set; }
        public TileCoordinate[] MoveGuidanceAnchors { get; private set; } = Array.Empty<TileCoordinate>();
        private DungeonDraftInvalidMovement[] invalidIntents = Array.Empty<DungeonDraftInvalidMovement>();
        private int maximumTiles, maximumGridTiles;
        public int InvalidFootprintTileCount { get; private set; }
        private readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        private readonly List<RoomContentAssignment> identities = new List<RoomContentAssignment>();
        private IReadOnlyDictionary<string, IReadOnlyList<FineCell>> fineContentFootprints;
        private readonly List<(SpriteRenderer Track, SpriteRenderer Fill)> monsterHealthPool =
            new List<(SpriteRenderer Track, SpriteRenderer Fill)>();
        private readonly Dictionary<string, MonsterContinuityRecord> monsterHealthById =
            new Dictionary<string, MonsterContinuityRecord>(StringComparer.Ordinal);
        private MonsterContinuityState displayedMonsterHealth;
        private int displayedHealthGeometry = -1;
        private int monsterHealthCount;
        private bool liveHealthVisible = true;
        private SavedSpatialFloor floor;
        private ProductionSpatialContentSnapshot production;
        private DungeonPresentationPolicy policy;
        private RoomContentSpatialOccupancySnapshot occupancy;
        private Sprite sprite;
        private readonly List<Tile> ownedTiles = new List<Tile>();
        private Tile roomSelectionTile, invalidIntentTile, moveAnchorTile;
        private SpriteRenderer highlight;
        public Rect Bounds { get; private set; }
        public bool GridVisible => grid != null && grid.gameObject.activeSelf;
        public int ConstructionPreviewTileCount { get; private set; }
        private Tilemap roomPlacementGrid;
        public int RoomPlacementGridTileCount { get; private set; }
        public string RoomPlacementGridTarget { get; private set; }
        public string FloorInstanceId => floor?.FloorInstanceId;

        public void Initialize(DungeonPresentationPolicy policy)
        {
            this.policy = policy;
            sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width,
                Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f), Texture2D.whiteTexture.width);
            gameObject.AddComponent<Grid>();
            rooms = Layer("Rooms", 0); fixedStructures = Layer("Fixed", 0);
            corridors = Layer("Corridors", 0); grid = Layer("EditorGrid", -1);
            // Floor grid stays behind textures; only the current content target gets an overlay.
            roomPlacementGrid = Layer("RoomPlacementGrid", 1);
            perimeter = Layer("StonePerimeter", 2); surrounding = Layer("Surrounding", -3);
            invalidRooms = Layer("InvalidRoomIntents", 1); selectedRoom = Layer("RoomSelection", 2);
            moveAnchors = Layer("MoveAnchors", 3);
            constructionPreview = Layer("ConstructionPreview", 2); invalidConstruction = Layer("InvalidConstructionIntents", 1);
            for (int i = 0; i < floorBoundary.Length; i++) floorBoundary[i] = Entity("FloorBoundary" + i, -1);
            // A hollow diamond carries target meaning independently of marker color.
            anchorTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color[32 * 32];
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            {
                float distance = Mathf.Abs(x - 15.5f) + Mathf.Abs(y - 15.5f);
                pixels[y * 32 + x] = distance >= 11 && distance <= 15 ? Color.white : Color.clear;
            }
            anchorTexture.SetPixels(pixels); anchorTexture.Apply();
            anchorSprite = Sprite.Create(anchorTexture, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 32);
            // The overview art has a one-pixel outline. A policy-width hollow overlay remains
            // legible on masonry at room focus without painting over the cell interior.
            placementGridTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y=0;y<32;y++) for (int x=0;x<32;x++)
                pixels[y*32+x] = Mathf.Min(x+.5f,y+.5f,31.5f-x,31.5f-y)/32 < policy.FloorBoundaryWidth ? Color.white : Color.clear;
            placementGridTexture.SetPixels(pixels); placementGridTexture.Apply();
            placementGridSprite = Sprite.Create(placementGridTexture, new Rect(0,0,32,32), new Vector2(.5f,.5f),32);
            highlight = Entity("Selection", 3);
            if (policy.Visuals != null) highlight.sprite = policy.Visuals.Selection;
            ClearPreview();
        }
        private Tilemap Layer(string name, int order)
        {
            var child = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            child.layer = gameObject.layer;
            child.transform.SetParent(transform, false);
            child.GetComponent<TilemapRenderer>().sortingOrder = order;
            if (policy.Visuals?.Plain != null) child.GetComponent<TilemapRenderer>().sharedMaterial = policy.Visuals.Plain;
            return child.GetComponent<Tilemap>();
        }
        private SpriteRenderer Entity(string name, int order)
        {
            var child = new GameObject(name, typeof(SpriteRenderer)); child.transform.SetParent(transform, false);
            child.layer = gameObject.layer;
            var renderer = child.GetComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.sortingOrder = order;
            // The material that Unity gives by itself can show the picture of another one after a change.
            if (policy.Visuals?.Plain != null) renderer.sharedMaterial = policy.Visuals.Plain;
            return renderer;
        }
        private Tile Tile(Color color, float size, Sprite art = null)
        {
            var key = (art != null ? art : sprite, color, size);
            if (cachedTiles.TryGetValue(key, out var cached)) return cached;
            var tile = ScriptableObject.CreateInstance<Tile>(); tile.sprite = key.Item1; tile.color = color;
            tile.transform = Matrix4x4.Scale(new Vector3(size, size, 1)); ownedTiles.Add(tile); cachedTiles.Add(key,tile); return tile;
        }
        public void Render(SavedSpatialFloor selected, ProductionSpatialContentSnapshot production,
            RoomContentSpatialOccupancySnapshot occupancy, int maximumTiles, int maximumGridTiles, bool edit)
        {
            using var measurement = ForegroundQualificationMetrics.Measure(ForegroundQualificationMetrics.Area.WorldRender);
            ReconstructionCount++;
            HideReplay();
            ClearFigures(); ClearLive();
            floor = selected; this.production = production; this.occupancy = occupancy;
            fineContentFootprints = null;
            fineWalkers = null;
            this.maximumTiles = maximumTiles; invalidIntents = Array.Empty<DungeonDraftInvalidMovement>(); invalidRooms.ClearAllTiles(); InvalidFootprintTileCount = 0;
            this.maximumGridTiles = maximumGridTiles;
            rooms.ClearAllTiles(); fixedStructures.ClearAllTiles(); corridors.ClearAllTiles(); grid.ClearAllTiles();
            ClearMoveGuidance(); GridTileCount = 0;
            perimeter.ClearAllTiles(); surrounding.ClearAllTiles(); identities.Clear();
            roomPassages.Clear();
            replayOccupiedRegions.Clear(); replayLocationRegions.Clear();
            ClearPreview();
            foreach (var view in pool) view.gameObject.SetActive(false);
            foreach (var view in fixedPool) view.gameObject.SetActive(false);
            foreach (var view in connectionPool) view.gameObject.SetActive(false);
            foreach (var view in corridorContentPool) view.gameObject.SetActive(false);
            connections.Clear();
            if (selected == null) { Bounds = LegalBounds = new Rect(0, 0, 1, 1); SetEdit(false); return; }
            var art = policy.Visuals;
            roomSelectionTile = Tile(policy.ValidColor, policy.TileSize,art?.Selection); invalidIntentTile = Tile(policy.InvalidColor, policy.TileSize,art?.Invalid);
            moveAnchorTile = Tile(policy.ValidColor, policy.MoveAnchorSize,art != null ? art.Anchor : anchorSprite);
            var limits = new SpatialValidationWorkloadLimits(maximumTiles);
            var catalog = production.Catalog;
            var visible = new HashSet<TileCoordinate>();
            var roomFootprints = new Dictionary<string, HashSet<TileCoordinate>>(StringComparer.Ordinal);
            foreach (RoomSpatialInstance room in selected.Layout.Rooms)
            {
                var definition = catalog.Rooms.Single(d => d.RoomDefinitionId == room.RoomDefinitionId);
                if (definition.TryResolveGrossTiles(room.Anchor, room.Orientation, limits, out var footprint))
                {
                    roomFootprints.Add(room.RoomInstanceId, new HashSet<TileCoordinate>(footprint.OccupiedTiles));
                    foreach (var cell in footprint.OccupiedTiles)
                    {
                        var surface = art != null ? art.RoomStone[(int)((Math.Abs((long)cell.X)+Math.Abs((long)cell.Y))%art.RoomStone.Length)] : null;
                        Draw(rooms,new[] {cell},Tile(art != null ? Color.white : policy.RoomColor,policy.TileSize,surface),visible);
                    }
                }
            }
            Tile fixedTile = Tile(art != null ? Color.white : policy.FixedColor, policy.TileSize,art?.RoomStone[0]);
            int fixedIndex=0;
            foreach (SavedFixedSpatialStructure value in selected.FixedStructures)
            {
                var definition = production.Catalog.FixedStructures.Single(d => d.StructureDefinitionId == value.FixedStructureDefinitionId);
                if (TileFootprintResolver.TryResolveRectangle(definition.GrossFootprint, value.Anchor,
                    value.Orientation, limits, out var footprint))
                {
                    roomFootprints.Add(value.FixedStructureInstanceId, new HashSet<TileCoordinate>(footprint.OccupiedTiles));
                    Draw(fixedStructures, footprint.OccupiedTiles, fixedTile, visible);
                    if (art != null)
                    {
                        if (fixedIndex==fixedPool.Count) fixedPool.Add(Entity("FixedIdentity",2));
                        var view=fixedPool[fixedIndex++]; view.gameObject.SetActive(true);
                        view.sprite=value.Kind==FixedSpatialStructureKind.Entrance ? art.Entrance : art.Terminal;
                        var cells=footprint.OccupiedTiles;
                        view.transform.localPosition=new Vector3((cells.Min(t=>t.X)+cells.Max(t=>t.X)+1)*.5f,(cells.Min(t=>t.Y)+cells.Max(t=>t.Y)+1)*.5f);
                        float size=Mathf.Min(cells.Max(t=>t.X)-cells.Min(t=>t.X)+1,cells.Max(t=>t.Y)-cells.Min(t=>t.Y)+1);
                        view.transform.localScale=new Vector3(size,size,1); view.color=Color.white;
                    }
                }
            }
            Tile corridorTile = Tile(art != null ? Color.white : policy.CorridorColor, policy.TileSize,art?.Corridor);
            foreach (FloorRouteEdge edge in selected.Layout.Edges)
                if (edge.CorridorTiles != null) Draw(corridors, edge.CorridorTiles, corridorTile, visible);
            // Canonical tile centers are integer cells plus one half presentation unit.
            Bounds = visible.Count == 0 ? new Rect(0, 0, 1, 1) : new Rect(visible.Min(t => t.X), visible.Min(t => t.Y),
                visible.Max(t => t.X) - visible.Min(t => t.X) + 1, visible.Max(t => t.Y) - visible.Min(t => t.Y) + 1);
            CacheReplayRegions(roomFootprints,visible);
            var configured = production.Catalog.Floors.Single(d => d.FloorDefinitionId == selected.FloorDefinitionId && d.FloorIndex == selected.FloorIndex).Bounds;
            if (configured == null || !configured.IsValid || maximumGridTiles <= 0 || configured.TileCount > maximumGridTiles)
                throw new InvalidOperationException(StructuralEditService.WorkloadReason);
            LegalBounds = new Rect(configured.Minimum.X, configured.Minimum.Y, configured.Width, configured.Height);
            if (art != null)
            {
                var rock=Tile(Color.white,1,art.Surrounding);
                for(long x=configured.Minimum.X;x<(long)configured.Minimum.X+configured.Width;x++)
                    for(long y=configured.Minimum.Y;y<(long)configured.Minimum.Y+configured.Height;y++)
                        surrounding.SetTile(new Vector3Int((int)x,(int)y,0),rock);
                // Low stone lips follow only exposed edges of existing constructed cells.
                // Adjacent rooms, fixed structures and authored corridors retain open visual joins.
                foreach(var cell in visible)
                {
                    int mask=0;
                    if(!visible.Contains(new TileCoordinate(cell.X,cell.Y+1))) mask|=1;
                    if(!visible.Contains(new TileCoordinate(cell.X+1,cell.Y))) mask|=2;
                    if(!visible.Contains(new TileCoordinate(cell.X,cell.Y-1))) mask|=4;
                    if(!visible.Contains(new TileCoordinate(cell.X-1,cell.Y))) mask|=8;
                    if(mask!=0) perimeter.SetTile(new Vector3Int(cell.X,cell.Y,0),Tile(Color.white,1,art.Boundaries[mask]));
                }
                // Individual stone lips distinguish touching rooms. Only saved graph edges expose
                // passages at authored, transformed sockets; this projection supplies no routing rules.
                roomPassages = RoomPassages(selected, catalog);
                foreach (var room in roomFootprints)
                    foreach (var cell in room.Value)
                    {
                        int mask = ExposedEdges(cell, room.Value);
                        if (roomPassages.TryGetValue((room.Key, cell), out int open)) mask &= ~open;
                        perimeter.SetTile(new Vector3Int(cell.X, cell.Y, 0), mask == 0 ? null : Tile(Color.white, 1, art.Boundaries[mask]));
                    }
                RenderCorridorBoundaries(selected, catalog, art.Boundaries);
                for (int i=0;i<connections.Count;i++)
                {
                    if(i==connectionPool.Count) connectionPool.Add(Entity("SavedConnectionThreshold",4));
                    var connection=connections[i]; var view=connectionPool[i]; view.gameObject.SetActive(true);
                    view.sprite=connection.Kind==FloorRouteConnectionKind.DirectDoorway ? art.DoorwayThreshold : art.CorridorThreshold;
                    view.transform.localPosition=connection.Center;
                    view.transform.localRotation=Quaternion.Euler(0,0,-90*(int)connection.Facing);
                    view.transform.localScale=Vector3.one; view.color=Color.white;
                }
            }
            if (edit)
            {
                Tile gridTile = Tile(art != null ? Color.white : policy.EditorGridColor, policy.GridTileSize,art?.Grid);
                for (long x = configured.Minimum.X; x < (long)configured.Minimum.X + configured.Width; x++)
                    for (long y = configured.Minimum.Y; y < (long)configured.Minimum.Y + configured.Height; y++)
                    { grid.SetTile(new Vector3Int((int)x, (int)y, 0), gridTile); GridTileCount++; }
                Bounds = LegalBounds;
                DrawBoundary();
            }
            foreach (RoomContentAssignment assignment in CanonicalSpatialSaveContracts.CanonicalOrderAssignments(selected.RoomContents.Assignments))
            {
                if (!Position(assignment, assignment.RoomLocalPosition, out var tile)) continue;
                int index = identities.Count; if (index == pool.Count) pool.Add(Entity("Content", 2));
                var view = pool[index]; identities.Add(assignment); view.gameObject.SetActive(true);
                view.transform.localPosition = new Vector3(tile.X + 0.5f, tile.Y + 0.5f);
                bool trap = assignment.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId;
                bool loot = assignment.CategoryId == CanonicalSpatialSaveContracts.LootNodeCategoryId;
                view.sprite=art != null ? art.Resolve(assignment.CategoryId,Look(assignment)) : sprite;
                view.transform.localScale = new Vector3(policy.EntitySize, policy.EntitySize * (art == null && loot ? 0.55f : 1), 1);
                view.transform.localRotation = Quaternion.Euler(0, 0, art == null && trap ? 45 : 0);
                view.color = art != null ? Color.white : trap ? policy.TrapColor : loot ? policy.LootColor : policy.MonsterColor;
            }
            SetEdit(edit);
        }
        // A monster looks like its class.
        private string Look(RoomContentAssignment item) =>
            monsterHealthById.TryGetValue(item.AssignmentId, out var record) ? record.ProfileOf(item.OptionId) :
            draftedMonsters?.Records.FirstOrDefault(drafted => drafted.AssignmentId == item.AssignmentId)?.ProfileOf(item.OptionId) ?? item.OptionId;

        internal void PresentFineContents(IReadOnlyDictionary<string, IReadOnlyList<FineCell>> footprints)
        {
            fineContentFootprints = footprints;
            fineWalkers = null;
            if (footprints == null) return;
            for (int i = 0; i < identities.Count; i++)
                if (footprints.TryGetValue(identities[i].AssignmentId, out var cells))
                    ShowItem(pool[i], identities[i].AssignmentId, identities[i].CategoryId, Look(identities[i]), cells);
            PlaceMonsterHealth();
        }

        // Monsters on their way back to their posts, on a floor without adventurers. Everybody else is drawn at the post.
        private IReadOnlyDictionary<string, FineCell[]> fineWalkers;

        internal void PresentFineWalkers(IReadOnlyDictionary<string, FineCell[]> walkers)
        {
            if (walkers?.Count == 0) walkers = null;
            if (ReferenceEquals(fineWalkers, walkers) || fineContentFootprints == null || floor == null) return;
            for (int i = 0; i < identities.Count; i++)
            {
                string id = identities[i].AssignmentId;
                FineCell[] cells = null;
                bool walks = walkers != null && walkers.TryGetValue(id, out cells);
                if (!walks && (fineWalkers == null || !fineWalkers.ContainsKey(id))) continue;
                if (!fineContentFootprints.TryGetValue(id, out var post)) continue;
                ShowItem(pool[i], id, identities[i].CategoryId, Look(identities[i]), walks ? cells : post);
            }
            fineWalkers = walkers;
            PlaceMonsterHealth();
        }

        internal RoomContentAssignment SelectFineRoomContent(Vector2 point)
        {
            if (fineContentFootprints == null) return null;
            var cell = new FineCell(Mathf.FloorToInt(point.x * FineProjection.Scale), Mathf.FloorToInt(point.y * FineProjection.Scale));
            return identities.FirstOrDefault(item => fineContentFootprints.TryGetValue(item.AssignmentId, out var cells) && cells.Contains(cell));
        }

        internal CorridorContentAssignment SelectFineCorridorContent(Vector2 point, IEnumerable<CorridorContentAssignment> contents)
        {
            if (fineContentFootprints == null) return null;
            var cell = new FineCell(Mathf.FloorToInt(point.x * FineProjection.Scale), Mathf.FloorToInt(point.y * FineProjection.Scale));
            return contents.FirstOrDefault(item => item.FloorInstanceId == FloorInstanceId &&
                fineContentFootprints.TryGetValue(item.AssignmentId, out var cells) && cells.Contains(cell));
        }

        internal void SelectFineContentFootprint(string assignment)
        {
            if (fineContentFootprints != null && fineContentFootprints.TryGetValue(assignment, out var cells))
                PresentFinePlacementPreview(FloorInstanceId, cells, policy.SelectionColor, beneath: true); // What is selected can still be seen.
        }

        private static Vector3 FineContentCenter(IReadOnlyList<FineCell> cells) =>
            new Vector3((cells.Min(cell => cell.X) + cells.Max(cell => cell.X) + 1f) * .5f / FineProjection.Scale,
                (cells.Min(cell => cell.Y) + cells.Max(cell => cell.Y) + 1f) * .5f / FineProjection.Scale);

        internal void PresentCorridorContents(IEnumerable<CorridorContentAssignment> assignments, TrapApparatusState state)
        {
            int index = 0;
            var art = policy.Visuals;
            foreach (var assignment in assignments.Where(value => value.FloorInstanceId == FloorInstanceId))
            {
                if (index == corridorContentPool.Count) corridorContentPool.Add(Entity("CorridorContent", 2));
                var view = corridorContentPool[index++];
                bool trap = assignment.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId;
                view.sprite = art?.Resolve(assignment.CategoryId, assignment.OptionId) ?? sprite;
                view.transform.localPosition = new Vector3(assignment.Tile.X + .5f, assignment.Tile.Y + .5f);
                view.transform.localScale = Vector3.one * policy.EntitySize;
                view.gameObject.SetActive(true);
                if (fineContentFootprints != null && fineContentFootprints.TryGetValue(assignment.AssignmentId, out var cells))
                {
                    trapState = state;
                    ShowItem(view, assignment.AssignmentId, assignment.CategoryId, assignment.OptionId, cells);
                    continue;
                }
                view.transform.localRotation = Quaternion.Euler(0, 0, art == null && trap ? 45 : 0);
                var color = art != null ? Color.white : trap ? policy.TrapColor : policy.LootColor;
                if (trap && state?.Contains(assignment.AssignmentId) == true && !state.IsReady(assignment.AssignmentId))
                    color.a *= .55f;
                view.color = color;
            }
            for (; index < corridorContentPool.Count; index++)
            {
                corridorContentPool[index].gameObject.SetActive(false);
                if (figures.TryGetValue(corridorContentPool[index], out var gone)) Draw(gone);
            }
        }
        private static readonly TileCoordinate[] BoundarySteps = {
            new TileCoordinate(0,1), new TileCoordinate(1,0), new TileCoordinate(0,-1), new TileCoordinate(-1,0) };
        private static int ExposedEdges(TileCoordinate cell, HashSet<TileCoordinate> footprint)
        {
            int mask = 0;
            for (int i = 0; i < BoundarySteps.Length; i++)
                if (!footprint.Contains(new TileCoordinate(cell.X + BoundarySteps[i].X, cell.Y + BoundarySteps[i].Y))) mask |= 1 << i;
            return mask;
        }
        private void RenderCorridorBoundaries(SavedSpatialFloor selected, SpatialContentCatalog catalog, Sprite[] boundaries)
        {
            foreach (var edge in selected.Layout.Edges.Where(e => e.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor))
            {
                var tiles = new HashSet<TileCoordinate>(edge.CorridorTiles ?? Array.Empty<TileCoordinate>());
                if (tiles.Count == 0) continue;
                if (edge.AuthoredGeometry != null)
                {
                    if (!edge.AuthoredGeometry.TryResolve(selected, edge, catalog, out _, out _, out var passage)) continue;
                    // One open face at each step in the captured passage, even when two
                    // nonconsecutive sections of this same edge touch.
                    var closed = tiles.ToDictionary(tile => tile, _ => 15);
                    for (int i = 1; i < passage.Length; i++)
                    {
                        if (!AuthoredRouteGeometry.TryFacing(passage[i - 1], passage[i], out var facing)) continue;
                        Open(passage[i - 1], (int)facing);
                        Open(passage[i], ((int)facing + 2) % BoundarySteps.Length);
                    }
                    foreach (var cell in tiles) SetWall(cell, closed[cell]);

                    void Open(TileCoordinate cell, int facing)
                    {
                        if (closed.TryGetValue(cell, out int mask)) closed[cell] = mask & ~(1 << facing);
                    }
                }
                else
                {
                    // An inferred straight edge has no internal side contacts. Use only
                    // the already resolved thresholds to open its boundary to a room.
                    var openings = connections.Where(c => c.EdgeId == edge.EdgeId).ToArray();
                    foreach (var cell in tiles)
                    {
                        int mask = ExposedEdges(cell, tiles);
                        foreach (var opening in openings)
                            if (AuthoredRouteGeometry.TryFacing(opening.Socket, cell, out var facing) &&
                                facing == opening.Facing) mask &= ~(1 << (((int)facing + 2) % BoundarySteps.Length));
                        SetWall(cell, mask);
                    }
                }
            }

            void SetWall(TileCoordinate cell, int mask)
            {
                perimeter.SetTile(new Vector3Int(cell.X, cell.Y, 0), mask == 0 ? null : Tile(Color.white, 1, boundaries[mask]));
            }
        }

        private Dictionary<(string, TileCoordinate), int> RoomPassages(SavedSpatialFloor floor, SpatialContentCatalog catalog)
        {
            var result = new Dictionary<(string, TileCoordinate), int>();
            var sockets = new Dictionary<string, (string room, TileCoordinate tile, int direction, TileCoordinate local, string id)[]>(StringComparer.Ordinal);
            foreach (var node in floor.Layout.Nodes)
            {
                TileCoordinate anchor; CardinalOrientation orientation;
                RectangularFootprintDefinition footprint; SpatialConnectionPointDefinition[] points;
                string roomId = null;
                if (node.Kind == FloorRouteNodeKind.Room)
                {
                    var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == node.RoomInstanceId);
                    var definition = catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId);
                    roomId = room.RoomInstanceId; anchor = room.Anchor; orientation = room.Orientation;
                    footprint = definition.GrossFootprint; points = definition.ConnectionPoints;
                }
                else
                {
                    var kind = node.Kind == FloorRouteNodeKind.Entrance ? FixedSpatialStructureKind.Entrance : FixedSpatialStructureKind.CompletionTerminal;
                    if (node.Kind != FloorRouteNodeKind.Entrance && node.Kind != FloorRouteNodeKind.Completion) continue;
                    var value = floor.FixedStructures.SingleOrDefault(s => s.Kind == kind);
                    if (value == null) continue;
                    var definition = catalog.FixedStructures.Single(d => d.StructureDefinitionId == value.FixedStructureDefinitionId);
                    roomId = value.FixedStructureInstanceId;
                    anchor = value.Anchor; orientation = value.Orientation; footprint = definition.GrossFootprint; points = definition.ConnectionPoints;
                }
                sockets[node.NodeId] = points.Select(point => {
                    var offset = StructuralEditService.TransformConnectionPointOffset(point.Offset, orientation, footprint);
                    return (roomId, new TileCoordinate(anchor.X + offset.X, anchor.Y + offset.Y), (int)StructuralEditService.Rotate(point.Facing, orientation), point.Offset, point.ConnectionPointId);
                }).ToArray();
            }
            void Open((string room, TileCoordinate tile, int direction, TileCoordinate local, string id) socket)
            {
                if (socket.room == null) return;
                var key = (socket.room, socket.tile); result.TryGetValue(key, out int mask); result[key] = mask | (1 << socket.direction);
            }
            TileCoordinate Next((string room, TileCoordinate tile, int direction, TileCoordinate local, string id) socket) =>
                new TileCoordinate(socket.tile.X + BoundarySteps[socket.direction].X, socket.tile.Y + BoundarySteps[socket.direction].Y);
            void Threshold(FloorRouteEdge edge,(string room, TileCoordinate tile, int direction, TileCoordinate local, string id) socket)
            {
                var step=BoundarySteps[socket.direction];
                connections.Add(new DungeonConnectionVisual(edge.EdgeId,edge.ConnectionKind,socket.tile,(CardinalOrientation)socket.direction,
                    new Vector3(socket.tile.X+.5f+step.X*.5f,socket.tile.Y+.5f+step.Y*.5f,0)));
            }
            foreach (var edge in floor.Layout.Edges.OrderBy(e=>e.EdgeId,StringComparer.Ordinal))
            {
                sockets.TryGetValue(edge.SourceNodeId, out var source); sockets.TryGetValue(edge.DestinationNodeId, out var destination);
                if (edge.AuthoredGeometry != null)
                {
                    if (!edge.AuthoredGeometry.TryResolve(floor, edge, catalog, out var from, out var to, out _)) continue;
                    var first = source.Single(s => s.id == from.Id);
                    Open(first);
                    Threshold(edge, first);
                    if (to.Id != null)
                    {
                        var last = destination.Single(s => s.id == to.Id);
                        Open(last);
                        if (edge.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor) Threshold(edge, last);
                    }
                    continue;
                }
                // Reuse the gameplay's read-only saved-edge adapter, which rejects alternate paths
                // and ambiguous endpoint sockets. Rendering cannot authorize a connection.
                bool resolved = StructuralRenovationService.TryResolveSavedConnection(floor, edge, catalog, out var sourceLocal, out var destinationLocal);
                bool branch = edge.Classification == RouteClassification.Optional &&
                    OptionalBranchGeometry.IsPersistedBranchGeometryValid(floor, edge, catalog);
                if (!resolved && !branch) continue;
                source = source?.Where(s => !RoomSpatialDefinition.IsExplicitPerimeterOpening(s.id)).ToArray();
                destination = destination?.Where(s => !RoomSpatialDefinition.IsExplicitPerimeterOpening(s.id)).ToArray();
                if(resolved)
                {
                    source=source?.Where(s=>s.local.Equals(sourceLocal)).ToArray();
                    destination=destination?.Where(s=>s.local.Equals(destinationLocal)).ToArray();
                }
                if (edge.ConnectionKind == FloorRouteConnectionKind.DirectDoorway && source != null && destination != null)
                {
                    foreach (var a in source) foreach (var b in destination)
                        if (Next(a).Equals(b.tile) && Next(b).Equals(a.tile)) { Open(a); Open(b); Threshold(edge,a); }
                }
                else if (edge.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor && edge.Footprint?.OccupiedTiles != null)
                {
                    var path = new HashSet<TileCoordinate>(edge.Footprint.OccupiedTiles);
                    foreach (var endpoint in new[] {source, destination})
                        if (endpoint != null) foreach (var socket in endpoint) if (path.Contains(Next(socket))) { Open(socket); Threshold(edge,socket); }
                }
            }
            return result;
        }
        private static void Draw(Tilemap map, IEnumerable<TileCoordinate> tiles, Tile tile, HashSet<TileCoordinate> visible)
        { foreach (var cell in tiles) { map.SetTile(new Vector3Int(cell.X, cell.Y, 0), tile); visible.Add(cell); } }
        private bool Position(RoomContentAssignment assignment, TileCoordinate local, out TileCoordinate tile)
        {
            var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == assignment.RoomInstanceId);
            var definition = production.Catalog.Rooms.Single(d => d.RoomDefinitionId == room.RoomDefinitionId);
            return RoomLocalCoordinateTransform.TryToFloor(local, definition.GrossFootprint, room.Anchor, room.Orientation, out tile);
        }
        public RoomContentAssignment Select(TileCoordinate cell)
        {
            foreach (var assignment in identities)
                if (RoomContentSpatialOccupancyAuthority.TryResolve(occupancy, assignment.CategoryId, assignment.OptionId, out var rule))
                    foreach (var offset in rule.OccupiedTileOffsets)
                        if (Position(assignment, new TileCoordinate(assignment.RoomLocalPosition.X + offset.X,
                            assignment.RoomLocalPosition.Y + offset.Y), out var tile) && tile.Equals(cell)) return assignment;
            return null;
        }

        internal RoomContentAssignment MonsterSpriteAt(Vector2 point, out Vector2 center)
        {
            for (int i = identities.Count - 1; i >= 0; i--)
            {
                if (identities[i].CategoryId != CanonicalSpatialSaveContracts.MonsterCategoryId) continue;
                var bounds = pool[i].bounds;
                if (!Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y).Contains(point)) continue;
                center = figures.ContainsKey(pool[i]) ? (Vector2)bounds.center : (Vector2)pool[i].transform.localPosition;
                return identities[i];
            }
            center = default;
            return null;
        }

        // What a monster is that exists only in the draft. All others show what they are in the running dungeon.
        private MonsterContinuityState draftedMonsters;

        internal void PresentLiveMonsterHealth(MonsterContinuityState state, MonsterRecoveryRules rules, MonsterContinuityState drafted = null)
        {
            bool same = ReferenceEquals(state, displayedMonsterHealth) && ReferenceEquals(drafted, draftedMonsters);
            if (same && displayedHealthGeometry == ReconstructionCount) return;
            displayedHealthGeometry = ReconstructionCount;
            if (!same)
            {
                displayedMonsterHealth = state; draftedMonsters = drafted;
                monsterHealthById.Clear();
                if (state != null)
                    foreach (var record in state.Records) monsterHealthById.Add(record.AssignmentId, record);
                for (int i = 0; i < identities.Count; i++)
                    if (figures.TryGetValue(pool[i], out var figure) && figure.Assignment == identities[i].AssignmentId && figure.Option != Look(identities[i]))
                    { figure.Option = Look(identities[i]); Draw(figure); }
            }
            healthRules = rules;
            PlaceMonsterHealth();
        }

        private MonsterRecoveryRules healthRules;

        private void PlaceMonsterHealth()
        {
            var rules = healthRules;
            monsterHealthCount = 0;
            if (rules != null)
                for (int i = 0; i < identities.Count; i++)
                {
                    var assignment = identities[i];
                    if (!monsterHealthById.TryGetValue(assignment.AssignmentId, out var record)) continue;
                    bool exact = figures.TryGetValue(pool[i], out var figure);
                    if (exact && (!pool[i].enabled || figure.Marker && record.Health >= rules.MaximumHealth(assignment.OptionId, record))) continue;
                    if (monsterHealthCount == monsterHealthPool.Count)
                        monsterHealthPool.Add((Entity("MonsterHealthTrack", 4), Entity("MonsterHealthFill", 5)));
                    var bar = monsterHealthPool[monsterHealthCount++];
                    var body = pool[i];
                    float fraction = (float)record.Health / rules.MaximumHealth(assignment.OptionId, record);
                    if (exact) { PlaceBar(bar, figure, fraction, record.RevivalRequired ? policy.InvalidColor : policy.ValidColor); continue; }
                    const float height = .09f, inset = .02f;
                    const float width = .62f;
                    bar.Track.transform.localPosition = body.transform.localPosition +
                        new Vector3(0, body.sprite.bounds.extents.y * body.transform.localScale.y + .10f);
                    bar.Track.transform.localScale = new Vector3(width, height, 1);
                    bar.Track.color = policy.GridColor;
                    float filled = (width - 2 * inset) * fraction;
                    bar.Fill.transform.localPosition = bar.Track.transform.localPosition + new Vector3(-width / 2 + inset + filled / 2, 0);
                    bar.Fill.transform.localScale = new Vector3(filled, height - inset, 1);
                    bar.Fill.color = record.RevivalRequired ? policy.InvalidColor : policy.ValidColor;
                }
            UpdateMonsterHealthVisibility();
        }

        private void SetLiveMonsterHealthVisible(bool visible)
        {
            if (liveHealthVisible == visible) return;
            liveHealthVisible = visible;
            UpdateMonsterHealthVisibility();
        }

        private void UpdateMonsterHealthVisibility()
        {
            for (int i = 0; i < monsterHealthPool.Count; i++)
            {
                var bar = monsterHealthPool[i];
                bool visible = liveHealthVisible && i < monsterHealthCount;
                bar.Track.gameObject.SetActive(visible);
                bar.Fill.gameObject.SetActive(visible && bar.Fill.transform.localScale.x > 0);
            }
        }
        public void PresentRoomIntents(DungeonDraftInvalidMovement[] values)
        {
            invalidIntents = (values ?? Array.Empty<DungeonDraftInvalidMovement>()).Where(v => v.FloorInstanceId == floor?.FloorInstanceId)
                .OrderBy(v => v.RoomInstanceId, StringComparer.Ordinal).ToArray();
            invalidRooms.ClearAllTiles();
            InvalidFootprintTileCount = 0;
            if (floor == null || invalidIntents.Length == 0) return;
            var tile = invalidIntentTile;
            var cells = new HashSet<TileCoordinate>();
            foreach (var value in invalidIntents)
                foreach (var cell in Footprint(value.RoomDefinitionId, value.RequestedAnchor, value.Orientation))
                    if (cells.Add(cell))
                    {
                        invalidRooms.SetTile(new Vector3Int(cell.X, cell.Y, 0), tile);
                        float minX = Mathf.Min(Bounds.xMin, cell.X), minY = Mathf.Min(Bounds.yMin, cell.Y);
                        Bounds = Rect.MinMaxRect(minX, minY, Mathf.Max(Bounds.xMax, cell.X + 1f), Mathf.Max(Bounds.yMax, cell.Y + 1f));
                    }
            InvalidFootprintTileCount = cells.Count;
        }
        private TileCoordinate[] Footprint(string definitionId, TileCoordinate anchor, CardinalOrientation orientation)
        {
            var definition = production.Catalog.Rooms.Single(d => d.RoomDefinitionId == definitionId);
            return definition.TryResolveGrossTiles(anchor, orientation, new SpatialValidationWorkloadLimits(maximumTiles), out var footprint)
                ? footprint.OccupiedTiles : Array.Empty<TileCoordinate>();
        }
        // Interaction precedence: exact content occupancy, then invalid room attempt, then
        // valid room footprint. Room ties resolve by ordinal stable identity, never objects.
        public string SelectRoom(TileCoordinate cell, bool movableOnly = true)
        {
            if (floor == null) return null;
            foreach (var value in invalidIntents)
                if (Footprint(value.RoomDefinitionId, value.RequestedAnchor, value.Orientation).Contains(cell)) return value.RoomInstanceId;
            foreach (var room in floor.Layout.Rooms.OrderBy(r => r.RoomInstanceId, StringComparer.Ordinal))
            {
                var semantics = floor.RoomContents.RoomSemantics.SingleOrDefault(s => s.RoomInstanceId == room.RoomInstanceId);
                if (movableOnly && (semantics == null || semantics.LegacyRoomOriginKind == LegacyRoomOriginKind.ImplicitCompatibilityContainer)) continue;
                var node = floor.Layout.Nodes.Single(n => n.RoomInstanceId == room.RoomInstanceId);
                if (movableOnly && (!floor.Layout.Edges.Any(e => e.Classification == RouteClassification.Required && e.DestinationNodeId == node.NodeId) ||
                    !floor.Layout.Edges.Any(e => e.Classification == RouteClassification.Required && e.SourceNodeId == node.NodeId))) continue;
                if (Footprint(room.RoomDefinitionId, room.Anchor, room.Orientation).Contains(cell)) return room.RoomInstanceId;
            }
            return null;
        }
        public string SelectCorridor(TileCoordinate cell) => floor?.Layout.Edges.Where(e=>e.CorridorTiles?.Contains(cell)==true)
            .OrderBy(e=>e.EdgeId,StringComparer.Ordinal).Select(e=>e.EdgeId).FirstOrDefault();
        public string SelectContentRoom(TileCoordinate cell) => floor?.Layout.Rooms
            .Where(r => floor.RoomContents.RoomSemantics.Any(s => s.RoomInstanceId == r.RoomInstanceId &&
                s.LegacyRoomOriginKind != LegacyRoomOriginKind.ImplicitCompatibilityContainer))
            .OrderBy(r => r.RoomInstanceId, StringComparer.Ordinal)
            .FirstOrDefault(r => Footprint(r.RoomDefinitionId, r.Anchor, r.Orientation).Contains(cell))?.RoomInstanceId;
        public void SelectRoomFootprint(string roomId)
        {
            selectedRoom.ClearAllTiles(); if (roomId == null || floor == null) return;
            // The attempted footprint already identifies an invalid selected room. Do not
            // paint its last valid projection over the invalid overlap being corrected.
            if (invalidIntents.Any(value => value.RoomInstanceId == roomId)) return;
            var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == roomId);
            SelectFootprint(Footprint(room.RoomDefinitionId,room.Anchor,room.Orientation),roomId);
        }
        internal void SelectFixedStructureFootprint(string id)
        {
            selectedRoom.ClearAllTiles();
            if (!TryRouteLocationBounds(id, out var bounds)) return;
            var cells = from x in Enumerable.Range(Mathf.RoundToInt(bounds.xMin), Mathf.RoundToInt(bounds.width))
                        from y in Enumerable.Range(Mathf.RoundToInt(bounds.yMin), Mathf.RoundToInt(bounds.height))
                        select new TileCoordinate(x, y);
            SelectFootprint(cells, id);
        }

        public void SelectCorridorFootprint(string edgeId)
        {
            selectedRoom.ClearAllTiles();
            var edge=floor?.Layout.Edges.SingleOrDefault(e=>e.EdgeId==edgeId);
            if(edge?.CorridorTiles!=null) SelectFootprint(edge.CorridorTiles);
        }
        private void SelectFootprint(IEnumerable<TileCoordinate> footprint, string roomId = null)
        {
            var tile = roomSelectionTile;
            var cells=new HashSet<TileCoordinate>(footprint);
            foreach (var cell in cells)
            {
                int mask=0;
                if(!cells.Contains(new TileCoordinate(cell.X,cell.Y+1))) mask|=1;
                if(!cells.Contains(new TileCoordinate(cell.X+1,cell.Y))) mask|=2;
                if(!cells.Contains(new TileCoordinate(cell.X,cell.Y-1))) mask|=4;
                if(!cells.Contains(new TileCoordinate(cell.X-1,cell.Y))) mask|=8;
                if(roomId!=null && roomPassages.TryGetValue((roomId,cell),out int open)) mask &= ~open;
                if(policy.Visuals?.SelectedEdges?.Length==16)
                {
                    if(mask==0) continue;
                    tile=Tile(policy.SelectionColor,policy.TileSize,policy.Visuals.SelectedEdges[mask]);
                }
                selectedRoom.SetTile(new Vector3Int(cell.X, cell.Y, 0), tile);
            }
        }
        public void SelectContent(RoomContentAssignment assignment)
        {
            if(assignment==null || !Position(assignment,assignment.RoomLocalPosition,out var cell)) return;
            Preview(cell,true); highlight.color=policy.SelectionColor;
        }
        public bool TryRoomLocal(RoomContentAssignment assignment, TileCoordinate cell, out TileCoordinate local)
            => TryRoomLocal(assignment.RoomInstanceId, cell, out local);
        public bool TryRoomLocal(string roomId, TileCoordinate cell, out TileCoordinate local)
        {
            local = default;
            var room = floor?.Layout.Rooms.SingleOrDefault(r => r.RoomInstanceId == roomId);
            if (room == null) return false;
            var definition = production.Catalog.Rooms.Single(d => d.RoomDefinitionId == room.RoomDefinitionId);
            var shape = definition.GrossFootprint;
            bool rotated = room.Orientation == CardinalOrientation.Ninety || room.Orientation == CardinalOrientation.TwoSeventy;
            return RoomLocalCoordinateTransform.TryFromOriented(new TileCoordinate(cell.X - room.Anchor.X, cell.Y - room.Anchor.Y),
                rotated ? new RectangularFootprintDefinition(shape.Height, shape.Width) : shape, room.Orientation, out local);
        }
        public void Preview(TileCoordinate cell, bool valid)
        {
            if(policy.Visuals!=null) highlight.sprite=valid ? policy.Visuals.Selection : policy.Visuals.Invalid;
            highlight.gameObject.SetActive(true); highlight.color = valid ? policy.ValidColor : policy.InvalidColor;
            highlight.transform.localPosition = new Vector3(cell.X + 0.5f, cell.Y + 0.5f);
            highlight.transform.localScale = new Vector3(policy.PreviewSize, policy.PreviewSize, 1);
        }
        private readonly List<TextMesh> routeLabels = new List<TextMesh>();
        private readonly List<SpriteRenderer> routeLines = new List<SpriteRenderer>();
        private int routeLabelCount;
        private int routeLineCount;

        internal bool TryRouteLocationBounds(string locationId, out Rect bounds)
        {
            bounds = default;
            return locationId != null && replayLocationRegions.TryGetValue(locationId, out bounds);
        }

        internal void ClearRouteMarkers()
        {
            for (int i = 0; i < routeLabelCount; i++) routeLabels[i].gameObject.SetActive(false);
            for (int i = 0; i < routeLineCount; i++) routeLines[i].gameObject.SetActive(false);
            routeLabelCount = routeLineCount = 0;
        }

        internal void AddRouteMarker(Vector2 position, string label, bool selected, float size)
        {
            if (routeLabelCount == routeLabels.Count)
            {
                var child = new GameObject("RouteMarker", typeof(TextMesh));
                child.layer = gameObject.layer;
                child.transform.SetParent(transform, false);
                var text = child.GetComponent<TextMesh>();
                text.fontSize = 64;
                text.anchor = TextAnchor.MiddleCenter;
                child.GetComponent<MeshRenderer>().sortingOrder = 8;
                routeLabels.Add(text);
            }
            var marker = routeLabels[routeLabelCount++];
            marker.text = label;
            marker.characterSize = size / 6;
            marker.color = selected ? new Color(1f, .84f, .48f) : Color.white;
            marker.transform.localPosition = position;
            marker.gameObject.SetActive(true);
        }

        internal void AddRouteLine(Vector2 from, Vector2 to, bool valid, bool selected = false)
        {
            if (routeLineCount == routeLines.Count) routeLines.Add(Entity("ProposedConnection", 6));
            var line = routeLines[routeLineCount++];
            var delta = to - from;
            line.transform.localPosition = (from + to) * .5f;
            line.transform.localScale = new Vector3(delta.magnitude, selected ? .22f : .12f, 1);
            line.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            line.color = valid ? policy.ValidColor : policy.InvalidColor;
            line.gameObject.SetActive(true);
        }

        internal void PresentRoutePreview(IEnumerable<TileCoordinate> tiles, bool valid, IEnumerable<TileCoordinate> selected)
        {
            constructionPreview.ClearAllTiles();
            var tile = valid ? roomSelectionTile : invalidIntentTile;
            foreach (var cell in tiles.Distinct())
                constructionPreview.SetTile(new Vector3Int(cell.X, cell.Y, 0), tile);
            if (selected != null)
                foreach (var cell in selected)
                {
                    var position = new Vector3Int(cell.X, cell.Y, 0);
                    if (constructionPreview.HasTile(position))
                        constructionPreview.SetTile(position, valid ? moveAnchorTile : invalidIntentTile);
                }
        }

        internal void OverlayRouteAttempt(IEnumerable<TileCoordinate> tiles, bool valid)
        {
            foreach (var cell in tiles)
                constructionPreview.SetTile(new Vector3Int(cell.X, cell.Y, 0), valid ? moveAnchorTile : invalidIntentTile);
        }

        public void ClearPreview()
        {
            if (highlight != null) highlight.gameObject.SetActive(false);
            selectedRoom?.ClearAllTiles(); constructionPreview?.ClearAllTiles(); ConstructionPreviewTileCount = 0;
            foreach (var cell in finePlacementPreview) cell.gameObject.SetActive(false);
            ClearRoomPlacementGrid();
        }

        private readonly List<SpriteRenderer> finePlacementPreview = new List<SpriteRenderer>();

        internal void PresentFinePlacementPreview(string floorId, IReadOnlyList<FineCell> footprint, Color? color = null,
            bool beneath = false)
        {
            foreach (var cell in finePlacementPreview) cell.gameObject.SetActive(false);
            if (floorId != FloorInstanceId || footprint == null) return;
            float size = 1f / FineProjection.Scale;
            for (int i = 0; i < footprint.Count; i++)
            {
                var view = ReplayView(finePlacementPreview, i, "FinePlacementPreview", beneath ? 1 : 7);
                var cell = footprint[i];
                view.sprite = sprite;
                view.color = color ?? policy.ValidColor;
                view.transform.localScale = new Vector3(size, size, 1);
                view.transform.localPosition = new Vector3((cell.X + .5f) * size, (cell.Y + .5f) * size);
                view.gameObject.SetActive(true);
            }
        }

        private bool finePlacementGrid;

        public void ClearRoomPlacementGrid()
        {
            if (roomPlacementGrid != null)
            {
                roomPlacementGrid.ClearAllTiles();
                roomPlacementGrid.transform.localScale = Vector3.one;
            }
            RoomPlacementGridTileCount = 0;
            RoomPlacementGridTarget = null;
            finePlacementGrid = false;
        }

        internal void PresentFineRoomPlacementGrid(string roomId)
        {
            var room = floor?.Layout.Rooms.SingleOrDefault(item => item.RoomInstanceId == roomId);
            if (room != null) PresentFinePlacementGrid(roomId, Footprint(room.RoomDefinitionId, room.Anchor, room.Orientation));
        }

        internal void PresentFineCorridorPlacementGrid(string edgeId)
        {
            var edge = floor?.Layout.Edges.SingleOrDefault(item => item.EdgeId == edgeId);
            var passage = edge?.AuthoredGeometry?.Passage;
            if (passage != null) PresentFinePlacementGrid(edgeId, passage);
        }

        private void PresentFinePlacementGrid(string site, IReadOnlyList<TileCoordinate> structural)
        {
            if (finePlacementGrid && RoomPlacementGridTarget == site) return;
            ClearRoomPlacementGrid();
            if (!GridVisible || structural.Count > maximumGridTiles) return;

            int scale = FineProjection.Scale;
            roomPlacementGrid.transform.localScale = new Vector3(1f / scale, 1f / scale, 1);
            var tile = Tile(policy.RoomPlacementGridColor, policy.GridTileSize, placementGridSprite);
            foreach (var cell in structural)
            {
                var origin = FineProjection.Origin(cell);
                for (int x = 0; x < scale; x++)
                    for (int y = 0; y < scale; y++)
                        roomPlacementGrid.SetTile(new Vector3Int(origin.X + x, origin.Y + y, 0), tile);
            }
            RoomPlacementGridTileCount = checked(structural.Count * scale * scale);
            RoomPlacementGridTarget = site;
            finePlacementGrid = true;
        }
        public void PresentRoomPlacementGrid(string roomId)
        {
            if (!finePlacementGrid && RoomPlacementGridTarget == roomId) return;
            ClearRoomPlacementGrid();
            var room = floor?.Layout.Rooms.SingleOrDefault(r => r.RoomInstanceId == roomId);
            if (room == null || !GridVisible) return;
            var cells = Footprint(room.RoomDefinitionId, room.Anchor, room.Orientation);
            if (cells.Length > maximumGridTiles) return;
            var tile = Tile(policy.RoomPlacementGridColor, policy.GridTileSize, placementGridSprite);
            foreach (var cell in cells) roomPlacementGrid.SetTile(new Vector3Int(cell.X, cell.Y, 0), tile);
            RoomPlacementGridTileCount = cells.Length; RoomPlacementGridTarget = roomId;
        }

        public void PresentContentPreview(string roomId, string category, string option, TileCoordinate local, bool valid)
        {
            constructionPreview.ClearAllTiles(); ConstructionPreviewTileCount = 0;
            var assignment = new RoomContentAssignment { RoomInstanceId = roomId };
            if (!RoomContentSpatialOccupancyAuthority.TryResolve(occupancy, category, option, out var rule)) return;
            foreach (var offset in rule.OccupiedTileOffsets)
                if (Position(assignment, new TileCoordinate(local.X + offset.X, local.Y + offset.Y), out var cell))
                {
                    constructionPreview.SetTile(new Vector3Int(cell.X, cell.Y, 0), valid ? roomSelectionTile : invalidIntentTile);
                    ConstructionPreviewTileCount++;
                }
            if (Position(assignment, local, out var anchor)) Preview(anchor, valid);
        }

        public void PresentConstructionPreview(StructuralEditPreview preview)
        {
            constructionPreview.ClearAllTiles(); ConstructionPreviewTileCount = 0;
            if (preview == null) return;
            var cells = new HashSet<TileCoordinate>(preview.OccupiedTiles);
            if (preview.IsValid)
            {
                cells.UnionWith(preview.IncomingConnectionTiles);
                foreach (var terminal in preview.DetachedCandidate.Floors.Single(f => f.FloorInstanceId == floor.FloorInstanceId)
                    .FixedStructures.Where(s => s.Kind == FixedSpatialStructureKind.CompletionTerminal))
                {
                    var definition = production.Catalog.FixedStructures.Single(d => d.StructureDefinitionId == terminal.FixedStructureDefinitionId);
                    if (TileFootprintResolver.TryResolveRectangle(definition.GrossFootprint, terminal.Anchor, terminal.Orientation,
                        new SpatialValidationWorkloadLimits(maximumTiles), out var footprint)) cells.UnionWith(footprint.OccupiedTiles);
                }
            }
            var tile = preview.IsValid ? roomSelectionTile : invalidIntentTile;
            foreach (var cell in cells) constructionPreview.SetTile(new Vector3Int(cell.X, cell.Y, 0), tile);
            ConstructionPreviewTileCount = cells.Count;
        }

        public void PresentConstructionIntents(DungeonDraftInvalidConstruction[] values)
        {
            invalidConstruction.ClearAllTiles();
            if (floor == null) return;
            var cells = new HashSet<TileCoordinate>();
            foreach (var value in (values ?? Array.Empty<DungeonDraftInvalidConstruction>())
                .Where(v => v.Request.FloorInstanceId == floor.FloorInstanceId)
                .OrderBy(v => v.IntentId, StringComparer.Ordinal))
                foreach (var cell in Footprint(value.Request.RoomDefinitionId, value.Request.Anchor, value.Request.Orientation))
                    if (cells.Add(cell))
                    {
                        invalidConstruction.SetTile(new Vector3Int(cell.X, cell.Y, 0), invalidIntentTile);
                        float minX = Mathf.Min(Bounds.xMin, cell.X), minY = Mathf.Min(Bounds.yMin, cell.Y);
                        Bounds = Rect.MinMaxRect(minX, minY, Mathf.Max(Bounds.xMax, cell.X + 1f), Mathf.Max(Bounds.yMax, cell.Y + 1f));
                    }
        }
        private void DrawBoundary()
        {
            for (int i = 0; i < floorBoundary.Length; i++)
            {
                bool horizontal = i < 2;
                floorBoundary[i].color = policy.FloorBoundaryColor;
                floorBoundary[i].transform.localPosition = horizontal
                    ? new Vector3(LegalBounds.center.x, i == 0 ? LegalBounds.yMin : LegalBounds.yMax)
                    : new Vector3(i == 2 ? LegalBounds.xMin : LegalBounds.xMax, LegalBounds.center.y);
                floorBoundary[i].transform.localScale = horizontal
                    ? new Vector3(LegalBounds.width, policy.FloorBoundaryWidth, 1)
                    : new Vector3(policy.FloorBoundaryWidth, LegalBounds.height, 1);
            }
        }
        public void PresentMoveGuidance(TileCoordinate[] anchors)
        {
            ClearMoveGuidance();
            if (anchors == null || anchors.Length > maximumGridTiles) return;
            MoveGuidanceAnchors = anchors.ToArray();
            foreach (var anchor in MoveGuidanceAnchors) moveAnchors.SetTile(new Vector3Int(anchor.X, anchor.Y, 0), moveAnchorTile);
        }
        public void ClearMoveGuidance() { moveAnchors?.ClearAllTiles(); MoveGuidanceAnchors = Array.Empty<TileCoordinate>(); }
        public void SetEdit(bool edit)
        { grid.gameObject.SetActive(edit); foreach (var edge in floorBoundary) edge.gameObject.SetActive(edit); if (!edit) { ClearMoveGuidance(); ClearRoomPlacementGrid(); } }
        public bool TryRoomBounds(string roomId, out Rect bounds)
        {
            bounds=default;
            var room=floor?.Layout.Rooms.SingleOrDefault(r=>r.RoomInstanceId==roomId);
            if(room==null) return false;
            var cells=Footprint(room.RoomDefinitionId,room.Anchor,room.Orientation);
            if(cells.Length==0) return false;
            bounds=Rect.MinMaxRect(cells.Min(t=>t.X),cells.Min(t=>t.Y),cells.Max(t=>t.X)+1,cells.Max(t=>t.Y)+1); return true;
        }
        private void OnDestroy()
        { foreach (Tile tile in ownedTiles) Release(tile); Release(sprite); Release(anchorSprite); Release(anchorTexture); Release(placementGridSprite); Release(placementGridTexture); Release(replayAttackMaterial); foreach (var outline in outlines.Values) Release(outline); }
        private static void Release(UnityEngine.Object value)
        { if (value == null) return; if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); }
    }
}
