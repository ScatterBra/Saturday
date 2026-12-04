using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SaturdayGame.Chess.View
{
    /// <summary>
    /// 棋盘的显示：64 个格子 + 所有棋子的 PieceView。棋盘平放在根物体的 XZ 平面上，
    /// 格子 (x, y) 的中心在本地坐标 (x - 3.5, 0, y - 3.5)。
    /// 第三阶段的高原用一格一格升起的方块表示，每级高 LevelHeight；城堡格摆城堡模型（ChessDesk.castleModel），没有模型时是灰色石块。
    /// 场景里摆了棋盘图（ChessDesk.board）时：平地格子藏在棋盘图下面，高亮、岩浆改用盖在棋盘图上的半透明色块。
    /// </summary>
    public sealed class BoardView
    {
        /// <summary>高原每升一级在画面上抬高多少（世界单位，一格 = 1）。</summary>
        public const float LevelHeight = 0.5f;

        static readonly Color Light = new Color(0.93f, 0.87f, 0.74f);
        static readonly Color Dark = new Color(0.72f, 0.56f, 0.4f);
        static readonly Color Lava = new Color(1f, 0.32f, 0.05f);
        static readonly Color Rock = new Color(0.55f, 0.5f, 0.42f);
        static readonly Color CastleStone = new Color(0.62f, 0.62f, 0.66f);
        static readonly Color Selected = new Color(1f, 0.9f, 0.3f);
        static readonly Color MoveTarget = new Color(0.55f, 0.85f, 0.45f);
        static readonly Color CaptureTarget = new Color(0.95f, 0.4f, 0.35f);
        static readonly Color PickTarget = new Color(0.35f, 0.8f, 0.95f);
        static readonly Color LastMove = new Color(0.95f, 0.8f, 0.5f);
        static readonly Color Danger = new Color(0.9f, 0.1f, 0.1f);
        static readonly Color EffectTarget = new Color(0.75f, 0.45f, 1f);
        /// <summary>技能预览：会打到敌人的格子、会打到自己人的格子、空格。</summary>
        static readonly Color AffectEnemy = new Color(1f, 0.25f, 0.2f);
        static readonly Color AffectOwn = new Color(1f, 0.85f, 0.1f);
        static readonly Color AffectEmpty = new Color(1f, 0.6f, 0.5f);
        /// <summary>像走法一样显示的技能目标（象的光束）里自己人的格子：会被一起打掉。</summary>
        static readonly Color FriendlyFire = new Color(1f, 0.5f, 0.1f);
        /// <summary>王后预告要打的格子。</summary>
        static readonly Color Warning = new Color(0.65f, 0.3f, 0.95f);
        /// <summary>城门开了以后的城堡格。</summary>
        static readonly Color GateOpenColor = new Color(0.45f, 0.95f, 0.5f);

        readonly Transform root;
        readonly ChessViewFactory factory;
        readonly GameObject[] squares = new GameObject[64];
        /// <summary>升起的地块用贴图方块叠出来时，最上面那块方块的渲染器（顶面上色用）；平地和城堡为 null。</summary>
        readonly MeshRenderer[] terrainTops = new MeshRenderer[64];
        readonly List<GameObject> terrainBlocks = new List<GameObject>();
        /// <summary>每一格的贴图方块，从上往下（升起动画按格子挪它们）。</summary>
        readonly List<GameObject>[] blocksBySquare = new List<GameObject>[64];

        // ---------- 第三阶段的分步显示（开场过场用） ----------
        // 逻辑层一进第三阶段，地形、岩浆、棋子样子就都定好了；画面上要等演出一步一步露出来。
        /// <summary>画面上已经开始演第三阶段了（棋子换 3D、显示地形）。逻辑进了第三阶段但还没演到时为 false，画面照旧。</summary>
        bool stage3Shown;
        /// <summary>开场过场还在进行：云还没形成，部分岩浆还没砸出来，山还没升完。</summary>
        bool revealing;
        /// <summary>还没露出来的岩浆格（格子编号）。</summary>
        readonly HashSet<int> hiddenLava = new HashSet<int>();
        /// <summary>山现在升到第几级（画面上每格高度 = min(实际高度, 这个值)）；平时是无穷大。</summary>
        float terrainRise = float.PositiveInfinity;
        readonly Texture2D[] raisedSideTextures;
        readonly Texture2D[] raisedTopTextures;
        readonly float raisedTopBrightness = 1f;
        /// <summary>草地顶面的材质（每张 raisedTopTextures 一个）；没有草地图时为空数组，顶面用纯色。</summary>
        Material[] blockGrassMaterials = new Material[0];
        readonly Texture2D raisedSkullTexture;
        readonly float raisedSkullChance;
        Mesh blockMesh;
        Material blockTopMaterial;
        Material[] blockSideMaterials;
        Material blockSkullMaterial;
        readonly MaterialPropertyBlock topBlock = new MaterialPropertyBlock();
        /// <summary>有棋盘图时盖在每个格子上的色块（高亮、岩浆、暗化），没有棋盘图时为 null。</summary>
        readonly SpriteRenderer[] overlays;
        readonly bool hasBoardArt;
        readonly Dictionary<int, PieceView> pieces = new Dictionary<int, PieceView>();
        readonly Transform pieceRoot;
        GameObject castleLabel;
        readonly GameObject castleModelSource;
        readonly float castleModelPlatform = 3.5f;
        readonly float castleGateSeconds = 0.8f;
        /// <summary>摆在棋盘上的城堡模型（城堡格是 L 形、有棋盘图时才有），没有为 null。</summary>
        GameObject castleModel;
        /// <summary>城堡模型原点所在的格子（L 的拐角，默认 a8）。</summary>
        Coord castleAnchor;
        /// <summary>城堡模型从平台往上还有多高（塔尖），升起时要整个藏在棋盘下面。</summary>
        float castleModelTop;
        CastleGate castleGate;
        Board board;
        readonly GameObject lavaEffect;
        readonly float lavaEffectScale;
        readonly float lavaEffectLift;
        readonly List<GameObject> lavaEffects = new List<GameObject>();
        readonly List<Coord> lavaEffectSquares = new List<Coord>();
        readonly GameObject stormCloud;
        readonly float stormCloudClearance, stormCloudSize, stormCloudPuffScale, stormCloudOpacity, stormCloudDensity;
        GameObject stormCloudInstance;
        /// <summary>调淡了的云材质（每次生成一份副本，云删掉时一起删）。</summary>
        Material stormCloudMaterial;
        /// <summary>云材质原来的不透明度（prefab 里的值），SetStormCloudOpacity 在它上面乘。</summary>
        float stormCloudBaseAlpha = 1f;
        readonly Material dissolveMaterial;
        readonly float dissolveDuration;
        readonly GameObject dissolveParticles;
        readonly float dissolveParticlesScale;
        static readonly int ProgressId = Shader.PropertyToID("_Progress");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int NoiseOffsetId = Shader.PropertyToID("_NoiseOffset");
        readonly Sprite[] hydrantSprayFrames;
        readonly float hydrantSprayFps, hydrantSprayHeight, hydrantSprayOffset;
        readonly GameObject treeEffect;
        readonly float treeEffectScale;
        readonly GameObject explosionEffect, rainEffect, thunderEffect, thunderBlastEffect;
        readonly float thunderBlastScale = 0.5f;
        readonly float explosionEffectScale = 0.5f, rainEffectScale = 1f, rainDuration = 2.5f, thunderEffectScale = 0.5f;
        readonly Color beamColor = new Color(2.5f, 2.2f, 0.9f);
        readonly GameObject beamEffect;
        readonly GameObject dragonFlame;
        readonly float dragonFlameScale = 1f, dragonRise = 1f;
        readonly GameObject iceLancePrefab;
        readonly float iceLanceLength = 0.9f, iceLanceFlight = 0.45f, iceLanceDepth = 0.2f, iceBurstScale = 0.12f;
        /// <summary>插在冻住的棋子身上的冰枪（挂在棋子下面，跟着棋子走），解冻、被吃时拿掉。</summary>
        readonly Dictionary<int, GameObject> iceLances = new Dictionary<int, GameObject>();
        readonly float beamEffectScale = 0.35f, beamEffectTravel = 0.6f;
        /// <summary>雷雨云里的雨（平时关着，有棋子潮湿时才下）。</summary>
        ParticleSystem cloudRain;
        /// <summary>云里一闪一闪的灯光（雷暴充满时闪得更勤更亮）和它原来的发射量、亮度。</summary>
        ParticleSystem cloudLights;
        float cloudLightsRate, cloudLightsIntensity;
        bool cloudCharged;
        /// <summary>一直标着的格子（王后预告要打的格子），每次 Highlight 都画上。</summary>
        readonly List<Coord> warnings = new List<Coord>();
        /// <summary>每枚棋子现在是不是显示成树；变了就播一次树特效。</summary>
        readonly Dictionary<int, bool> treeShown = new Dictionary<int, bool>();
        /// <summary>换新棋盘时只记下谁是树，不播特效。</summary>
        bool quietTrees;
        /// <summary>上次 ConsumeTreeVanished 之后有树消失过。</summary>
        bool treeVanished;

        /// <summary>
        /// 自上次调用以来有没有树消失（变回兵、被吃、掉进岩浆），读完清零。
        /// 好几棵树同时变回兵也只算一次，音效只播一遍。
        /// </summary>
        public bool ConsumeTreeVanished()
        {
            bool vanished = treeVanished;
            treeVanished = false;
            return vanished;
        }

        /// <summary>上次 ConsumeIceShattered 之后有冰枪碎掉过。</summary>
        bool iceShattered;

        /// <summary>自上次调用以来有没有冰枪碎掉（冰冻到期），读完清零。好几根同时碎也只播一遍音效。</summary>
        public bool ConsumeIceShattered()
        {
            bool shattered = iceShattered;
            iceShattered = false;
            return shattered;
        }

        public BoardView(Transform parent, ChessViewFactory factory, ChessDesk desk = null)
        {
            this.factory = factory;
            root = new GameObject("Board").transform;
            root.SetParent(parent, false);
            hasBoardArt = desk != null && desk.HasBoardArt;
            if (desk != null)
            {
                lavaEffect = desk.lavaEffect;
                lavaEffectScale = desk.lavaEffectScale;
                lavaEffectLift = desk.lavaEffectLift;
                treeEffect = desk.treeEffect;
                iceLancePrefab = desk.iceLance;
                iceLanceLength = desk.iceLanceLength;
                iceLanceFlight = desk.iceLanceFlight;
                iceLanceDepth = desk.iceLanceDepth;
                iceBurstScale = desk.iceBurstScale;
                raisedSideTextures = desk.raisedSideTextures;
                raisedTopTextures = desk.raisedTopTextures;
                raisedTopBrightness = desk.raisedTopBrightness;
                PieceView.OutlineColor = desk.stage3BlackOutlineColor;
                PieceView.OutlineWidth = desk.stage3BlackOutlineWidth;
                raisedSkullTexture = desk.raisedSkullTexture;
                raisedSkullChance = desk.raisedSkullChance;
                castleModelSource = desk.castleModel;
                castleModelPlatform = desk.castleModelPlatform;
                castleGateSeconds = desk.castleGateSeconds;
                hydrantSprayFrames = desk.hydrantSprayFrames;
                hydrantSprayFps = desk.hydrantSprayFps;
                hydrantSprayHeight = desk.hydrantSprayHeight;
                hydrantSprayOffset = desk.hydrantSprayOffset;
                dissolveMaterial = desk.dissolveMaterial;
                dissolveDuration = desk.dissolveDuration;
                dissolveParticles = desk.dissolveParticles;
                dissolveParticlesScale = desk.dissolveParticlesScale;
                stormCloud = desk.stormCloud;
                stormCloudClearance = desk.stormCloudClearance;
                stormCloudSize = desk.stormCloudSize;
                stormCloudPuffScale = desk.stormCloudPuffScale;
                stormCloudOpacity = desk.stormCloudOpacity;
                stormCloudDensity = desk.stormCloudDensity;
                treeEffectScale = desk.treeEffectScale;
                explosionEffect = desk.explosionEffect;
                explosionEffectScale = desk.explosionEffectScale;
                rainEffect = desk.rainEffect;
                rainEffectScale = desk.rainEffectScale;
                rainDuration = desk.rainDuration;
                thunderEffect = desk.thunderEffect;
                thunderEffectScale = desk.thunderEffectScale;
                thunderBlastEffect = desk.thunderBlastEffect;
                thunderBlastScale = desk.thunderBlastScale;
                beamColor = desk.beamColor;
                beamEffect = desk.beamEffect;
                dragonFlame = desk.dragonFlame;
                dragonFlameScale = desk.dragonFlameScale;
                dragonRise = desk.dragonRise;
                beamEffectScale = desk.beamEffectScale;
                beamEffectTravel = desk.beamEffectTravel;
                factory.WetTint = desk.wetTint;
            }

            // 没有场景桌面时的占位桌面（backdrop）：顶面在 y = -0.405，在 0.4 厚的棋盘模型底下，比相机能看到的范围大很多，宽屏也不会露边。
            // 场景里摆了桌子（ChessDesk）就不要它：桌子外面是房间（地面投影的天空盒），一大块平板会把房间地板挡住
            if (desk == null)
            {
                var tableTop = factory.Primitive(PrimitiveType.Cube, root, new Vector3(0, -0.455f, 0), new Vector3(80f, 0.1f, 50f), surface: true);
                tableTop.name = "Table Top";
                factory.SetColor(tableTop, new Color(0.42f, 0.3f, 0.22f));
            }
            var frame = factory.Primitive(PrimitiveType.Cube, root, new Vector3(0, -0.12f, 0), new Vector3(9f, 0.1f, 9f), surface: true);
            factory.SetColor(frame, new Color(0.3f, 0.2f, 0.14f));
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                squares[i] = factory.Primitive(PrimitiveType.Cube, root, SquareCenter(c) + new Vector3(0, -0.05f, 0), new Vector3(1f, 0.1f, 1f), surface: true);
                squares[i].name = c.ToString();
            }
            bool coordinatesInArt = hasBoardArt && desk.boardHasCoordinates;
            for (int i = 0; i < 8 && !coordinatesInArt; i++)
            {
                var file = factory.Label(root, new Vector3(i - 3.5f, 0.01f, -4.25f), 0.035f, ((char)('a' + i)).ToString());
                file.color = new Color(0.95f, 0.9f, 0.8f);
                var rank = factory.Label(root, new Vector3(-4.25f, 0.01f, i - 3.5f), 0.035f, (i + 1).ToString());
                rank.color = new Color(0.95f, 0.9f, 0.8f);
            }

            if (hasBoardArt)
            {
                frame.SetActive(false);
                overlays = new SpriteRenderer[64];
                var white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height),
                    new Vector2(0.5f, 0.5f), Texture2D.whiteTexture.width);
                for (int i = 0; i < 64; i++)
                {
                    overlays[i] = FlatSprite($"Overlay {Coord.FromIndex(i)}", white, SquareCenter(Coord.FromIndex(i)) + Vector3.up * 0.004f, -10);
                    overlays[i].enabled = false;
                }
            }
            pieceRoot = new GameObject("Pieces").transform;
            pieceRoot.SetParent(root, false);
        }

        public static Vector3 SquareCenter(Coord c) => new Vector3(c.X - 3.5f, 0f, c.Y - 3.5f);

        /// <summary>平躺在棋盘上、面朝上的贴图。</summary>
        SpriteRenderer FlatSprite(string name, Sprite sprite, Vector3 localPosition, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            return renderer;
        }

        /// <summary>棋子模型头顶的世界坐标（技能图标弹在这里）。找不到这枚棋子时返回 false。</summary>
        public bool TryGetPieceTop(int pieceId, out Vector3 world)
        {
            world = default;
            if (!pieces.TryGetValue(pieceId, out var view) || view.Root == null) return false;
            var renderers = view.Root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                world = view.Root.transform.position;
                return true;
            }
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            world = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            return true;
        }

        /// <summary>棋子站在这个格子上时的位置（考虑高原高度）。</summary>
        public Vector3 PiecePosition(Coord c) => SquareCenter(c) + Vector3.up * TopOf(c);

        /// <summary>这一格现在画面上的高度（山还在升的时候比实际矮）。</summary>
        float TopOf(Coord c) => Stage3 ? Mathf.Min(board.Height(c), terrainRise) * LevelHeight : 0f;

        /// <summary>这一格升完以后的高度。</summary>
        float FullTop(Coord c) => Stage3 ? board.Height(c) * LevelHeight : 0f;

        bool LavaShown(Coord c) => Stage3 && board.IsLava(c) && !hiddenLava.Contains(c.Index);

        bool CastleShown(Coord c) => Stage3 && board.IsCastle(c);

        public Transform Root => root;
        public Board Board => board;

        /// <summary>地形最高几级（城堡 = Stage3Layout.CastleHeight）。</summary>
        public int MaxTerrainLevel
        {
            get
            {
                int max = 0;
                if (board != null)
                    for (int i = 0; i < 64; i++) max = Mathf.Max(max, board.Height(Coord.FromIndex(i)));
                return max;
            }
        }

        /// <summary>棋子的显示物体（没有就返回 false）。</summary>
        public bool TryGetPieceView(int pieceId, out Transform view)
        {
            view = pieces.TryGetValue(pieceId, out var v) && v.Root != null ? v.Root.transform : null;
            return view != null;
        }

        /// <summary>
        /// 开场过场开始：棋子换成第三阶段的样子（留在原地），地形方块按最终高度建好但先沉在棋盘下面，
        /// 岩浆全部先藏起来，云先不出。新出现的棋子（例如补回来的王后）先建好、藏起来，由过场摆出来。
        /// </summary>
        public void BeginStage3Reveal()
        {
            if (board == null) return;
            stage3Shown = true;
            revealing = true;
            terrainRise = 0f;
            hiddenLava.Clear();
            for (int i = 0; i < 64; i++)
                if (board.IsLava(Coord.FromIndex(i))) hiddenLava.Add(i);
            RebuildTerrain();
            quietTrees = true;
            try
            {
                foreach (var piece in board.AllPieces)
                {
                    if (!piece.OnBoard) continue;
                    if (!pieces.TryGetValue(piece.Id, out var view))
                    {
                        view = Create(piece);
                        view.Root.SetActive(false);
                    }
                    Refresh(view, piece);
                }
            }
            finally { quietTrees = false; }
            Highlight(null, null, null, null);
        }

        /// <summary>露出一格岩浆（陨石砸出来、火球溅过去），火从小烧起来。</summary>
        public void RevealLava(Coord c, float warm = 0.2f)
        {
            if (!hiddenLava.Remove(c.Index)) return;
            SpawnLavaEffect(c, warm);
        }

        /// <summary>山升到第 levels 级（可以是小数）。keepPieces 里的棋子由调用的人自己摆，其余棋子跟着脚下的格子升。</summary>
        public void SetTerrainRise(float levels, ICollection<int> keepPieces = null)
        {
            terrainRise = Mathf.Max(0f, levels);
            ApplyTerrainHeights();
            foreach (var pair in pieces)
            {
                if (keepPieces != null && keepPieces.Contains(pair.Key)) continue;
                var piece = board.GetPiece(pair.Key);
                if (piece.OnBoard && pair.Value.Root.activeSelf) pair.Value.SetPosition(PiecePosition(piece.Pos));
            }
        }

        /// <summary>开场过场里让雷雨云出现（不快进，云从无到有）。已经有云就什么都不做。返回云物体。</summary>
        public GameObject FormStormCloud()
        {
            EnsureStormCloud(false);
            return stormCloudInstance;
        }

        /// <summary>云的不透明度（0–1，乘在 prefab 原来的值上）。</summary>
        public void SetStormCloudOpacity(float opacity)
        {
            if (stormCloudMaterial == null) return;
            var tint = stormCloudMaterial.GetColor("_BaseColor");
            tint.a = stormCloudBaseAlpha * Mathf.Clamp01(opacity);
            stormCloudMaterial.SetColor("_BaseColor", tint);
        }

        /// <summary>
        /// 第三阶段全部摆好：山升满、岩浆全露、云聚好。开场过场演完（或被跳过）时调用；
        /// 没有过场时风暴沙尘盖着画面直接调用。之后再 SyncAll 把棋子摆到逻辑位置。
        /// </summary>
        public void FinishStage3Reveal()
        {
            bool wasRevealing = stage3Shown && revealing;
            stage3Shown = board != null && board.Stage3;
            revealing = false;
            terrainRise = float.PositiveInfinity;
            if (!wasRevealing)
            {
                hiddenLava.Clear();
                RebuildTerrain();
                return;
            }
            foreach (int i in new List<int>(hiddenLava)) RevealLava(Coord.FromIndex(i), Random.Range(2f, 6f));
            ApplyTerrainHeights();
            EnsureStormCloud(true);
            SetStormCloudOpacity(stormCloudOpacity);
            Highlight(null, null, null, null);
        }

        /// <summary>屏幕射线落在哪个格子上（升起的格子按它的顶面算）。</summary>
        public bool TryGetCoord(Ray ray, out Coord coord)
        {
            coord = default;
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                var top = root.TransformPoint(SquareCenter(c) + Vector3.up * TopOf(c));
                var plane = new Plane(root.up, top);
                if (!plane.Raycast(ray, out float distance) || distance >= best) continue;
                var local = root.InverseTransformPoint(ray.GetPoint(distance)) - SquareCenter(c);
                if (Mathf.Abs(local.x) > 0.5f || Mathf.Abs(local.z) > 0.5f) continue;
                best = distance;
                coord = c;
                found = true;
            }
            return found;
        }

        /// <summary>鼠标射线碰到的、离相机最近的棋子（复活预览的影子不算）。</summary>
        public bool TryGetPiece(Ray ray, out int pieceId)
        {
            pieceId = -1;
            float best = float.MaxValue;
            foreach (var pair in pieces)
            {
                if (board == null || !board.GetPiece(pair.Key).OnBoard) continue;
                if (!pair.Value.Raycast(ray, out float distance) || distance >= best) continue;
                best = distance;
                pieceId = pair.Key;
            }
            return pieceId >= 0;
        }

        /// <summary>鼠标指着哪一格：先看有没有点中棋子本身（立起来的棋子会挡住后面的格子），没有再按格子顶面算。</summary>
        public bool TryGetPointedCoord(Ray ray, out Coord coord)
        {
            if (TryGetPiece(ray, out int id))
            {
                coord = board.GetPiece(id).Pos;
                return true;
            }
            return TryGetCoord(ray, out coord);
        }

        /// <summary>换一局新棋：清掉旧棋子，按新棋盘重建。</summary>
        public void Bind(Board newBoard)
        {
            HideGhost();
            foreach (var view in pieces.Values) view.Destroy();
            pieces.Clear();
            treeShown.Clear();
            iceLances.Clear();
            DestroyCake();
            treeVanished = false;
            iceShattered = false;
            board = newBoard;
            // 新的一局总是从平地开始显示。调试跳关时逻辑在开局就已经进了第三阶段，
            // 但后面一定跟着风暴事件，由过场（或沙尘风暴那条路的 FinishStage3Reveal）再把第三阶段演出来
            stage3Shown = false;
            revealing = false;
            hiddenLava.Clear();
            terrainRise = float.PositiveInfinity;
            RebuildTerrain();
            quietTrees = true;
            try { SyncAll(); }
            finally { quietTrees = false; }
            Highlight(null, null, null, null);
        }

        /// <summary>按棋盘的高度和城堡重新摆格子（第三阶段风暴之后调用）。</summary>
        public void RebuildTerrain()
        {
            RebuildTerrainBlocks();
            RebuildCastleModel();
            RebuildLavaEffects();

            // 城堡上方原来有 Castle / Gate open! 的字，已经去掉（城门开了靠吊桥放下和字幕提示）
            if (castleLabel != null) ViewUtil.Destroy(castleLabel);
            castleLabel = null;
            RefreshCastleLabel();

            ApplyTerrainHeights();

            // 开场过场里云由过场叫出来（FormStormCloud），这里先不建
            if (revealing) { if (!Stage3) DestroyStormCloud(); }
            else
            {
                DestroyStormCloud();
                EnsureStormCloud(true);
            }
        }

        /// <summary>城堡字样的位置：城堡格顶面的中点往上 0.8。full = 按升完的高度算。没有城堡时返回 false。</summary>
        bool CastleLabelPosition(bool full, out Vector3 position)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                if (!CastleShown(c)) continue;
                sum += SquareCenter(c) + Vector3.up * (full ? FullTop(c) : TopOf(c));
                count++;
            }
            position = count > 0 ? sum / count + Vector3.up * 0.8f : Vector3.zero;
            if (count > 0 && castleModel != null)
            {
                // 有城堡模型时字放在塔尖上面，不然会压在塔上（相机取景、云的高度都跟着这个点）
                float modelTop = full ? FullTop(castleAnchor) + castleModelTop
                    : castleModel.transform.localPosition.y + castleModelPlatform + castleModelTop;
                position.y = modelTop + 0.35f;
            }
            return count > 0;
        }

        /// <summary>按现在画面上的高度（TopOf）摆格子、贴图方块、色块、岩浆特效和城堡字样。</summary>
        void ApplyTerrainHeights()
        {
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                float top = TopOf(c);
                float thickness = 0.1f + top;
                squares[i].transform.localPosition = SquareCenter(c) + Vector3.up * (top - thickness / 2);
                squares[i].transform.localScale = new Vector3(1f, thickness, 1f);
                if (overlays != null) overlays[i].transform.localPosition = SquareCenter(c) + Vector3.up * (top + 0.004f);
                var blocks = blocksBySquare[i];
                if (blocks != null)
                    for (int layer = 0; layer < blocks.Count; layer++)
                        blocks[layer].transform.localPosition = SquareCenter(c) + Vector3.up * (top - layer);
            }
            for (int k = 0; k < lavaEffects.Count; k++)
                if (lavaEffects[k] != null) lavaEffects[k].transform.localPosition = PiecePosition(lavaEffectSquares[k]) + Vector3.up * lavaEffectLift;
            if (castleModel != null)
            {
                // 升完时平台和城堡格顶面对齐；升到一半时按比例往下沉，没开始升时连塔尖都在棋盘下面
                float full = FullTop(castleAnchor);
                float rise = full > 0f ? Mathf.Clamp01(TopOf(castleAnchor) / full) : 1f;
                float sink = (castleModelPlatform + castleModelTop) * (1f - rise);
                castleModel.transform.localPosition = SquareCenter(castleAnchor) + Vector3.up * (full - castleModelPlatform - sink);
            }
            if (castleLabel != null && CastleLabelPosition(false, out var labelPosition)) castleLabel.transform.localPosition = labelPosition;
            // 开场过场里城堡还没升起来时不显示“Castle”字样
            if (castleLabel != null) castleLabel.SetActive(!revealing || terrainRise > 0.01f);
        }

        void DestroyStormCloud()
        {
            if (stormCloudInstance != null) ViewUtil.Destroy(stormCloudInstance);
            if (stormCloudMaterial != null) ViewUtil.Destroy(stormCloudMaterial);
            stormCloudInstance = null;
            stormCloudMaterial = null;
            cloudRain = null;
            cloudLights = null;
            raining = false;
        }

        /// <summary>
        /// 第三阶段在棋盘上空放一团雷雨云（ChessDesk.stormCloud）：铺满整个棋盘，比城堡和 Princess 字样高，比相机低。
        /// 原特效只有 2.4 × 1 格大，这里把发射范围拉到 stormCloudSize 见方，粒子放大、数量按面积加。
        /// </summary>
        /// <param name="warm">快进一段，一出现就是聚好的云；false = 云从无到有慢慢聚起来（开场过场）。</param>
        void EnsureStormCloud(bool warm)
        {
            if (stormCloudInstance != null) return;
            if (stormCloud == null || !Stage3) return;

            // 按山升完的高度放云，山还在升的时候云也不用挪
            float highest = 0f;
            for (int i = 0; i < 64; i++) highest = Mathf.Max(highest, FullTop(Coord.FromIndex(i)));
            if (CastleLabelPosition(true, out var labelPosition)) highest = Mathf.Max(highest, labelPosition.y + 0.3f);
            if (castleModel != null) highest = Mathf.Max(highest, FullTop(castleAnchor) + castleModelTop);

            var fx = ParticleFx.Spawn(stormCloud, root, new Vector3(0f, highest + stormCloudClearance, 0f), 1f);
            fx.name = "Storm Cloud";
            float puff = Mathf.Max(0.1f, stormCloudPuffScale);
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var shape = ps.shape;
                if (!shape.enabled) continue;
                var main = ps.main;
                var emission = ps.emission;
                if (shape.shapeType == ParticleSystemShapeType.Box)
                {
                    // 云本身：盒子在 prefab 里是横躺的（本地 X、Y 是水平方向），铺到整个棋盘
                    float oldArea = Mathf.Max(0.01f, shape.scale.x * shape.scale.y);
                    shape.scale = new Vector3(stormCloudSize, stormCloudSize, shape.scale.z);
                    float more = stormCloudSize * stormCloudSize / oldArea / (puff * puff) * stormCloudDensity;
                    emission.rateOverTimeMultiplier *= more;
                    main.maxParticles = Mathf.Max(main.maxParticles, Mathf.CeilToInt(main.maxParticles * more));
                    main.startSizeMultiplier *= puff;
                    // 云挡在相机和棋盘之间：把材质调淡，透出下面的棋子
                    var renderer = ps.GetComponent<ParticleSystemRenderer>();
                    if (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.HasProperty("_BaseColor"))
                    {
                        stormCloudMaterial = new Material(renderer.sharedMaterial);
                        var tint = stormCloudMaterial.GetColor("_BaseColor");
                        stormCloudBaseAlpha = tint.a;
                        tint.a *= stormCloudOpacity;
                        stormCloudMaterial.SetColor("_BaseColor", tint);
                        renderer.sharedMaterial = stormCloudMaterial;
                    }
                }
                else
                {
                    // 闪电的灯光、雨：发射范围也跟着铺开
                    float oldRadius = Mathf.Max(0.01f, shape.radius);
                    shape.radius = stormCloudSize * 0.45f;
                    float more = Mathf.Pow(shape.radius / oldRadius, 2f);
                    emission.rateOverTimeMultiplier *= Mathf.Min(more, 10f);
                    main.maxParticles = Mathf.Max(main.maxParticles, Mathf.CeilToInt(main.maxParticles * Mathf.Min(more, 10f)));
                }
            }
            // 风暴散去时云已经聚好了；开场过场里不快进，云慢慢聚起来
            if (warm) ParticleFx.Warm(fx, 3f);
            else
                foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    main.prewarm = false;
                    ps.Clear(false);
                    ps.Play(false);
                }
            stormCloudInstance = fx;
            // 云自带的雨平时不下，用了下雨技能（有棋子潮湿）才下
            cloudRain = null;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
                if (ps.name == "Rain") cloudRain = ps;
            raining = false;
            if (cloudRain != null) cloudRain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            cloudLights = null;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
                if (ps.lights.enabled) cloudLights = ps;
            if (cloudLights != null)
            {
                cloudLightsRate = cloudLights.emission.rateOverTimeMultiplier;
                cloudLightsIntensity = cloudLights.lights.intensityMultiplier;
            }
            ApplyCloudCharged();
        }

        /// <summary>雷暴充满了：云里的闪电闪得更勤、更亮，提示可以放了。没有云就记下来，云出来时再套上。</summary>
        public void SetCloudCharged(bool on)
        {
            if (on == cloudCharged) return;
            cloudCharged = on;
            ApplyCloudCharged();
        }

        void ApplyCloudCharged()
        {
            if (cloudLights == null) return;
            var emission = cloudLights.emission;
            emission.rateOverTimeMultiplier = cloudLightsRate * (cloudCharged ? 4f : 1f);
            var lights = cloudLights.lights;
            lights.intensityMultiplier = cloudLightsIntensity * (cloudCharged ? 2.5f : 1f);
        }

        bool raining;

        /// <summary>雷雨云下不下雨（有棋子潮湿时下）。没有云或者云里没有雨就什么都不做。</summary>
        public void SetCloudRain(bool on)
        {
            if (cloudRain == null || on == raining) return;
            raining = on;
            if (on) cloudRain.Play(true);
            else cloudRain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>
        /// 升起的地块（城堡除外）换成贴图方块：每块 1 × 1 × 1，最上面一块的顶边和地块顶面对齐，
        /// 侧面超过 1 格高就往下再叠一块，直到盖住棋盘面。普通方块四面轮流贴 raisedSideTextures；
        /// 少数是骷髅方块，其中一面贴 raisedSkullTexture。每块随机转 90° 的倍数，看起来不会一模一样。
        /// 顶面还是纯色（Highlight 给它上色），以后有顶面贴图再换。
        /// </summary>
        void RebuildTerrainBlocks()
        {
            foreach (var block in terrainBlocks) ViewUtil.Destroy(block);
            terrainBlocks.Clear();
            for (int i = 0; i < 64; i++)
            {
                terrainTops[i] = null;
                blocksBySquare[i] = null;
            }
            bool textured = raisedSideTextures != null && raisedSideTextures.Length > 0 && raisedSideTextures[0] != null;
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                bool raised = Stage3 && board.Height(c) > 0 && !board.IsCastle(c);
                squares[i].SetActive(!(textured && raised));
                if (!textured || !raised) continue;
                EnsureBlockAssets(squares[i].GetComponent<MeshRenderer>().sharedMaterial);

                // 按升完的高度叠方块；山还在升的时候 ApplyTerrainHeights 把它们整体往下沉
                float top = FullTop(c);
                int count = Mathf.CeilToInt(top - 0.001f);
                blocksBySquare[i] = new List<GameObject>();
                for (int layer = 0; layer < count; layer++)
                {
                    var go = new GameObject($"Terrain {c} {layer}");
                    go.transform.SetParent(root, false);
                    go.transform.localPosition = SquareCenter(c) + Vector3.up * (top - layer);
                    go.transform.localRotation = Quaternion.Euler(0f, 90f * Random.Range(0, 4), 0f);
                    go.AddComponent<MeshFilter>().sharedMesh = blockMesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    bool skull = blockSkullMaterial != null && Random.value < raisedSkullChance;
                    // 子网格：0 = 顶面和底面，1–4 = 远、右、近、左四个侧面
                    var materials = new Material[5];
                    // 最上面那块的顶面随机贴一张草地（方块本身随机转了 90° 的倍数，草的方向也跟着变）；下面几块的顶面看不见
                    materials[0] = layer == 0 && blockGrassMaterials.Length > 0
                        ? blockGrassMaterials[Random.Range(0, blockGrassMaterials.Length)]
                        : blockTopMaterial;
                    for (int side = 0; side < 4; side++) materials[side + 1] = blockSideMaterials[side % blockSideMaterials.Length];
                    if (skull) materials[1 + Random.Range(0, 4)] = blockSkullMaterial;
                    renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = squares[i].GetComponent<MeshRenderer>().receiveShadows;
                    terrainBlocks.Add(go);
                    blocksBySquare[i].Add(go);
                    if (layer == 0) terrainTops[i] = renderer;
                }
            }
        }

        /// <summary>
        /// 城堡格正好是 L 形（拐角 + 右边一格 + 下边一格，默认 a8、b8、a7）时，摆城堡模型代替灰色石块。
        /// 城堡格的高亮改用盖在平台顶面上的色块，所以没有棋盘图（没有色块）时也退回石块。
        /// </summary>
        void RebuildCastleModel()
        {
            if (castleModel != null) ViewUtil.Destroy(castleModel);
            castleModel = null;
            castleGate = null;
            if (castleModelSource == null || overlays == null || !Stage3 || !CastleIsL(out castleAnchor)) return;

            castleModel = Object.Instantiate(castleModelSource, root, false);
            castleModel.name = "Castle";
            // FBX 导进来时根节点带着 180° 的 Y 转角（坐标轴换算）；网格本身已经是棋盘方向（b8 在 +X，a7 在 -Z），所以把转角清掉
            castleModel.transform.localRotation = Quaternion.identity;
            castleModel.transform.localScale = Vector3.one;
            float top = 0f;
            foreach (var r in castleModel.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = factory.Shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = factory.Shadows;
                if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                {
                    var b = filter.sharedMesh.bounds;
                    top = Mathf.Max(top, r.transform.localPosition.y + b.max.y);
                }
            }
            castleModelTop = Mathf.Max(0f, top - castleModelPlatform);

            var gate = castleModel.transform.Find("Gate");
            if (gate != null)
            {
                castleGate = gate.gameObject.AddComponent<CastleGate>();
                castleGate.seconds = castleGateSeconds;
                castleGate.SetOpen(board.GateOpen, true);
            }
            for (int i = 0; i < 64; i++)
                if (board.IsCastle(Coord.FromIndex(i))) squares[i].SetActive(false);
        }

        /// <summary>城堡格是不是模型那个 L 形：拐角 anchor、它右边一格、它下边一格，一共三格。</summary>
        bool CastleIsL(out Coord anchor)
        {
            anchor = default;
            int count = 0;
            bool found = false;
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                if (!board.IsCastle(c)) continue;
                count++;
                if (!found || c.X < anchor.X || (c.X == anchor.X && c.Y > anchor.Y)) anchor = c;
                found = true;
            }
            if (count != 3) return false;
            var right = new Coord(anchor.X + 1, anchor.Y);
            var below = new Coord(anchor.X, anchor.Y - 1);
            return right.IsValid && below.IsValid && board.IsCastle(right) && board.IsCastle(below);
        }

        /// <summary>方块网格和材质只建一次（材质照着格子原来的材质抄，受不受光照不变）。</summary>
        void EnsureBlockAssets(Material baseMaterial)
        {
            if (blockMesh != null) return;
            blockMesh = BuildBlockMesh();
            blockTopMaterial = new Material(baseMaterial) { hideFlags = HideFlags.DontSave };
            blockSideMaterials = new Material[raisedSideTextures.Length];
            for (int k = 0; k < raisedSideTextures.Length; k++) blockSideMaterials[k] = TexturedMaterial(baseMaterial, raisedSideTextures[k]);
            blockSkullMaterial = raisedSkullTexture != null ? TexturedMaterial(baseMaterial, raisedSkullTexture) : null;
            var grass = new List<Material>();
            if (raisedTopTextures != null)
                foreach (var texture in raisedTopTextures)
                    if (texture != null) grass.Add(TexturedMaterial(baseMaterial, texture));
            blockGrassMaterials = grass.ToArray();
        }

        static Material TexturedMaterial(Material baseMaterial, Texture texture)
        {
            var material = new Material(baseMaterial) { hideFlags = HideFlags.DontSave };
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            return material;
        }

        /// <summary>
        /// 1 × 1 × 1 的方块，原点在顶面中心。子网格 0 = 顶面 + 底面，1–4 = +Z、+X、−Z、−X 四个侧面；
        /// 侧面的 UV 从外面看左下 (0,0) 到右上 (1,1)，贴图的顶边（草）在上面。
        /// </summary>
        static Mesh BuildBlockMesh()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var submeshes = new List<int>[5];
            for (int k = 0; k < 5; k++) submeshes[k] = new List<int>();
            void Face(Vector3 normal, Vector3 faceUp, int submesh)
            {
                var right = Vector3.Cross(faceUp, -normal);
                var center = normal * 0.5f + Vector3.down * 0.5f;
                int start = vertices.Count;
                vertices.Add(center - right * 0.5f - faceUp * 0.5f);
                vertices.Add(center - right * 0.5f + faceUp * 0.5f);
                vertices.Add(center + right * 0.5f + faceUp * 0.5f);
                vertices.Add(center + right * 0.5f - faceUp * 0.5f);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0));
                for (int k = 0; k < 4; k++) normals.Add(normal);
                submeshes[submesh].AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            Face(Vector3.up, Vector3.forward, 0);
            Face(Vector3.down, Vector3.forward, 0);
            Face(Vector3.forward, Vector3.up, 1);
            Face(Vector3.right, Vector3.up, 2);
            Face(Vector3.back, Vector3.up, 3);
            Face(Vector3.left, Vector3.up, 4);
            var mesh = new Mesh { name = "Terrain Block", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 5;
            for (int k = 0; k < 5; k++) mesh.SetTriangles(submeshes[k], k);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>城堡上方的字：城门关着写 Castle，开了写 Gate open!</summary>
        public void RefreshCastleLabel()
        {
            if (castleGate != null && board != null) castleGate.SetOpen(board.GateOpen, false);
            if (castleLabel == null || board == null) return;
            var label = castleLabel.GetComponent<TextMesh>();
            if (label == null) return;
            bool open = board.GateOpen;
            label.text = open ? "Gate open!" : "Castle";
            label.color = open ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.85f, 0.95f);
        }

        /// <summary>新出现的岩浆格（例如爆炸留下的熔岩坑）也放上特效。</summary>
        public void AddLavaEffects(IEnumerable<Coord> squares)
        {
            if (squares == null) return;
            foreach (var c in squares) SpawnLavaEffect(c, Random.Range(0.5f, 1.5f));
        }

        /// <summary>每格岩浆上放一份特效（ChessDesk.lavaEffect），旧的先清掉。</summary>
        void RebuildLavaEffects()
        {
            foreach (var fx in lavaEffects) ViewUtil.Destroy(fx);
            lavaEffects.Clear();
            lavaEffectSquares.Clear();
            if (board == null) return;
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                // 每格随机转个方向、随机快进一段：火苗各不一样、不同步，一出现就已经烧起来了
                if (LavaShown(c)) SpawnLavaEffect(c, Random.Range(2f, 6f));
            }
        }

        void SpawnLavaEffect(Coord c, float warm)
        {
            if (lavaEffect == null) return;
            var fx = ParticleFx.Spawn(lavaEffect, root, PiecePosition(c) + Vector3.up * lavaEffectLift, lavaEffectScale, Random.Range(0f, 360f));
            fx.name = $"Lava Effect {c}";
            ParticleFx.Warm(fx, warm);
            lavaEffects.Add(fx);
            lavaEffectSquares.Add(c);
        }

        /// <summary>
        /// 升起来的地形里必须框进画面的点（城堡顶的四角和 Princess 字样），坐标在 Chess 根物体的本地空间，
        /// 给 DeskCameraFit 用。没有城堡时为空。
        /// </summary>
        public List<Vector3> TallPoints()
        {
            var points = new List<Vector3>();
            if (board == null) return points;
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                if (!CastleShown(c)) continue;
                var top = SquareCenter(c) + Vector3.up * FullTop(c);
                for (int dx = -1; dx <= 1; dx += 2)
                for (int dz = -1; dz <= 1; dz += 2)
                    points.Add(ToParent(top + new Vector3(dx * 0.5f, 0, dz * 0.5f)));
            }
            if (castleLabel != null && CastleLabelPosition(true, out var labelPosition)) points.Add(ToParent(labelPosition + Vector3.up * 0.3f));
            return points;
        }

        Vector3 ToParent(Vector3 local) =>
            root.parent != null ? root.parent.InverseTransformPoint(root.TransformPoint(local)) : root.TransformPoint(local);

        /// <summary>按棋盘状态把所有棋子摆正（演出结束后调用，保证显示和逻辑一致）。</summary>
        public void SyncAll()
        {
            foreach (var piece in board.AllPieces)
            {
                pieces.TryGetValue(piece.Id, out var view);
                if (!piece.OnBoard)
                {
                    if (view != null)
                    {
                        TreeGone(piece.Id, view.Root.transform.localPosition);
                        view.Destroy();
                        pieces.Remove(piece.Id);
                    }
                    continue;
                }
                if (view == null) view = Create(piece);
                view.Root.SetActive(true);
                view.Root.transform.localScale = Vector3.one;
                view.SetPosition(PiecePosition(piece.Pos));
                Refresh(view, piece);
            }
            SyncCake();
        }

        // ---------- 蛋糕争夺 ----------

        /// <summary>棋盘上的蛋糕：借一枚外观是 cake 的假棋子来显示（PieceArt 里 cake 的图和模型）。</summary>
        PieceView cakeView;
        /// <summary>蛋糕现在停在哪（原地蹦跳以这里为准；逻辑上的位置可能已经变了、还没演到）。</summary>
        Vector3 cakeRest;
        /// <summary>掉下来、跳走、被吃、跑掉的动画正在演：这时不原地蹦跳。</summary>
        bool cakeAnimating;
        float cakeIdleTime;

        /// <summary>原地蹦一下要多少秒（在空中 + 落地压扁）。</summary>
        const float CakeHopPeriod = 0.75f;
        /// <summary>原地蹦多高。</summary>
        const float CakeHopHeight = 0.22f;
        /// <summary>一次蹦跳里有多少时间在空中（剩下的是落地压扁）。</summary>
        const float CakeHopAir = 0.62f;

        /// <summary>每帧调：蛋糕没在演别的动画时，就在原地蹦蹦跳跳（跳起来拉长一点，落地压扁一下）。</summary>
        public void UpdateCakeIdle()
        {
            if (cakeView == null || cakeView.Root == null || cakeAnimating) return;
            cakeIdleTime += Time.deltaTime;
            float u = (cakeIdleTime % CakeHopPeriod) / CakeHopPeriod;
            float height = 0f, stretch = 0f;
            if (u < CakeHopAir)
            {
                float k = u / CakeHopAir;
                height = CakeHopHeight * 4f * k * (1f - k);
                stretch = 0.08f * Mathf.Sin(k * Mathf.PI);
            }
            else
                stretch = -0.16f * Mathf.Sin((u - CakeHopAir) / (1f - CakeHopAir) * Mathf.PI);
            cakeView.SetPosition(cakeRest + Vector3.up * height);
            cakeView.Root.transform.localScale = new Vector3(1f - stretch * 0.5f, 1f + stretch, 1f - stretch * 0.5f);
        }

        /// <summary>蛋糕落在 position 上停好：以后原地蹦跳以这里为准，从落地压扁开始重新数。</summary>
        void CakeLanded(Vector3 position)
        {
            cakeRest = position;
            cakeIdleTime = 0f;
            cakeAnimating = false;
            if (cakeView == null) return;
            cakeView.SetPosition(position);
            cakeView.Root.transform.localScale = Vector3.one;
        }

        PieceView CreateCakeView(Coord at)
        {
            var fake = new Piece { Id = -1, Type = PieceType.Bishop, Side = Side.White, Pos = at, StartPos = at, Skin = "cake" };
            var view = new PieceView(factory, pieceRoot, fake);
            view.Root.name = "Cake";
            view.Refresh(fake, Stage3);
            view.SetPosition(PiecePosition(at));
            cakeRest = PiecePosition(at);
            cakeIdleTime = 0f;
            return view;
        }

        void DestroyCake()
        {
            if (cakeView != null) cakeView.Destroy();
            cakeView = null;
            cakeAnimating = false;
        }

        /// <summary>蛋糕的显示跟棋盘对齐（新开一局、整体同步时）。</summary>
        void SyncCake()
        {
            if (board == null || !board.Cake.HasValue)
            {
                DestroyCake();
                return;
            }
            if (cakeView == null) cakeView = CreateCakeView(board.Cake.Value);
            CakeLanded(PiecePosition(board.Cake.Value));
        }

        /// <summary>蛋糕从天上掉到 at，落地弹一下。</summary>
        public IEnumerator AnimateCakeDrop(Coord at, float duration)
        {
            DestroyCake();
            cakeView = CreateCakeView(at);
            cakeAnimating = true;
            var end = PiecePosition(at);
            var start = end + Vector3.up * 6f;
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                cakeView.SetPosition(Vector3.Lerp(start, end, t * t));
                yield return null;
            }
            cakeView.SetPosition(end);
            for (float t = 0; t < 1f; t += Time.deltaTime / (duration * 0.5f))
            {
                float squash = Mathf.Sin(t * Mathf.PI) * 0.2f;
                cakeView.Root.transform.localScale = new Vector3(1f + squash, 1f - squash, 1f + squash);
                yield return null;
            }
            CakeLanded(end);
        }

        /// <summary>蛋糕自己跳到隔壁格子：先蹲一下，跳起来拉长，落地压扁弹回。</summary>
        public IEnumerator AnimateCakeMove(Coord to, float duration)
        {
            if (cakeView == null) cakeView = CreateCakeView(to);
            cakeAnimating = true;
            var start = cakeRest;
            var end = PiecePosition(to);
            var t0 = cakeView.Root.transform;
            for (float t = 0; t < 1f; t += Time.deltaTime / (duration * 0.25f))
            {
                float squash = Mathf.Sin(t * Mathf.PI * 0.5f) * 0.18f;
                cakeView.SetPosition(start);
                t0.localScale = new Vector3(1f + squash * 0.5f, 1f - squash, 1f + squash * 0.5f);
                yield return null;
            }
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                cakeView.SetPosition(Vector3.Lerp(start, end, t) + Vector3.up * (0.6f * 4f * t * (1f - t)));
                float stretch = 0.12f * Mathf.Sin(t * Mathf.PI);
                t0.localScale = new Vector3(1f - stretch * 0.5f, 1f + stretch, 1f - stretch * 0.5f);
                yield return null;
            }
            cakeView.SetPosition(end);
            for (float t = 0; t < 1f; t += Time.deltaTime / (duration * 0.35f))
            {
                float squash = Mathf.Sin(t * Mathf.PI) * 0.18f;
                t0.localScale = new Vector3(1f + squash * 0.5f, 1f - squash, 1f + squash * 0.5f);
                yield return null;
            }
            CakeLanded(end);
        }

        /// <summary>蛋糕被吃掉：缩没了。</summary>
        public IEnumerator AnimateCakeTaken(float duration)
        {
            if (cakeView == null) yield break;
            cakeAnimating = true;
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                cakeView.Root.transform.localScale = Vector3.one * (1f - t);
                yield return null;
            }
            DestroyCake();
        }

        /// <summary>蛋糕跑掉：往棋盘外跳一大步，边跳边变小。</summary>
        public IEnumerator AnimateCakeEscape(float duration)
        {
            if (cakeView == null) yield break;
            cakeAnimating = true;
            var start = cakeRest;
            var outward = new Vector3(start.x, 0f, start.z);
            outward = outward.sqrMagnitude > 0.01f ? outward.normalized : Vector3.right;
            var end = start + outward * 6f;
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                cakeView.SetPosition(Vector3.Lerp(start, end, t) + Vector3.up * (2f * 4f * t * (1f - t)));
                cakeView.Root.transform.localScale = Vector3.one * (1f - t * 0.8f);
                yield return null;
            }
            DestroyCake();
        }

        PieceView ghost;
        int ghostPieceId = -1;
        Coord ghostAt;

        /// <summary>
        /// 在 at 上预览一枚（还没上棋盘的）棋子，外观换成 skin；at 为 null 时收起预览。
        /// 用一份拷贝显示，不改真正的棋子。
        /// </summary>
        public void ShowGhost(Piece piece, string skin, Coord? at)
        {
            if (piece != null && at.HasValue && ghost != null && ghostPieceId == piece.Id && ghostAt == at.Value) return;
            HideGhost();
            if (piece == null || !at.HasValue) return;
            var copy = piece.Clone();
            copy.OnBoard = true;
            copy.Pos = at.Value;
            copy.Skin = skin;
            copy.FrozenTurns = 0;
            copy.FrozenSkin = null;
            copy.WasLost = true;
            ghost = new PieceView(factory, pieceRoot, copy);
            ghost.Root.name = "Revive Preview";
            ghost.Refresh(copy, Stage3);
            ghost.SetPosition(PiecePosition(at.Value));
            ghost.MakeGhost();
            ghostPieceId = piece.Id;
            ghostAt = at.Value;
        }

        public void HideGhost()
        {
            if (ghost != null) ghost.Destroy();
            ghost = null;
            ghostPieceId = -1;
        }

        PieceView Create(Piece piece)
        {
            var view = new PieceView(factory, pieceRoot, piece);
            view.SetPosition(PiecePosition(piece.Pos));
            pieces[piece.Id] = view;
            return view;
        }

        /// <summary>棋盘上有棋子用 3D 模型显示（例如主教变体、消防栓、树）。</summary>
        public bool AnyModel
        {
            get
            {
                foreach (var view in pieces.Values)
                    if (view.HasModel && view.Root.activeSelf) return true;
                return false;
            }
        }

        /// <summary>棋盘已经是第三阶段：棋子换成 3D 模型。</summary>
        bool Stage3 => board != null && board.Stage3 && stage3Shown;

        public void RefreshPiece(int id)
        {
            if (pieces.TryGetValue(id, out var view)) Refresh(view, board.GetPiece(id));
        }

        /// <summary>刷新棋子的显示；兵变成树、树变回兵时在那一格播一次树特效。</summary>
        void Refresh(PieceView view, Piece piece)
        {
            view.Refresh(piece, Stage3);
            // 冰化了（或者棋子没了）：插着的冰枪碎掉
            bool ice = piece.OnBoard && piece.IsFrozen && piece.FrozenSkin == IceLanceRule.Ice;
            if (!ice && iceLances.TryGetValue(piece.Id, out var lance))
            {
                iceLances.Remove(piece.Id);
                if (lance != null)
                {
                    if (piece.OnBoard && !quietTrees)
                    {
                        PlayIceBurst(root.InverseTransformPoint(lance.transform.position));
                        iceShattered = true;
                    }
                    ViewUtil.Destroy(lance);
                }
            }
            bool tree = piece.OnBoard && piece.IsFrozen && piece.FrozenSkin == "tree";
            treeShown.TryGetValue(piece.Id, out bool was);
            if (tree == was) return;
            treeShown[piece.Id] = tree;
            if (quietTrees) return;
            PlayTreeEffect(PiecePosition(piece.Pos));
            if (!tree) treeVanished = true;
        }

        /// <summary>棋子离开棋盘（被吃、掉进岩浆）时它要是树，也播一次树特效。</summary>
        void TreeGone(int id, Vector3 localPosition)
        {
            if (!treeShown.TryGetValue(id, out bool was)) return;
            treeShown.Remove(id);
            if (!was || quietTrees) return;
            PlayTreeEffect(localPosition);
            treeVanished = true;
        }

        /// <summary>消防栓从 from 朝 toward 那一格喷水的动画（长度固定，不等它播完）。</summary>
        public void PlayHydrantSpray(Coord from, Coord toward) => SpawnHydrantSpray(from, toward);

        LineSpriteAnimation SpawnHydrantSpray(Coord from, Coord toward)
        {
            if (hydrantSprayFrames == null || hydrantSprayFrames.Length == 0) return null;
            var localDirection = (SquareCenter(toward) - SquareCenter(from)).normalized;
            // 起点沿喷水方向往前挪一点，水柱不会从消防栓身体里冒出来
            var start = PiecePosition(from) + Vector3.up * hydrantSprayHeight + localDirection * hydrantSprayOffset;
            var direction = root.TransformDirection(localDirection);
            var spray = LineSpriteAnimation.Play(root, start, direction, hydrantSprayFrames, hydrantSprayFps, factory.Camera);
            spray.name = "Hydrant Spray";
            return spray;
        }

        /// <summary>棋子变回原来的样子（例如喷完火的龙变回马）：和树出现、消失一样冒一团粉尘。</summary>
        public void PlayRevertEffect(int id)
        {
            if (pieces.TryGetValue(id, out var view)) PlayTreeEffect(view.Root.transform.localPosition);
        }

        // ---------- 王后的冰枪 ----------

        /// <summary>
        /// 一根冰枪从 fromWorld（王后头顶）沿一道低弧线飞到棋子身上，扎进去一点，然后一直插在棋子身上（挂在棋子下面），
        /// 解冻时在 Refresh 里碎掉。扎中时播一次碎冰和雾。没配冰枪特效就什么都不做。
        /// </summary>
        public IEnumerator AnimateIceLance(int targetId, Vector3 fromWorld)
        {
            if (iceLancePrefab == null || !pieces.TryGetValue(targetId, out var view) || view.Root == null) yield break;
            var bounds = PieceBounds(view);
            var lance = CreateIceLance(out var tipLocal);
            if (lance == null) yield break;

            // 扎在棋子上半身，往里扎 iceLanceDepth
            var hit = bounds.center + Vector3.up * bounds.extents.y * 0.3f;
            var end = hit + (hit - fromWorld).normalized * iceLanceDepth;
            float arc = Mathf.Max(0.4f, Vector3.Distance(fromWorld, end) * 0.12f);

            float duration = Mathf.Max(0.05f, iceLanceFlight);
            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                PlaceLance(lance, tipLocal, fromWorld, end, arc, t);
                yield return null;
            }
            PlaceLance(lance, tipLocal, fromWorld, end, arc, 1f);

            // 插在棋子身上：挂到棋子下面，被推开、被吹走时一起走；同一枚棋子再被扎一次就换成新的
            if (iceLances.TryGetValue(targetId, out var old) && old != null) ViewUtil.Destroy(old);
            lance.transform.SetParent(view.Root.transform, true);
            iceLances[targetId] = lance;
            PlayIceBurst(root.InverseTransformPoint(hit));
            // 扎中的一刻变蓝、地上出现回合数
            Refresh(view, board.GetPiece(targetId));
        }

        static Vector3 ArcPoint(Vector3 from, Vector3 to, float arc, float t) =>
            Vector3.Lerp(from, to, t) + Vector3.up * (arc * 4f * t * (1f - t));

        /// <summary>把冰枪的枪尖放在弧线上 t 处，枪身顺着飞行方向。</summary>
        static void PlaceLance(GameObject lance, Vector3 tipLocal, Vector3 from, Vector3 to, float arc, float t)
        {
            t = Mathf.Clamp01(t);
            var tip = ArcPoint(from, to, arc, t);
            var direction = t < 0.99f ? ArcPoint(from, to, arc, t + 0.01f) - tip : tip - ArcPoint(from, to, arc, t - 0.01f);
            var rotation = Quaternion.FromToRotation(Vector3.right, direction.normalized);
            lance.transform.SetPositionAndRotation(tip - rotation * Vector3.Scale(tipLocal, lance.transform.lossyScale), rotation);
        }

        /// <summary>冰枪模型：用 IceLance 特效里粒子用的那个模型和材质，做成普通物体。tipLocal = 枪尖在模型里的位置（模型沿 +X 方向）。</summary>
        GameObject CreateIceLance(out Vector3 tipLocal)
        {
            tipLocal = default;
            var source = iceLancePrefab.GetComponentInChildren<ParticleSystemRenderer>();
            if (source == null || source.mesh == null) return null;
            var mesh = source.mesh;
            var go = new GameObject("Ice Lance", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float length = Mathf.Max(0.01f, mesh.bounds.size.x);
            go.transform.localScale = Vector3.one * (iceLanceLength / length / Mathf.Max(0.0001f, root.lossyScale.x));
            tipLocal = new Vector3(mesh.bounds.max.x, mesh.bounds.center.y, mesh.bounds.center.z);
            return go;
        }

        /// <summary>碎冰和雾：IceLance 特效里除了飞出去的冰枪和中间那颗冰球，其余的粒子只播一小下。</summary>
        void PlayIceBurst(Vector3 localPosition)
        {
            if (iceLancePrefab == null) return;
            var fx = ParticleFx.Spawn(iceLancePrefab, root, localPosition, iceBurstScale, Random.Range(0f, 360f));
            fx.name = "Ice Burst";
            if (fx.TryGetComponent<ParticleSystem>(out var lances))
            {
                var emission = lances.emission;
                emission.enabled = false;
            }
            var ball = fx.transform.Find("IceBall");
            if (ball != null) ball.gameObject.SetActive(false);
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.duration = Mathf.Min(main.duration, 0.3f);
            }
            ParticleFx.PlayOnce(fx);
        }

        /// <summary>棋子看得见的部分的包围盒（世界坐标），不算插在身上的冰枪。</summary>
        static Bounds PieceBounds(PieceView view)
        {
            var bounds = new Bounds(view.Root.transform.position + Vector3.up * 0.4f, Vector3.one * 0.8f);
            bool any = false;
            foreach (var r in view.Root.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.name == "Ice Lance") continue;
                if (!any) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                any = true;
            }
            return bounds;
        }

        void PlayTreeEffect(Vector3 localPosition)
        {
            if (treeEffect == null) return;
            var fx = ParticleFx.Spawn(treeEffect, root, localPosition, treeEffectScale, Random.Range(0f, 360f));
            fx.name = "Tree Effect";
            // DustExplosion 里的冲击波扭曲圈太大（缩小后半径还有 4 格左右），关掉，只留粉尘和火星
            var shockwave = fx.transform.Find("Shockwave");
            if (shockwave != null) shockwave.gameObject.SetActive(false);
            ParticleFx.PlayOnce(fx);
        }

        /// <summary>
        /// 格子着色。优先级：岩浆 > 城堡 > 被将军的王 > 点选目标 > 可吃 > 可走 > 选中 > 上一步 > 普通。
        /// 第三阶段献祭完成前，我方还去不了的对面格子会暗一些；高原是岩石色。
        /// 有棋盘图时平地格子藏在图下面，这些颜色改成盖在图上的半透明色块（岩浆不透明）。
        /// </summary>
        /// <param name="effect">
        /// 消防栓、青蛙的预览：会被喷开、拉过来的棋子在 From，落到 To；Burns = 落进岩浆（To 标红）。
        /// </param>
        /// <param name="affected">技能预览：会被打到的格子（敌人红、自己人黄、空格淡红）。</param>
        /// <param name="moveLike">像走法一样显示的技能目标（象的光束）：空格绿、敌人红、自己人橙。</param>
        /// <param name="effectArrow">effect 的箭头颜色（消防栓蓝、青蛙绿）；会掉进岩浆时箭头一律红色。</param>
        public void Highlight(Coord? selected, IEnumerable<Move> moves, IEnumerable<Coord> pickOptions, Move? lastMove, Coord? danger = null,
            (Coord From, Coord To, bool Burns)? effect = null, IEnumerable<Coord> affected = null, IEnumerable<Coord> moveLike = null,
            Color? effectArrow = null, bool effectGlow = false)
        {
            ShowEffectArrow(effect, effectArrow);
            SetPickFrames(pickOptions, moveLike, effectGlow && effect.HasValue ? new[] { effect.Value.From, effect.Value.To } : null);
            var colors = new Color[64];
            var marks = new Color[64]; // 有棋盘图时的色块，alpha = 0 表示不显示
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                bool dark = (c.X + c.Y) % 2 == 0;
                colors[i] = dark ? Dark : Light;
                if (Stage3)
                {
                    if (board.Height(c) > 0) colors[i] = hasBoardArt ? Color.Lerp(Rock, Color.black, dark ? 0.12f : 0f) : Color.Lerp(colors[i], Rock, 0.6f);
                }
            }
            if (lastMove.HasValue)
            {
                Mark(colors, marks, lastMove.Value.From.Index, LastMove, 0.6f, 0.4f);
                Mark(colors, marks, lastMove.Value.To.Index, LastMove, 0.6f, 0.4f);
            }
            if (selected.HasValue) Mark(colors, marks, selected.Value.Index, Selected, 1f, 0.55f);
            if (moves != null)
                foreach (var m in moves)
                    Mark(colors, marks, m.To.Index, board.PieceAt(m.To) != null || board.IsLava(m.To) || board.IsCake(m.To) ? CaptureTarget : MoveTarget, 1f, 0.55f);
            // 第三阶段可选格子不再上底色（会盖住草地，红色呼吸灯就看不出来了），只靠呼吸灯；会打到自己人的警告色照旧
            if (pickOptions != null && !Stage3)
                foreach (var c in pickOptions)
                    Mark(colors, marks, c.Index, PickTarget, 1f, 0.55f);
            if (moveLike != null)
                foreach (var c in moveLike)
                {
                    var occupant = board?.PieceAt(c);
                    var color = occupant == null ? MoveTarget : occupant.Side == board.Rescuer ? FriendlyFire : CaptureTarget;
                    if (Stage3 && color != FriendlyFire) continue;
                    Mark(colors, marks, c.Index, color, 1f, 0.55f);
                }
            if (danger.HasValue) Mark(colors, marks, danger.Value.Index, Danger, 1f, 0.6f);
            foreach (var c in warnings) Mark(colors, marks, c.Index, Warning, 0.7f, 0.5f);
            if (affected != null)
                foreach (var c in affected)
                {
                    var occupant = board?.PieceAt(c);
                    var color = occupant == null ? AffectEmpty : occupant.Side == board.Rescuer ? AffectOwn : AffectEnemy;
                    Mark(colors, marks, c.Index, color, 0.85f, occupant == null ? 0.4f : 0.7f);
                }
            bool gateOpen = board != null && board.GateOpen;
            for (int i = 0; i < 64; i++)
            {
                var c = Coord.FromIndex(i);
                if (CastleShown(c))
                {
                    colors[i] = gateOpen ? Color.Lerp(CastleStone, GateOpenColor, 0.6f) : CastleStone;
                    // 有城堡模型时石块藏起来了，改在平台顶面盖色块：城门开了整块泛绿，能走进去的格子再亮一些
                    marks[i] = castleModel != null && gateOpen ? new Color(GateOpenColor.r, GateOpenColor.g, GateOpenColor.b, 0.3f) : Color.clear;
                    if (pickOptions != null)
                        foreach (var o in pickOptions)
                            if (o == c)
                            {
                                colors[i] = Color.Lerp(colors[i], PickTarget, 0.6f);
                                if (castleModel != null) marks[i] = new Color(PickTarget.r, PickTarget.g, PickTarget.b, 0.55f);
                            }
                    if (moves != null)
                        foreach (var m in moves)
                            if (m.To == c)
                            {
                                colors[i] = Color.Lerp(colors[i], MoveTarget, 0.7f);
                                if (castleModel != null) marks[i] = new Color(MoveTarget.r, MoveTarget.g, MoveTarget.b, 0.55f);
                            }
                }
                if (LavaShown(c))
                {
                    colors[i] = Lava;
                    marks[i] = colors[i];
                }
                if (effect.HasValue)
                {
                    if (i == effect.Value.From.Index) Mark(colors, marks, i, EffectTarget, 1f, 0.6f);
                    if (i == effect.Value.To.Index) Mark(colors, marks, i, effect.Value.Burns ? Danger : EffectTarget, 1f, effect.Value.Burns ? 0.85f : 0.4f);
                }
                factory.SetColor(squares[i], colors[i]);
                // 贴图方块只给顶面上色，侧面保持贴图原色
                if (terrainTops[i] != null)
                {
                    // 顶面贴了草地、又有色块盖在上面显示高亮时，草保持原色（不然会被染成地块的底色）
                    var top = blockGrassMaterials.Length > 0 && overlays != null ? Color.white * raisedTopBrightness : colors[i];
                    top.a = 1f;
                    topBlock.Clear();
                    topBlock.SetColor("_BaseColor", top);
                    topBlock.SetColor("_Color", top);
                    terrainTops[i].SetPropertyBlock(topBlock, 0);
                }
                if (overlays != null)
                {
                    overlays[i].enabled = marks[i].a > 0f;
                    overlays[i].color = marks[i];
                }
            }
        }

        // ---------- 选格子时的方形呼吸灯 ----------

        /// <summary>呼吸灯一呼一吸几秒。</summary>
        const float PickGlowPeriod = 1.6f;
        /// <summary>呼吸灯最暗、最亮时的透明度。</summary>
        const float PickGlowMinAlpha = 0.25f, PickGlowMaxAlpha = 0.9f;
        /// <summary>最亮时比最暗时大多少（0.1 = 大 10%）。</summary>
        const float PickGlowGrow = 0.08f;
        /// <summary>呼吸灯的颜色：第一、二阶段棋盘本身是红白格，用金色；第三阶段是草地，用红色。</summary>
        static readonly Color PickGlowGold = new Color(1f, 0.82f, 0.2f), PickGlowRed = new Color(1f, 0.12f, 0.08f);
        /// <summary>呼吸灯贴在格子顶面上方多高（盖在色块上面、棋子下面）。</summary>
        const float PickGlowLift = 0.008f;
        static Sprite pickGlowSprite;
        readonly List<SpriteRenderer> pickGlows = new List<SpriteRenderer>();
        readonly List<float> pickGlowPhases = new List<float>();
        readonly List<Coord> pickGlowSquares = new List<Coord>();

        /// <summary>
        /// 每个能点的格子（选目标时的可选格子，包括像走法一样显示的马的火龙、象的光束）上放一个方形呼吸灯；
        /// 两个都是 null 时收起来。跟着 Highlight 一起换，不用另外管。
        /// </summary>
        /// <param name="effectSquares">走棋预览里会被波及的格子（消防栓：被喷的目标、被冲到的格子；青蛙：被吃的目标、青蛙的落点），也亮呼吸灯。</param>
        void SetPickFrames(IEnumerable<Coord> pickOptions, IEnumerable<Coord> moveLike, IEnumerable<Coord> effectSquares = null)
        {
            pickGlowSquares.Clear();
            if (pickOptions != null) pickGlowSquares.AddRange(pickOptions);
            foreach (var list in new[] { moveLike, effectSquares })
                if (list != null)
                    foreach (var c in list)
                        if (!pickGlowSquares.Contains(c)) pickGlowSquares.Add(c);
            if (pickGlowSprite == null) pickGlowSprite = MakePickGlowSprite();
            while (pickGlows.Count < pickGlowSquares.Count)
            {
                var glow = FlatSprite("Pick Glow", pickGlowSprite, Vector3.zero, -9);
                glow.enabled = false;
                pickGlows.Add(glow);
                // 几格各自错开一点，不会整齐地一起闪
                pickGlowPhases.Add(Random.value * Mathf.PI * 2f);
            }
            for (int i = 0; i < pickGlows.Count; i++) pickGlows[i].enabled = i < pickGlowSquares.Count;
            UpdatePickFrames(null);
        }

        /// <summary>
        /// 每帧调：呼吸灯的亮度和大小慢慢一涨一落。hovered 是鼠标指着的格子：那一格停在最亮最大，其他的暗下去一些。
        /// </summary>
        public void UpdatePickFrames(Coord? hovered)
        {
            if (pickGlowSquares.Count == 0) return;
            bool anyHovered = hovered.HasValue && pickGlowSquares.Contains(hovered.Value);
            for (int i = 0; i < pickGlowSquares.Count && i < pickGlows.Count; i++)
            {
                var glow = pickGlows[i];
                var c = pickGlowSquares[i];
                bool on = anyHovered && c == hovered.Value;
                float t = on ? 1f : (Mathf.Sin(Time.time * Mathf.PI * 2f / PickGlowPeriod + pickGlowPhases[i]) + 1f) * 0.5f;
                var color = Stage3 ? PickGlowRed : PickGlowGold;
                color.a = on ? 1f : Mathf.Lerp(PickGlowMinAlpha, PickGlowMaxAlpha, t) * (anyHovered ? 0.5f : 1f);
                glow.color = color;
                glow.transform.localScale = Vector3.one * (0.92f * (1f + PickGlowGrow * t));
                // 第三阶段地形升起来时跟着格子顶面走
                glow.transform.localPosition = SquareCenter(c) + Vector3.up * (TopOf(c) + PickGlowLift);
            }
        }

        /// <summary>
        /// 方形呼吸灯的贴图（白色，颜色由 SpriteRenderer 染）：圆角方框的边上最亮，往格子里面慢慢变淡，框外面没有光。
        /// </summary>
        static Sprite MakePickGlowSprite()
        {
            const int size = 128;
            const float half = 0.96f, radius = 0.14f, fade = 0.45f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Pick Glow", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) / size * 2f - 1f, py = (y + 0.5f) / size * 2f - 1f;
                    // 到圆角方框的距离：框上为 0，里面为负，外面为正
                    float qx = Mathf.Abs(px) - (half - radius), qy = Mathf.Abs(py) - (half - radius);
                    float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    // 里面：从框往里按指数慢慢变淡；外面：一两个像素内收掉（不留锯齿）
                    float a = d <= 0f ? Mathf.Exp(d / fade * 2.3f) : Mathf.Clamp01(1f - d / 0.03f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        // ---------- 消防栓、青蛙预览的箭头 ----------

        GameObject effectArrow;
        Mesh effectArrowMesh;
        const float ArrowShaftWidth = 0.06f, ArrowHeadLength = 0.22f, ArrowHeadWidth = 0.24f;
        /// <summary>箭头两头离格子中心留的空：起点让开被推的棋子脚下一点，箭头尖停在落点格子里。</summary>
        const float ArrowStartGap = 0.28f, ArrowEndGap = 0.18f;

        /// <summary>
        /// 被推开、拉过来的棋子从 From 指到 To 的扁平箭头，平铺在格子上（不跟着镜头转）。
        /// 第三阶段地形有高低：箭头抬到沿途最高的那一格上面，不插进地里。effect 为空就藏起来。
        /// </summary>
        void ShowEffectArrow((Coord From, Coord To, bool Burns)? effect, Color? color)
        {
            if (!effect.HasValue || effect.Value.From == effect.Value.To)
            {
                if (effectArrow != null) effectArrow.SetActive(false);
                return;
            }
            if (effectArrow == null)
            {
                effectArrow = factory.Primitive(PrimitiveType.Quad, root, Vector3.zero, Vector3.one);
                effectArrow.name = "Effect Arrow";
                effectArrowMesh = new Mesh { name = "Effect Arrow" };
                effectArrow.GetComponent<MeshFilter>().sharedMesh = effectArrowMesh;
            }

            var from = effect.Value.From;
            var to = effect.Value.To;
            var start = SquareCenter(from);
            var end = SquareCenter(to);
            var flat = end - start;
            float length = flat.magnitude - ArrowStartGap - ArrowEndGap;
            var dir = flat.normalized;

            // 沿途最高的一格（推开最多 2 格，直线或斜线，一格一格走过去）
            float top = 0f;
            int dx = System.Math.Sign(to.X - from.X), dy = System.Math.Sign(to.Y - from.Y);
            for (var c = from; ; c = new Coord(c.X + dx, c.Y + dy))
            {
                top = Mathf.Max(top, TopOf(c));
                if (c == to || !c.IsValid) break;
            }

            BuildArrowMesh(effectArrowMesh, Mathf.Max(ArrowHeadLength, length));
            var t = effectArrow.transform;
            t.localPosition = start + dir * ArrowStartGap + Vector3.up * (top + 0.03f);
            t.localRotation = Quaternion.LookRotation(dir, Vector3.up);
            t.localScale = Vector3.one;
            factory.SetColor(effectArrow, effect.Value.Burns ? Danger : color ?? EffectTarget);
            effectArrow.SetActive(true);
        }

        /// <summary>躺平的箭头（XZ 平面，从原点指向 +Z，总长 length）：一根杆子加一个三角形的头，正反两面都画。</summary>
        static void BuildArrowMesh(Mesh mesh, float length)
        {
            float shaftEnd = Mathf.Max(0f, length - ArrowHeadLength);
            float w = ArrowShaftWidth / 2f, hw = ArrowHeadWidth / 2f;
            var v = new[]
            {
                new Vector3(-w, 0, 0), new Vector3(w, 0, 0), new Vector3(w, 0, shaftEnd), new Vector3(-w, 0, shaftEnd),
                new Vector3(-hw, 0, shaftEnd), new Vector3(hw, 0, shaftEnd), new Vector3(0, 0, length),
            };
            var up = new[] { 0, 3, 2, 0, 2, 1, 4, 6, 5 };
            var tris = new int[up.Length * 2];
            for (int i = 0; i < up.Length; i += 3)
            {
                tris[i] = up[i]; tris[i + 1] = up[i + 1]; tris[i + 2] = up[i + 2];
                // 反面：同样三个点倒过来
                tris[up.Length + i] = up[i]; tris[up.Length + i + 1] = up[i + 2]; tris[up.Length + i + 2] = up[i + 1];
            }
            mesh.Clear();
            mesh.vertices = v;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        /// <summary>一直标着的格子（王后预告要打的格子），下次 Highlight 时生效。</summary>
        public void SetWarnings(IEnumerable<Coord> squares)
        {
            warnings.Clear();
            if (squares != null) warnings.AddRange(squares);
        }

        /// <summary>没有棋盘图时把格子颜色往 color 混 blend；有棋盘图时在格子上盖一层 alpha 为 overlayAlpha 的色块。</summary>
        void Mark(Color[] colors, Color[] marks, int index, Color color, float blend, float overlayAlpha)
        {
            colors[index] = Color.Lerp(colors[index], color, blend);
            if (hasBoardArt) marks[index] = new Color(color.r, color.g, color.b, overlayAlpha);
        }

        // ---------- 演出 ----------

        /// <summary>潮湿的棋子遇火爆炸、自爆：在 at 播一次爆炸特效。</summary>
        public void PlayExplosion(Coord at)
        {
            if (explosionEffect == null) return;
            var fx = ParticleFx.Spawn(explosionEffect, root, PiecePosition(at) + Vector3.up * 0.3f, explosionEffectScale, Random.Range(0f, 360f));
            fx.name = "Explosion Effect";
            // SmallExplosion 的冲击波扭曲球太大，盖住一大片棋盘，关掉
            var shockwave = fx.transform.Find("Shockwave");
            if (shockwave != null) shockwave.gameObject.SetActive(false);
            ParticleFx.PlayOnce(fx);
        }

        /// <summary>下雨：在棋盘上空播一段雨，duration 秒后停。</summary>
        public void PlayRain()
        {
            if (rainEffect == null) return;
            float top = 0f;
            if (board != null)
                for (int i = 0; i < 64; i++) top = Mathf.Max(top, TopOf(Coord.FromIndex(i)));
            var fx = ParticleFx.Spawn(rainEffect, root, Vector3.up * (top + 4f), rainEffectScale);
            fx.name = "Rain Effect";
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var shape = ps.shape;
                if (shape.enabled && shape.shapeType == ParticleSystemShapeType.Box) shape.scale = new Vector3(9f, 0.1f, 9f) / Mathf.Max(0.01f, rainEffectScale);
                ps.Play(false);
            }
            // 循环的雨下 rainDuration 秒后停止发射，已经落下的雨点落完再删
            fx.AddComponent<StopAfter>().seconds = Mathf.Max(0.5f, rainDuration);
            Object.Destroy(fx, Mathf.Max(0.5f, rainDuration) + 3f);
        }

        /// <summary>
        /// 象的光束：配了 beamEffect（EarthShatter）时，从象脚下沿斜线一路裂到 to；
        /// 没配就是一根发光的细条从 from 打到 to，duration 秒内变细消失。
        /// </summary>
        public IEnumerator AnimateBeam(Coord from, Coord to, float duration)
        {
            if (beamEffect != null)
            {
                float travel = Mathf.Max(0.1f, beamEffectTravel);
                var fx = ParticleFx.Spawn(beamEffect, root, PiecePosition(from), beamEffectScale);
                fx.name = "Bishop Beam";
                // EarthShatter：一颗“头”粒子往前冲，石刺、裂缝、火球都是它的子发射器，沿着它走过的路冒出来。
                // 头自己带的速度会往旁边偏，这里让头跟着物体走（本地空间、不自己动），
                // 再把物体沿斜线（贴着地面，高地上抬高）从象挪到尽头；朝向取水平方向，石刺保持竖直
                var flat = SquareCenter(to) - SquareCenter(from);
                fx.transform.localRotation = Quaternion.LookRotation(flat.normalized);
                var head = fx.GetComponent<ParticleSystem>();
                if (head != null)
                {
                    var main = head.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.startSpeed = 0f;
                    main.startLifetime = travel + 0.1f;
                    var velocity = head.velocityOverLifetime;
                    velocity.enabled = false;
                }
                ParticleFx.PlayOnce(fx);
                for (float t = 0; t < travel; t += Time.deltaTime)
                {
                    float u = t / travel;
                    var c = new Coord(from.X + Mathf.RoundToInt((to.X - from.X) * u), from.Y + Mathf.RoundToInt((to.Y - from.Y) * u));
                    var p = Vector3.Lerp(SquareCenter(from), SquareCenter(to), u);
                    p.y = TopOf(c.IsValid ? c : to);
                    if (fx != null) fx.transform.localPosition = p;
                    yield return null;
                }
                if (fx != null)
                {
                    fx.transform.localPosition = PiecePosition(to);
                    // 到头了就不再冒新的石刺，已经冒出来的自己落下消失
                    foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
                yield break;
            }
            var start = PiecePosition(from) + Vector3.up * 0.45f;
            var end = PiecePosition(to) + Vector3.up * 0.45f;
            var beam = factory.Primitive(PrimitiveType.Cube, root, (start + end) / 2, new Vector3(0.12f, 0.12f, (end - start).magnitude + 0.5f));
            beam.name = "Bishop Beam";
            beam.transform.localRotation = Quaternion.LookRotation(end - start);
            factory.SetColor(beam, beamColor);
            var renderer = beam.GetComponent<Renderer>();
            if (renderer != null) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, duration))
            {
                float w = 0.18f * (1f - t * t);
                beam.transform.localScale = new Vector3(w, w, beam.transform.localScale.z);
                yield return null;
            }
            ViewUtil.Destroy(beam);
        }

        /// <summary>FlameThrower 特效缩放为 1 时火大约喷多远（速度 8 × 寿命 1.25 ≈ 10，取 8 让火头刚好扫到目标）。</summary>
        const float DragonFlameReachAtScale1 = 8f;

        /// <summary>
        /// 马放火龙：先垂直升空，朝目标喷火（dragonFlame 特效），火喷到时目标开始被烧掉（whileBurning，例如溶解），
        /// 烧完停火、落回原位。没有喷火特效时只烧，不升空。
        /// </summary>
        public IEnumerator AnimateDragonAttack(int knightId, int victimId, Coord target, System.Func<IEnumerator> whileBurning)
        {
            if (dragonFlame == null || !pieces.TryGetValue(knightId, out var view))
            {
                if (whileBurning != null) yield return whileBurning();
                yield break;
            }
            var start = view.Root.transform.localPosition;
            var high = start + Vector3.up * dragonRise;
            // 升空
            const float rise = 0.35f, land = 0.3f;
            for (float t = 0; t < 1f; t += Time.deltaTime / rise)
            {
                view.Root.transform.localPosition = Vector3.Lerp(start, high, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            view.Root.transform.localPosition = high;

            // 从马的上半身朝目标的身体中间喷
            var mouth = PieceBounds(view).center + Vector3.up * 0.1f;
            var aim = pieces.TryGetValue(victimId, out var victimView) ? PieceBounds(victimView).center
                : root.TransformPoint(PiecePosition(target) + Vector3.up * 0.4f);
            var dir = aim - mouth;
            float distance = Mathf.Max(0.5f, dir.magnitude);
            float scale = dragonFlameScale * distance / DragonFlameReachAtScale1 / Mathf.Max(1e-4f, root.lossyScale.x);
            var fx = ParticleFx.Spawn(dragonFlame, root, root.InverseTransformPoint(mouth), scale);
            fx.name = "Dragon Flame";
            fx.transform.rotation = Quaternion.LookRotation(dir.normalized);
            yield return new WaitForSeconds(0.35f);
            if (whileBurning != null) yield return whileBurning();
            // 停火（已经喷出去的火自己烧完），落地
            if (fx != null)
            {
                foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                Object.Destroy(fx, 2.5f);
            }
            for (float t = 0; t < 1f; t += Time.deltaTime / land)
            {
                if (view.Root == null) yield break;
                view.Root.transform.localPosition = Vector3.Lerp(high, start, t * t);
                yield return null;
            }
            if (view.Root != null) view.Root.transform.localPosition = start;
        }

        // ---------- 技能预览（选目标时鼠标停在格子上，循环演一遍） ----------

        readonly List<GameObject> demoFx = new List<GameObject>();

        /// <summary>技能预览的特效有多透明（1 = 和真的一样，越小越淡），像复活的半透明预览一样。</summary>
        const float DemoAlpha = 0.4f;

        /// <summary>
        /// 光束预览：和真的一样从象沿斜线冲到尽头，只是半透明、不打死任何东西。
        /// 等这一遍的特效（石刺、火星）全部消失了才结束，下一遍不会叠在上一遍上面。没有光束特效时什么都不演。
        /// </summary>
        public IEnumerator DemoBeam(Coord from, Coord to)
        {
            if (beamEffect == null) yield break;
            float travel = Mathf.Max(0.1f, beamEffectTravel);
            var fx = ParticleFx.Spawn(beamEffect, root, PiecePosition(from), beamEffectScale);
            fx.name = "Skill Demo Beam";
            demoFx.Add(fx);
            var flat = SquareCenter(to) - SquareCenter(from);
            fx.transform.localRotation = Quaternion.LookRotation(flat.normalized);
            var head = fx.GetComponent<ParticleSystem>();
            if (head != null)
            {
                var main = head.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startSpeed = 0f;
                main.startLifetime = travel + 0.1f;
                var velocity = head.velocityOverLifetime;
                velocity.enabled = false;
            }
            MakeGhostFx(fx, DemoAlpha);
            ParticleFx.PlayOnce(fx);
            for (float t = 0; t < travel; t += Time.deltaTime)
            {
                if (fx == null) yield break;
                float u = t / travel;
                var c = new Coord(from.X + Mathf.RoundToInt((to.X - from.X) * u), from.Y + Mathf.RoundToInt((to.Y - from.Y) * u));
                var p = Vector3.Lerp(SquareCenter(from), SquareCenter(to), u);
                p.y = TopOf(c.IsValid ? c : to);
                fx.transform.localPosition = p;
                yield return null;
            }
            if (fx == null) yield break;
            fx.transform.localPosition = PiecePosition(to);
            var systems = fx.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var ps in systems) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            // 等所有粒子都消失（PlayOnce 之后会自己删掉整个物体，这里不等那么久，没有活着的粒子就算完）
            while (fx != null)
            {
                bool alive = false;
                foreach (var ps in systems) if (ps != null && ps.IsAlive(false)) { alive = true; break; }
                if (!alive) break;
                yield return null;
            }
            if (fx != null) ViewUtil.Destroy(fx);
            demoFx.Remove(fx);
        }

        /// <summary>把一个特效的所有粒子调成半透明（起始颜色的透明度 × alpha，材质颜色也乘上，粒子包有的材质只认材质颜色）。</summary>
        static void MakeGhostFx(GameObject fx, float alpha)
        {
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startColor = ScaleAlpha(main.startColor, alpha);
            }
            var block = new MaterialPropertyBlock();
            foreach (var r in fx.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                var material = r.sharedMaterial;
                if (material == null) continue;
                r.GetPropertyBlock(block);
                foreach (var name in new[] { "_BaseColor", "_TintColor", "_Color" })
                {
                    if (!material.HasProperty(name)) continue;
                    var color = material.GetColor(name);
                    color.a *= alpha;
                    block.SetColor(name, color);
                }
                r.SetPropertyBlock(block);
            }
        }

        static ParticleSystem.MinMaxGradient ScaleAlpha(ParticleSystem.MinMaxGradient g, float k)
        {
            Color Scale(Color c) { c.a *= k; return c; }
            Gradient ScaleGradient(Gradient source)
            {
                if (source == null) return null;
                var keys = source.alphaKeys;
                for (int i = 0; i < keys.Length; i++) keys[i].alpha *= k;
                var result = new Gradient { mode = source.mode };
                result.SetKeys(source.colorKeys, keys);
                return result;
            }
            switch (g.mode)
            {
                case ParticleSystemGradientMode.Color: return new ParticleSystem.MinMaxGradient(Scale(g.color));
                case ParticleSystemGradientMode.TwoColors: return new ParticleSystem.MinMaxGradient(Scale(g.colorMin), Scale(g.colorMax));
                case ParticleSystemGradientMode.Gradient: return new ParticleSystem.MinMaxGradient(ScaleGradient(g.gradient));
                case ParticleSystemGradientMode.TwoGradients: return new ParticleSystem.MinMaxGradient(ScaleGradient(g.gradientMin), ScaleGradient(g.gradientMax));
                default:
                    return new ParticleSystem.MinMaxGradient(ScaleGradient(g.gradient)) { mode = ParticleSystemGradientMode.RandomColor };
            }
        }

        PieceView demoClone;
        PieceView demoHidden;

        /// <summary>
        /// 火龙预览：目标原地溶解（和真的被烧掉一样，只是用一个替身演，真的棋子先藏起来），
        /// 溶解完停一下，目标重新出现。马保持原样。
        /// </summary>
        public IEnumerator DemoDragon(int knightId, Coord victim)
        {
            var target = board != null ? board.PieceAt(victim) : null;
            if (target != null && dissolveMaterial != null && pieces.TryGetValue(target.Id, out var real))
            {
                var copy = target.Clone();
                demoClone = new PieceView(factory, pieceRoot, copy);
                demoClone.Root.name = "Skill Demo Dissolve";
                demoClone.Refresh(copy, Stage3);
                demoClone.Root.transform.localPosition = real.Root.transform.localPosition;
                demoHidden = real;
                real.Root.SetActive(false);
                // 预览只溶解，不飘火星
                yield return Dissolve(demoClone, false);
                RemoveDemoClone();
                yield return new WaitForSeconds(0.3f);
            }
        }

        /// <summary>幽灵预览有多透明。</summary>
        const float GhostAlpha = 0.5f;
        /// <summary>幽灵青蛙跳过去时跳多高。</summary>
        const float FrogHopHeight = 0.8f;

        static Material ghostMaterial;
        readonly List<PieceView> demoGhosts = new List<PieceView>();
        readonly List<Material> demoGhostMaterials = new List<Material>();

        /// <summary>在 at 上摆一枚 piece 的半透明幽灵（一份拷贝，不改真的棋子）。幽灵材质没找到时返回 null。</summary>
        PieceView DemoGhost(Piece piece, Coord at, string name)
        {
            if (ghostMaterial == null)
            {
                var shader = Resources.Load<Shader>("PieceGhost");
                if (shader == null) return null;
                ghostMaterial = new Material(shader) { name = "Piece Ghost" };
            }
            var copy = piece.Clone();
            copy.Pos = at;
            var view = new PieceView(factory, pieceRoot, copy);
            view.Root.name = name;
            view.Refresh(copy, Stage3);
            view.SetPosition(PiecePosition(at));
            view.MakeTranslucent(ghostMaterial, GhostAlpha, demoGhostMaterials);
            demoGhosts.Add(view);
            return view;
        }

        void RemoveDemoGhosts()
        {
            foreach (var view in demoGhosts) if (view != null) view.Destroy();
            demoGhosts.Clear();
            foreach (var material in demoGhostMaterials) if (material != null) ViewUtil.Destroy(material);
            demoGhostMaterials.Clear();
        }

        /// <summary>
        /// 青蛙走棋预览（真的棋子都不动，全用半透明的幽灵演）：幽灵青蛙从原地跳到落点，
        /// 幽灵猎物被舌头拖到青蛙脚下、缩小消失。青蛙吃撑倒下不演，留给玩家真走的时候看。演完停一下，幽灵都收掉。
        /// </summary>
        public IEnumerator DemoFrog(int frogId, int victimId, Coord landing, float hopDuration, float pullDuration, float shrinkDuration)
            => DemoRookLanding(frogId, victimId, landing, landing, false, true, hopDuration, pullDuration, shrinkDuration);

        /// <summary>
        /// 消防栓走棋预览（和青蛙一样全用幽灵演）：幽灵消防栓跳到落点，喷一道半透明的水，幽灵目标被冲到 pushedTo；
        /// 会掉进岩浆的（burns）冲到后缩小消失。
        /// </summary>
        public IEnumerator DemoHydrant(int hydrantId, int victimId, Coord landing, Coord pushedTo, bool burns, float hopDuration, float pushDuration, float shrinkDuration)
            => DemoRookLanding(hydrantId, victimId, landing, pushedTo, true, burns, hopDuration, pushDuration, shrinkDuration);

        /// <summary>青蛙、消防栓预览共用：车的幽灵跳到 landing，（消防栓先喷水）目标的幽灵滑到 victimTo，vanish 时再缩小消失。</summary>
        IEnumerator DemoRookLanding(int rookId, int victimId, Coord landing, Coord victimTo, bool spray, bool vanish,
            float hopDuration, float slideDuration, float shrinkDuration)
        {
            var rook = board != null ? board.GetPiece(rookId) : null;
            var prey = board != null ? board.GetPiece(victimId) : null;
            if (rook == null || prey == null || !rook.OnBoard || !prey.OnBoard) yield break;

            var rookGhost = DemoGhost(rook, rook.Pos, "Skill Demo Rook");
            if (rookGhost == null) yield break;
            var start = PiecePosition(rook.Pos);
            var end = PiecePosition(landing);
            for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, hopDuration))
            {
                float k = Mathf.SmoothStep(0, 1, t);
                rookGhost.SetPosition(Vector3.Lerp(start, end, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * FrogHopHeight);
                yield return null;
            }
            rookGhost.SetPosition(end);
            yield return new WaitForSeconds(0.15f);

            if (spray)
            {
                var water = SpawnHydrantSpray(landing, prey.Pos);
                if (water != null)
                {
                    water.name = "Skill Demo Spray";
                    var sprite = water.GetComponent<SpriteRenderer>();
                    if (sprite != null) sprite.color = new Color(sprite.color.r, sprite.color.g, sprite.color.b, sprite.color.a * DemoAlpha);
                    demoFx.Add(water.gameObject);
                }
            }

            var preyGhost = DemoGhost(prey, prey.Pos, "Skill Demo Prey");
            var preyStart = PiecePosition(prey.Pos);
            var preyEnd = PiecePosition(victimTo);
            for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, slideDuration))
            {
                float k = 1f - (1f - t) * (1f - t);
                preyGhost.SetPosition(Vector3.Lerp(preyStart, preyEnd, k));
                preyGhost.Root.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * Mathf.PI * 3f) * 12f * (1f - t));
                yield return null;
            }
            preyGhost.Root.transform.localRotation = Quaternion.identity;
            preyGhost.SetPosition(preyEnd);
            if (vanish)
            {
                for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, shrinkDuration))
                {
                    preyGhost.Root.transform.localScale = Vector3.one * (1f - t);
                    yield return null;
                }
                preyGhost.Root.SetActive(false);
            }
            yield return new WaitForSeconds(0.5f);
            RemoveDemoGhosts();
        }

        void RemoveDemoClone()
        {
            if (demoClone != null) demoClone.Destroy();
            demoClone = null;
            if (demoHidden != null && demoHidden.Root != null) demoHidden.Root.SetActive(true);
            demoHidden = null;
        }

        /// <summary>停掉技能预览：特效全删、溶解的替身删掉（真的棋子重新出现）。</summary>
        public void StopSkillDemo()
        {
            foreach (var fx in demoFx) if (fx != null) ViewUtil.Destroy(fx);
            demoFx.Clear();
            RemoveDemoClone();
            RemoveDemoGhosts();
        }

        /// <summary>雷暴：范围里的格子闪白光，每格播一次特效。</summary>
        public IEnumerator AnimateThunder(IReadOnlyList<Coord> area, float duration)
        {
            var flashes = new List<GameObject>();
            foreach (var c in area)
            {
                var flash = factory.Primitive(PrimitiveType.Cube, root, PiecePosition(c) + Vector3.up * 0.02f, new Vector3(0.96f, 0.03f, 0.96f));
                flash.name = "Thunder Flash";
                factory.SetColor(flash, new Color(1.6f, 1.6f, 2.2f));
                flashes.Add(flash);
                if (thunderEffect != null)
                {
                    var fx = ParticleFx.Spawn(thunderEffect, root, PiecePosition(c) + Vector3.up * 0.3f, thunderEffectScale, Random.Range(0f, 360f));
                    fx.name = "Thunder Effect";
                    ParticleFx.PlayOnce(fx);
                }
            }
            for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, duration))
            {
                bool on = Mathf.Repeat(t * 6f, 1f) < 0.6f;
                foreach (var flash in flashes) flash.SetActive(on && t < 0.85f);
                yield return null;
            }
            foreach (var flash in flashes) ViewUtil.Destroy(flash);
        }

        /// <summary>雷暴闪完电：在范围的正中间（4 × 4 就是中间四格的交点）播一次爆炸特效。</summary>
        public void PlayThunderBlast(IReadOnlyList<Coord> area)
        {
            if (thunderBlastEffect == null || area == null || area.Count == 0) return;
            var center = Vector3.zero;
            foreach (var c in area) center += PiecePosition(c);
            center /= area.Count;
            var fx = ParticleFx.Spawn(thunderBlastEffect, root, center + Vector3.up * 0.3f, thunderBlastScale, Random.Range(0f, 360f));
            fx.name = "Thunder Blast";
            ParticleFx.PlayOnce(fx);
        }

        public IEnumerator AnimateMove(int id, Coord from, Coord to, float duration)
        {
            var piece = board.GetPiece(id);
            if (!pieces.TryGetValue(id, out var view)) view = Create(piece);
            var start = view.Root.transform.localPosition;
            var end = PiecePosition(to);
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                float k = Mathf.SmoothStep(0, 1, t);
                view.SetPosition(Vector3.Lerp(start, end, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.35f);
                yield return null;
            }
            view.SetPosition(end);
        }

        /// <summary>被爆炸炸开：抛出去落到 to（掉进岩浆的话由随后的 Captured 事件烧掉）；to 就是原地时只是被震得跳一下。</summary>
        public IEnumerator AnimateKnockback(int id, Coord to, float duration)
        {
            if (!pieces.TryGetValue(id, out var view)) yield break;
            var start = view.Root.transform.localPosition;
            var end = PiecePosition(to);
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                view.SetPosition(Vector3.Lerp(start, end, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.2f);
                view.Root.transform.localRotation = Quaternion.Euler(0, 0, 360f * t);
                yield return null;
            }
            view.Root.transform.localRotation = Quaternion.identity;
            view.SetPosition(end);
        }

        /// <summary>被消防栓喷开：贴着棋盘滑过去，先快后慢，最后晃一下。</summary>
        public IEnumerator AnimatePush(int id, Coord to, float duration)
        {
            if (!pieces.TryGetValue(id, out var view)) yield break;
            var start = view.Root.transform.localPosition;
            var end = PiecePosition(to);
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                float k = 1f - (1f - t) * (1f - t);
                view.SetPosition(Vector3.Lerp(start, end, k));
                view.Root.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * Mathf.PI * 3f) * 12f * (1f - t));
                yield return null;
            }
            view.Root.transform.localRotation = Quaternion.identity;
            view.SetPosition(end);
        }

        IEnumerator MoveView(PieceView view, Vector3 end, float duration)
        {
            var start = view.Root.transform.localPosition;
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                float k = Mathf.SmoothStep(0, 1, t);
                view.SetPosition(Vector3.Lerp(start, end, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.35f);
                yield return null;
            }
            view.SetPosition(end);
        }

        public IEnumerator AnimateCapture(int id, bool burned, float duration)
        {
            if (!pieces.TryGetValue(id, out var view)) yield break;
            pieces.Remove(id);
            TreeGone(id, view.Root.transform.localPosition);
            if (burned && dissolveMaterial != null)
            {
                yield return Dissolve(view);
                view.Destroy();
                yield break;
            }
            if (burned)
            {
                var flame = factory.Primitive(PrimitiveType.Sphere, view.Root.transform, new Vector3(0, 0.4f, 0), Vector3.one * 0.9f);
                factory.SetColor(flame, new Color(1f, 0.5f, 0.05f));
                yield return Wait(duration);
            }
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                view.Root.transform.localScale = Vector3.one * (1f - t);
                yield return null;
            }
            view.Destroy();
        }

        /// <summary>
        /// 被烧掉：棋子身上所有的图和模型换成溶解材质（贴图、颜色照抄），按噪声一块块镂空，边缘发光，同时飘一次火星。
        /// 棋子上的小字（剩几回合之类）直接收起来。
        /// </summary>
        /// <param name="sparks">false = 不飘火星粒子（火龙预览用）。</param>
        IEnumerator Dissolve(PieceView view, bool sparks = true)
        {
            var materials = new List<Material>();
            var noiseOffset = new Vector4(Random.value * 10f, Random.value * 10f, Random.value * 10f, 0f);
            foreach (var renderer in view.Root.GetComponentsInChildren<Renderer>())
            {
                // 小字和黑棋的描边直接收起来，不跟着溶解
                if (renderer.GetComponent<TextMesh>() != null || renderer.name == PieceView.OutlineName)
                {
                    renderer.enabled = false;
                    continue;
                }
                var originals = renderer.sharedMaterials;
                var replaced = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++)
                {
                    var material = new Material(dissolveMaterial);
                    var original = originals[i];
                    // 贴图棋子的贴图由 SpriteRenderer 自己塞进 _MainTex；模型要把原材质的贴图、颜色抄过来
                    if (original != null && !(renderer is SpriteRenderer))
                    {
                        var texture = original.HasProperty("_BaseMap") ? original.GetTexture("_BaseMap") : original.mainTexture;
                        if (texture != null) material.SetTexture(MainTexId, texture);
                        if (original.HasProperty(BaseColorId)) material.SetColor(BaseColorId, original.GetColor(BaseColorId));
                        else if (original.HasProperty("_Color")) material.SetColor(BaseColorId, original.color);
                    }
                    material.SetVector(NoiseOffsetId, noiseOffset);
                    replaced[i] = material;
                    materials.Add(material);
                }
                renderer.sharedMaterials = replaced;
            }

            if (sparks && dissolveParticles != null)
            {
                var fx = ParticleFx.Spawn(dissolveParticles, root, view.Root.transform.localPosition + Vector3.up * 0.4f, dissolveParticlesScale);
                fx.name = "Dissolve Effect";
                // ParticlePack 的 Dissolve 根物体上就是演示用的球和让它循环重播的脚本，都不要
                foreach (var r in fx.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
                foreach (var script in fx.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(script);
                ParticleFx.PlayOnce(fx);
            }

            float duration = Mathf.Max(0.05f, dissolveDuration);
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                foreach (var material in materials) material.SetFloat(ProgressId, t);
                yield return null;
            }
            foreach (var material in materials) ViewUtil.Destroy(material);
        }

        public IEnumerator AnimateSpawn(int id, float duration)
        {
            var piece = board.GetPiece(id);
            if (!pieces.TryGetValue(id, out var view)) view = Create(piece);
            view.SetPosition(PiecePosition(piece.Pos));
            Refresh(view, piece);
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                view.Root.transform.localScale = Vector3.one * Mathf.SmoothStep(0, 1, t);
                yield return null;
            }
            view.Root.transform.localScale = Vector3.one;
        }

        /// <summary>外观变化时轻轻弹一下，让玩家注意到。</summary>
        public IEnumerator AnimatePop(int id, float duration)
        {
            if (!pieces.TryGetValue(id, out var view)) yield break;
            Refresh(view, board.GetPiece(id));
            for (float t = 0; t < 1f; t += Time.deltaTime / duration)
            {
                view.Root.transform.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            view.Root.transform.localScale = Vector3.one;
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime) yield return null;
        }
    }
}
