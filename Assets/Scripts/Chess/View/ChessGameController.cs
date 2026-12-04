using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SaturdayGame.Minigames;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace SaturdayGame.Chess.View
{
    /// <summary>
    /// 棋盘小游戏的总控：持有一局 ChessGame，把玩家点击翻译成走子 / 选卡 / 点选目标，
    /// 让 AI 替朋友走棋，并把逻辑层的事件按顺序演出来。
    /// 棋盘、棋子、UI 都在运行时生成，场景里只需要这个组件和一台相机。
    /// </summary>
    public class ChessGameController : MonoBehaviour
    {
        [Header("Game")]
        [Tooltip("随机种子，0 表示每局随机")]
        public int seed;
        [Tooltip("在这些回合开始时进入第一、二阶段：第一阶段不弹卡，第二阶段弹固定选卡")]
        public int[] stageTurns = { 4, 10 };
        [Tooltip("第一阶段的规则：到回合自动生效。Rule Id：bishop_variants（主教四变）、fire_hydrant（a 列车变消防栓、h 列变青蛙，朋友的反过来）")]
        public ScheduledRule[] openingRules =
        {
            new ScheduledRule(5, "bishop_variants"),
            new ScheduledRule(7, "fire_hydrant"),
        };
        [Tooltip("到这个回合朋友掀起风暴，进入第三阶段（开了蛋糕争夺时不用它，见 Storm Delay After Card）")]
        public int stormTurn = 20;
        [Header("Music")]
        [Tooltip("第一、二阶段的背景音乐：相机第一次转到斜视角（第一个 3D 模型出现）之后开始循环播放，掀起风暴时淡出。留空就不放")]
        public AudioClip stage1Music;
        [Range(0f, 1f)] public float stage1MusicVolume = 0.6f;
        [Tooltip("第一次播放从音乐的第几秒开始（跳过开头）；循环回来时还是从头播")]
        public float stage1MusicStartAt = 0f;
        [Tooltip("掀起风暴时第一阶段音乐淡出用多久（秒）")]
        public float stage1MusicFadeOut = 1.5f;
        [Tooltip("棋子头顶的说话气泡停多久（秒）")]
        public float speechDuration = 3f;
        [Tooltip("一个气泡冒出来后，等多久再演下一件事（下一句气泡、棋子后退……）")]
        public float speechGap = 1.5f;
        [Tooltip("有配音的气泡：语音播完后再隔多久演下一件事（下一句语音、棋子后退……）")]
        public float voiceGap = 0.3f;
        [Header("Cake")]
        [Tooltip("这个回合棋盘中间掉下一块会跑的蛋糕，双方抢，没抢到的一方全体后退一格（0 = 关掉，回到固定的选卡、风暴回合）")]
        public int cakeTurn = 10;
        [Tooltip("蛋糕落下后这么多轮没人抢到就跑掉，双方都不罚")]
        public int cakeMaxRounds = 8;
        [Tooltip("蛋糕分出胜负后第几轮弹第二阶段的选卡")]
        public int cardDelayAfterCake = 5;
        [Tooltip("第二阶段选卡后第几轮掀起风暴")]
        public int stormDelayAfterCard = 10;
        [Tooltip("风暴后随机撒多少格岩浆")]
        public int lavaSquares = 5;
        [Tooltip("第三阶段每隔几回合弹一次卡牌（两张挑一张拿到手里）")]
        public int stage3SkillEvery = 5;
        [Tooltip("第三阶段开始后的第几回合王后放技能（鸟群，前一回合先预告）；列表放完后每隔 Friend Skill Every 回合再放一次")]
        public int[] friendSkillTurns = { 2 };
        [Tooltip("王后放完列表里的技能后，每隔几回合再放一次（0 = 不再放）")]
        public int friendSkillEvery = 4;
        [Tooltip("象的光束、火龙用完后要等几回合")]
        public int beamCooldown = 3;
        public int dragonCooldown = 3;
        [Tooltip("第三阶段的地形和阵型，留空用默认布局")]
        public Stage3LayoutAsset stage3Layout;
        [Range(0f, 1f)] public float aiBlunderChance = 0.2f;

        [Header("Presentation")]
        public Camera boardCamera;
        [Tooltip("占位用的不受光照材质（URP Unlit），留空则运行时创建")]
        public Material placeholderMaterial;
        [Tooltip("棋子贴图配置，留空则用占位图形")]
        public PieceArt pieceArt;
        [Tooltip("场景里摆好的桌面（Chess/Desk：背景、棋盘图、NEW 区、规则书、规则卡底图），留空时自动在子物体里找；找不到就用占位图形")]
        public ChessDesk desk;
        [Tooltip("音效（Chess 物体上的 ChessSounds），留空时自动在本物体上找；找不到就没有声音")]
        public ChessSounds sounds;
        [Tooltip("第三阶段的开场过场（Chess 物体上的 Stage3Cutscene），留空时自动在本物体上找；找不到就用沙尘风暴")]
        public Stage3Cutscene stage3Cutscene;
        [Tooltip("标题字体（NEW、Rule Book、卡片标题、状态栏、说话人、结束文字、按钮、棋子上的小字），留空用 Unity 默认字体加粗")]
        public Font titleFont;
        [Tooltip("正文字体（规则描述、规则书、提示、对白），留空用 Unity 默认字体")]
        public Font bodyFont;
        [Tooltip("打开后 3D 模型（例如树）投影子，桌面和棋盘格子改用受光照的材质来接影子（颜色会随灯光明暗变化）")]
        public bool shadows = true;
        [Tooltip("打开阴影时桌面和棋盘格子用的受光照材质（URP Lit），留空则运行时创建")]
        public Material surfaceMaterial;
        [Tooltip("第一、二阶段的天空盒（例如用 HDRI 做的 Stage12Skybox），也给 3D 模型提供环境光。进第三阶段时跟着灯光一起慢慢变暗，换回相机原来的纯色背景。留空就一直是纯色背景")]
        public Material stage12Skybox;
        [Tooltip("第三阶段（风暴里）房间暗到原来亮度的多少（0 = 全黑，1 = 不变）")]
        [Range(0f, 1f)] public float stage3RoomBrightness = 0.2f;
        [Tooltip("第三阶段房间的色调（天空盒的 Tint，默认灰 = 0.5；偏蓝显得冷）")]
        public Color stage3RoomTint = new Color(0.38f, 0.42f, 0.55f, 0.5f);
        [Tooltip("第三阶段平行光的亮度（第一、二阶段用场景里设的亮度；0 = 第三阶段关掉平行光）")]
        public float stage3DirectionalIntensity = 0.5f;
        [Tooltip("第三阶段平行光的颜色（风暴夜里偏冷的光）")]
        public Color stage3DirectionalColor = new Color(0.72f, 0.8f, 1f);
        [Tooltip("第三阶段偶尔打闪电：平行光一下子亮到多少")]
        public float lightningIntensity = 3f;
        [Tooltip("第三阶段两次闪电之间隔几秒（在这两个数之间随机）")]
        public Vector2 lightningInterval = new Vector2(6f, 14f);
        public float aiThinkTime = 0.6f;
        public float moveDuration = 0.25f;
        public float effectDuration = 0.35f;
        [Tooltip("临时变身的棋子变回原样（例如喷完火的龙变回马）时弹一下的时长，比普通换外观慢")]
        public float revertDuration = 0.9f;
        [Tooltip("朋友放技能、跳过回合这类提示停留多久；对白不受影响，要点一下才继续")]
        public float dialogueDuration = 1.4f;
        [Tooltip("规则卡出现时，每张卡从左边飞进来用多久（一张接一张）")]
        public float cardFlyDuration = 0.3f;
        [Tooltip("风暴沙尘卷起和散去各用多久")]
        public float stormDuration = 0.8f;
        [Tooltip("中间视角：第三阶段之前，棋盘上第一次出现 3D 模型（第 5 回合主教变体，或者树）时相机转到这个俯仰角；0 = 不转。Play 模式下斜过来之后改它会实时生效")]
        [Range(0f, 90f)] public float midCameraPitch = 60f;
        [Tooltip("中间视角的视野角")]
        [Range(10f, 100f)] public float midFieldOfView = 30f;
        [Tooltip("中间视角的缩放，1 = 刚好框住整个布局")]
        [Range(0.5f, 3f)] public float midZoom = 1f;
        [Tooltip("风暴后（第三阶段）相机转到这个俯仰角；0 = 不转")]
        [Range(0f, 90f)] public float stage3CameraPitch = 65f;
        [Tooltip("第三阶段相机的视野角。越大近大远小越明显，山显得越高；Play 模式下在第三阶段改它会实时生效")]
        [Range(10f, 100f)] public float stage3FieldOfView = 30f;
        [Tooltip("第三阶段的缩放，1 = 刚好框住整个布局；大于 1 拉近，小于 1 拉远；Play 模式下在第三阶段改它会实时生效")]
        [Range(0.5f, 3f)] public float stage3Zoom = 1f;
        [Tooltip("相机转过去用多久")]
        public float cameraTurnDuration = 1f;
        [Tooltip("右键拖动转视角的灵敏度（每个像素转多少度）")]
        public float orbitSensitivity = 0.25f;
        [Tooltip("滚轮每一格拉近、拉远多少")]
        public float orbitZoomStep = 0.1f;
        [Tooltip("视角教程每做到一步，绿色的 NICE! 停留多少秒再换下一步")]
        public float tutorialStepPause = 1f;
        [Tooltip("要看规则卡、点阵亡区时，相机自动转回正面用多久")]
        public float returnToFrontDuration = 0.4f;
        [Tooltip("鼠标在有特殊外观或状态的棋子上停多久才弹出说明（秒）")]
        public float tooltipDelay = 0.2f;
        [Tooltip("调试用：对白不用点击，停一会儿自动继续")]
        public bool autoContinueDialogue;

        ChessGame game;
        ChessAI ai;
        BoardView board;
        ChessHud hud;
        DeskCameraFit cameraFit;
        float startPitch;
        float startFieldOfView;
        float startZoom;
        bool cameraTurning;
        /// <summary>规则书：鼠标停上去描边，点一下举到镜头前，点外面放回去。</summary>
        RuleBookFocus ruleBookFocus;
        /// <summary>演出里强制举起了规则书（ShowRuleBook），这时虽然在演出中，也允许玩家把它放回去。</summary>
        bool forcedRuleBook;
        /// <summary>这一局相机已经转到中间视角了（只转一次）。</summary>
        bool midViewShown;
        /// <summary>可以右键拖动转视角了（中间视角出现后、第三阶段）。</summary>
        bool orbitUnlocked;
        Vector2 rightPressPosition;
        bool rightDragging;
        // 视角操作教程：教完一次就不再教（重开一局也不教）；三步各自做到没有
        bool cameraTutorialDone;
        float tutorialDragDistance;
        bool tutorialZoomed, tutorialReset;
        int tooltipsShown;
        bool tutorialBookOpened;
        bool ruleBookWasActive;
        bool tooltipCounted;
        float lastRightClickTime = -10f;
        const float DragThreshold = 6f;
        bool busy;
        bool jumpToStage3;
        /// <summary>风暴事件选了播过场：等 BoardRebuilt 事件时再播（那时候棋盘已经可以演第三阶段了）。</summary>
        bool cutscenePending;
        Piece selected;
        List<Move> selectedMoves = new List<Move>();
        /// <summary>选中消防栓或青蛙时，鼠标停在哪个落点上，以及落下去会喷谁、拉谁（玩家走这一步就照这个来）。</summary>
        Coord? previewSquare;
        HydrantSpray.Result? preview;
        Move? lastMove;
        /// <summary>鼠标停在哪枚有说明的棋子上（-1 = 没有），从什么时候开始停的。</summary>
        int hoverPieceId = -1;
        float hoverSince;

        public ChessGame Game => game;
        public bool IsBusy => busy;

        void Start()
        {
            EnsureEventSystem();
            if (sounds == null) sounds = GetComponent<ChessSounds>();
            if (stage3Cutscene == null) stage3Cutscene = GetComponent<Stage3Cutscene>();
            if (boardCamera == null) boardCamera = GetComponentInChildren<Camera>();
            cameraFit = boardCamera != null ? boardCamera.GetComponent<DeskCameraFit>() : null;
            if (cameraFit != null)
            {
                startPitch = cameraFit.pitch;
                startFieldOfView = cameraFit.fieldOfView;
                startZoom = cameraFit.zoom;
            }
            EnsureLight();
            CollectStageLights();
            SetUpSky();
            var factory = new ChessViewFactory(placeholderMaterial, boardCamera, pieceArt, surfaceMaterial, shadows, titleFont, bodyFont,
                cameraFit != null ? cameraFit.ViewReference : null);
            if (desk == null) desk = GetComponentInChildren<ChessDesk>();
            board = new BoardView(transform, factory, desk);
            hud = ChessHud.Create(transform, boardCamera, pieceArt, desk, titleFont, bodyFont);
            hud.RuleCardClicked += ChooseRule;
            hud.DisabledCardClicked += ShowCardUnavailable;
            hud.SkipClicked += Skip;
            hud.LostPieceClicked += id => ResolvePiece(id);
            hud.SkillClicked += UseSkill;
            hud.PieceSkillClicked += OnPieceSkillClicked;
            hud.ResetClicked += ResetStage3;
            hud.QuitClicked += NewGame;
            hud.PlayAgainClicked += NewGame;
            hud.BackClicked += () => MinigameSession.Finish(game.Winner == game.PlayerSide ? "won" : game.Winner == null ? "draw" : "lost");
            if (desk != null) ruleBookFocus = RuleBookFocus.Attach(desk.ruleBook, boardCamera, desk.ruleBookOutline);
            if (ruleBookFocus != null) ruleBookFocus.PickedUp += () =>
            {
                PlaySound(s => s.takeBook);
                tutorialBookOpened = true;
            };
            NewGame();
        }

        /// <summary>调试用：开一局新棋，一开局就掀起风暴进入第三阶段（走真实的风暴流程，相机、棋子朝向都会跟着变）。</summary>
        [ContextMenu("Jump To Stage 3")]
        public void JumpToStage3()
        {
            jumpToStage3 = true;
            try { NewGame(); }
            finally { jumpToStage3 = false; }
        }

        // 中间视角、第三阶段时在 Inspector 里改相机参数，立刻套到相机上预览（相机还在转的时候不打断它）
        void OnValidate()
        {
            if (!Application.isPlaying || cameraFit == null || game == null || cameraTurning) return;
            if (game.InStage3)
            {
                if (stage3CameraPitch > 0f) cameraFit.pitch = stage3CameraPitch;
                cameraFit.fieldOfView = stage3FieldOfView;
                cameraFit.zoom = stage3Zoom;
            }
            else if (midViewShown)
            {
                if (midCameraPitch > 0f) cameraFit.pitch = midCameraPitch;
                cameraFit.fieldOfView = midFieldOfView;
                cameraFit.zoom = midZoom;
            }
            else return;
            cameraFit.Fit();
        }

        /// <summary>第三阶段之前，棋盘上第一次出现 3D 模型时，相机转到中间视角（每局一次）。</summary>
        IEnumerator TurnToMidViewIfNeeded()
        {
            if (midViewShown || game.InStage3 || cameraFit == null || !board.AnyModel) yield break;
            midViewShown = true;
            float pitch = midCameraPitch > 0f ? midCameraPitch : cameraFit.pitch;
            cameraTurning = true;
            PlaySound(s => s.cameraChange);
            yield return cameraFit.TurnTo(pitch, midFieldOfView, midZoom, cameraTurnDuration);
            cameraTurning = false;
            orbitUnlocked = true;
            PlayStage1Music();
            yield return CameraTutorial();
        }

        /// <summary>
        /// 第一次斜过镜头后教玩家四件事，每一步做到了才换下一步：右键拖动转视角、滚轮缩放、双击右键归位、点规则书来看。
        /// 提示放在屏幕正中间（不是下方的对白框）。教的时候棋局停着，但视角可以随便转。
        /// </summary>
        IEnumerator CameraTutorial()
        {
            if (cameraTutorialDone || autoContinueDialogue) yield break;
            hud.HideCaption();
            tutorialBookOpened = false;

            PlaySound(s => s.tutorialShow);
            hud.ShowTutorial("1 / 4", "Hold the right mouse button and drag to look around.");
            tutorialDragDistance = 0f;
            while (tutorialDragDistance < 120f) yield return null;
            yield return TutorialStepDone();

            PlaySound(s => s.tutorialShow);
            hud.ShowTutorial("2 / 4", "Scroll the mouse wheel to zoom in and out.");
            tutorialZoomed = false;
            while (!tutorialZoomed) yield return null;
            yield return TutorialStepDone();

            PlaySound(s => s.tutorialShow);
            hud.ShowTutorial("3 / 4", "Double-click the right mouse button to reset the view.");
            tutorialReset = false;
            while (!tutorialReset) yield return null;
            // 等镜头转回正面再报“做到了”
            while (cameraTurning) yield return null;
            yield return TutorialStepDone();

            // 第 4 步：点右边的规则书拿起来看。棋局停着的时候本来不能拿，这一步特许
            PlaySound(s => s.tutorialShow);
            hud.ShowTutorial("4 / 4", "Click the rule book on the right to read it.");
            tutorialBookOpened = false;
            forcedRuleBook = true;
            while (!tutorialBookOpened) yield return null;
            // 拿起来了：马上变绿报“做到了”，本子举到面前时提示框就收起，不挡着字
            hud.TutorialSucceeded();
            PlaySound(s => s.tutorialStep);
            yield return new WaitForSeconds(0.6f);
            hud.HideTutorial();
            // 等玩家看完放回去（顶上状态栏会写怎么放回去）
            while (ruleBookFocus != null && ruleBookFocus.Active) yield return null;
            forcedRuleBook = false;
            // 教完才算数：教到一半重开了一局，下一局还会再教
            cameraTutorialDone = true;
        }

        // ---------- 背景音乐 ----------

        AudioSource stage1MusicSource;
        Coroutine stage1MusicFade;

        /// <summary>第一阶段音乐从头开始循环播放。</summary>
        void PlayStage1Music()
        {
            if (stage1Music == null) return;
            if (stage1MusicSource == null)
            {
                stage1MusicSource = gameObject.AddComponent<AudioSource>();
                stage1MusicSource.playOnAwake = false;
                stage1MusicSource.spatialBlend = 0f;
            }
            if (stage1MusicFade != null) StopCoroutine(stage1MusicFade);
            stage1MusicFade = null;
            stage1MusicSource.clip = stage1Music;
            stage1MusicSource.loop = true;
            stage1MusicSource.time = Mathf.Clamp(stage1MusicStartAt, 0f, Mathf.Max(0f, stage1Music.length - 0.01f));
            stage1MusicSource.volume = stage1MusicVolume;
            stage1MusicSource.Play();
        }

        /// <summary>停掉第一阶段音乐；fade 为 true 时慢慢淡出。</summary>
        void StopStage1Music(bool fade)
        {
            if (stage1MusicSource == null || !stage1MusicSource.isPlaying) return;
            if (stage1MusicFade != null) StopCoroutine(stage1MusicFade);
            stage1MusicFade = null;
            if (!fade || stage1MusicFadeOut <= 0f)
            {
                stage1MusicSource.Stop();
                return;
            }
            stage1MusicFade = StartCoroutine(FadeOutStage1Music());
        }

        IEnumerator FadeOutStage1Music()
        {
            float start = stage1MusicSource.volume;
            for (float t = 0f; t < 1f; t += Time.deltaTime / stage1MusicFadeOut)
            {
                stage1MusicSource.volume = start * (1f - t);
                yield return null;
            }
            stage1MusicSource.Stop();
            stage1MusicSource.volume = stage1MusicVolume;
            stage1MusicFade = null;
        }

        public void NewGame()
        {
            StopAllCoroutines();
            thunderVanished.Clear();
            foreach (var bubble in speechBubbles)
                if (bubble != null) ViewUtil.Destroy(bubble.gameObject);
            speechBubbles.Clear();
            stage1MusicFade = null;
            StopStage1Music(false);
            if (stage3Cutscene != null)
            {
                stage3Cutscene.Abort();
                stage3Cutscene.StopMusic();
            }
            cutscenePending = false;
            busy = false;
            cameraTurning = false;
            midViewShown = false;
            orbitUnlocked = false;
            rightDragging = false;
            if (cameraFit != null) cameraFit.SetOrbit(0f, 0f, 1f);
            var settings = new GameSettings
            {
                StageTurns = stageTurns,
                OpeningRules = openingRules,
                // 调试跳关：第一回合就掀起风暴
                StormTurn = jumpToStage3 ? 1 : stormTurn,
                // 调试跳关时不抢蛋糕
                CakeTurn = jumpToStage3 ? 0 : cakeTurn,
                CakeMaxRounds = cakeMaxRounds,
                CardDelayAfterCake = cardDelayAfterCake,
                StormDelayAfterCard = stormDelayAfterCard,
                LavaSquares = lavaSquares,
                Stage3SkillEvery = stage3SkillEvery,
                FriendSkillTurns = friendSkillTurns,
                FriendSkillEvery = friendSkillEvery,
                BeamCooldown = beamCooldown,
                DragonCooldown = dragonCooldown,
                Layout = stage3Layout != null ? stage3Layout.Build() : null,
            };
            if (seed != 0) settings.Seed = seed;
            game = new ChessGame(settings);
            ai = new ChessAI(new System.Random(settings.Seed + 1)) { BlunderChance = aiBlunderChance };
            selected = null;
            selectedMoves.Clear();
            previewSquare = null;
            preview = null;
            lastMove = null;
            castingPiece = null;
            selectAfterEvents = null;
            board.SetWarnings(null);
            board.Bind(game.Board);
            // 新的一局总是从第一、二阶段的灯光和天空开始。调试跳关时逻辑开局就进了第三阶段，
            // 但后面一定跟着风暴事件，由过场（或沙尘风暴那条路）再换成第三阶段的灯光
            ApplyStageLighting(false);
            hud.ResetForNewGame();
            if (ruleBookFocus != null) ruleBookFocus.PutBack();
            forcedRuleBook = false;
            hud.SetStorm(0);
            // 上一局转过的相机回到场景里设的角度，棋子重新平躺
            FaceCamera.FollowCameraPitch = false;
            if (cameraFit != null)
            {
                cameraFit.pitch = startPitch;
                cameraFit.fieldOfView = startFieldOfView;
                cameraFit.zoom = startZoom;
                cameraFit.extraPoints.Clear();
                cameraFit.Fit();
            }
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        void Update()
        {
            if (game == null) return;
            UpdateLightning();
            if (UpdateQuitDialog()) return;
            UpdateOrbit();
            board.UpdatePickFrames(PickHover());
            board.UpdateCakeIdle();
            // 规则书举着（或鼠标在规则书上点了）的时候，棋盘不响应
            UpdateSkillReady();
            if (UpdateRuleBook()) return;
            UpdateTooltip();
            UpdatePieceSkillButton();
            // 演出开始了、或者不在选目标了：技能预览马上停
            if (demoSquare.HasValue && (busy || game.Phase != GamePhase.ChoosingTarget)) StopSkillDemo();
            if (landingDemoRoutine != null && (busy || game.Phase != GamePhase.PlayerTurn || selected == null)) StopLandingDemo();
            if (busy) return;
            if (game.Phase == GamePhase.OpponentTurn)
            {
                StartCoroutine(OpponentTurn());
                return;
            }

            var mouse = Mouse.current;
            if (mouse == null) return;
            UpdatePreview(mouse.position.ReadValue());
            UpdateRevivePreview(mouse.position.ReadValue());
            UpdateSkillPreview(mouse.position.ReadValue());
            UpdateSkillDemo(mouse.position.ReadValue());
            // 右键原地单击 = 取消选中；点选技能目标时 = 跳过（拖动转视角在 UpdateOrbit 里）
            if (mouse.rightButton.wasReleasedThisFrame && !rightDragging)
            {
                if (game.Phase == GamePhase.ChoosingTarget && game.PendingTarget.AllowSkip) Skip();
                else Deselect();
            }
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && game.Phase == GamePhase.ChoosingTarget && game.PendingTarget.AllowSkip) Skip();
            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            if (board.TryGetPointedCoord(boardCamera.ScreenPointToRay(mouse.position.ReadValue()), out var coord)) ClickSquare(coord);
        }

        /// <summary>
        /// Esc 弹出 / 关掉“退出游戏？”确认框。Esc 在别处有用的时候（放回规则书、跳过技能目标、跳过过场）让给它们。
        /// 返回 true = 框开着（或这一帧刚关掉），这一帧别的输入都不处理。
        /// </summary>
        bool UpdateQuitDialog()
        {
            var keyboard = Keyboard.current;
            bool esc = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
            if (hud.QuitDialogOpen)
            {
                if (esc) hud.HideQuitDialog();
                return true;
            }
            if (ChessHud.QuitDialogBlocking) return true;
            if (!esc || EscUsedElsewhere()) return false;
            hud.ShowQuitDialog();
            return true;
        }

        bool EscUsedElsewhere() =>
            (ruleBookFocus != null && ruleBookFocus.Active) ||
            (!busy && game.Phase == GamePhase.ChoosingTarget && game.PendingTarget.AllowSkip) ||
            (stage3Cutscene != null && stage3Cutscene.IsPlaying && stage3Cutscene.allowSkip);

        /// <summary>
        /// 规则书：鼠标停上去描边，左键点一下举到镜头前；举着时点外面或按 Esc 放回去。
        /// 演出、转相机的时候不能拿起放下。返回 true = 规则书举着或这一下点在规则书上，这一帧别的输入都不处理。
        /// </summary>
        bool UpdateRuleBook()
        {
            var mouse = Mouse.current;
            if (ruleBookFocus == null || mouse == null || boardCamera == null) return false;
            var keyboard = Keyboard.current;
            // 演出里强制举起规则书时，玩家也要能把它放回去
            bool canInteract = (!busy || forcedRuleBook) && !cameraTurning && game.Phase != GamePhase.GameOver;
            bool consumed = ruleBookFocus.Tick(boardCamera.ScreenPointToRay(mouse.position.ReadValue()),
                mouse.leftButton.wasPressedThisFrame, keyboard != null && keyboard.escapeKey.wasPressedThisFrame, canInteract,
                LostPieceHover.PointerOver);
            // 规则书举着的时候，顶上状态栏告诉玩家怎么放回去；放回去后状态栏恢复
            if (ruleBookFocus.Active != ruleBookWasActive)
            {
                ruleBookWasActive = ruleBookFocus.Active;
                if (ruleBookWasActive) hud.SetStatus("Click outside the book or press Esc to put it back.");
                else UpdateStatus();
            }
            if (consumed)
            {
                hud.HideTooltip();
                hud.HidePieceSkill();
                board.HideGhost();
            }
            return consumed;
        }

        /// <summary>
        /// 鼠标停在有特殊外观或状态的棋子上（消防栓、青蛙、主教变体、龙、树、被鸟屎糊住的、复活的……）一小会儿，就在旁边弹出说明。
        /// 拖动视角、鼠标在 UI 上、风暴遮着画面时不弹。演出中也能看（例如对白停着等点击时）。
        /// </summary>
        void UpdateTooltip()
        {
            var mouse = Mouse.current;
            int id = -1;
            if (mouse != null && !(mouse.rightButton.isPressed && rightDragging) && !cameraTurning &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()) &&
                board.TryGetPiece(boardCamera.ScreenPointToRay(mouse.position.ReadValue()), out int hit) &&
                PieceTooltip.HasTooltip(game.Board.GetPiece(hit), game.Board))
                id = hit;
            if (id != hoverPieceId)
            {
                hoverPieceId = id;
                hoverSince = Time.unscaledTime;
                tooltipCounted = false;
            }
            var info = id >= 0 && Time.unscaledTime - hoverSince >= tooltipDelay
                ? PieceTooltip.Describe(game.Board.GetPiece(id), game.PlayerSide, game.InStage3, game.Board)
                : null;
            if (info.HasValue)
            {
                hud.ShowTooltip(info.Value, mouse.position.ReadValue());
                // 每弹出一次新的说明记一下数（悬停提示用来判断玩家照着做了）
                if (!tooltipCounted) tooltipsShown++;
                tooltipCounted = true;
            }
            else hud.HideTooltip();
        }

        /// <summary>
        /// 右键拖动转视角（水平、俯仰），滚轮拉近拉远，双击右键转回正面。
        /// 中间视角出现后、第三阶段才能用；程序自己转相机的时候不响应。忙着演出时也能转。
        /// </summary>
        void UpdateOrbit()
        {
            var mouse = Mouse.current;
            if (mouse == null || cameraFit == null) return;
            var position = mouse.position.ReadValue();
            if (mouse.rightButton.wasPressedThisFrame)
            {
                rightPressPosition = position;
                rightDragging = false;
            }
            // 规则书举在镜头前时不能转视角、不能缩放
            bool canOrbit = orbitUnlocked && !cameraTurning && (ruleBookFocus == null || !ruleBookFocus.Active);
            if (mouse.rightButton.isPressed && canOrbit)
            {
                if (!rightDragging && (position - rightPressPosition).magnitude > DragThreshold) rightDragging = true;
                if (rightDragging)
                {
                    var delta = mouse.delta.ReadValue();
                    cameraFit.Drag(delta.x * orbitSensitivity, -delta.y * orbitSensitivity);
                    tutorialDragDistance += delta.magnitude;
                }
            }
            if (mouse.rightButton.wasReleasedThisFrame)
            {
                cameraFit.EndDrag();
                if (!rightDragging && canOrbit)
                {
                    // 双击右键：转回正面
                    if (Time.unscaledTime - lastRightClickTime < 0.35f)
                    {
                        tutorialReset = true;
                        StartCoroutine(ReturnToFront());
                    }
                    lastRightClickTime = Time.unscaledTime;
                }
                // rightDragging 留到下一次按下再清，这一帧的 Update 还要靠它判断“不是单击”
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (canOrbit && Mathf.Abs(scroll) > 0.01f)
            {
                cameraFit.Zoom(scroll > 0 ? 1f + orbitZoomStep : 1f / (1f + orbitZoomStep));
                tutorialZoomed = true;
            }
        }

        /// <summary>屏幕中间的提示框，等玩家把鼠标停到有说明的棋子上、说明弹出来，显示 NICE! 后收起。</summary>
        IEnumerator HoverTip(string text)
        {
            if (autoContinueDialogue)
            {
                yield return new WaitForSeconds(dialogueDuration);
                yield break;
            }
            hud.HideCaption();
            PlaySound(s => s.tutorialShow);
            hud.ShowTutorial("TIP", text);
            int seen = tooltipsShown;
            while (tooltipsShown == seen) yield return null;
            yield return TutorialStepDone();
            hud.HideTutorial();
        }

        /// <summary>教程的一步做到了：框变绿、弹一下、播音效，停一会儿让玩家看到再换下一步。</summary>
        IEnumerator TutorialStepDone()
        {
            hud.TutorialSucceeded();
            PlaySound(s => s.tutorialStep);
            yield return new WaitForSeconds(tutorialStepPause);
        }

        /// <summary>转回正面视角（要看规则卡、点阵亡区时用）。</summary>
        IEnumerator ReturnToFront()
        {
            if (cameraFit == null || cameraFit.IsFront) yield break;
            cameraTurning = true;
            yield return cameraFit.ReturnToFront(returnToFrontDuration);
            cameraTurning = false;
        }

        // ---------- 玩家操作（也方便在编辑器里用代码驱动测试） ----------

        public void ClickSquare(Coord coord)
        {
            if (busy) return;
            if (game.Phase == GamePhase.ChoosingTarget)
            {
                var request = game.PendingTarget;
                if (request.IsPieceRequest) return;
                if (request.Options.Contains(coord)) ResolveTarget(coord);
                else if (request.Origin.HasValue && request.AllowSkip && game.InStage3)
                {
                    // 像下棋一样：点别处就取消（第三阶段的技能取消了不算用过）；点的是自己的棋子就顺手选中它
                    var other = game.Board.PieceAt(coord);
                    selectAfterEvents = other != null && other.Side == game.PlayerSide ? other : null;
                    ResolveTarget(null);
                }
                return;
            }
            if (game.Phase != GamePhase.PlayerTurn) return;

            if (selected != null)
            {
                foreach (var move in selectedMoves)
                {
                    if (move.To != coord) continue;
                    // 预览过这个落点就照预览来；没预览过（例如用代码点）就让规则自己随机挑
                    int? effectTarget = previewSquare == coord && preview.HasValue ? preview.Value.Piece.Id : (int?)null;
                    PlayMove(move, effectTarget);
                    return;
                }
            }

            var piece = game.Board.PieceAt(coord);
            if (piece != null && piece.Side == game.PlayerSide) Select(piece);
            else Deselect();
        }

        public void ChooseRule(int index)
        {
            if (busy || game.Phase != GamePhase.ChoosingRule) return;
            hud.ShowSkip(false);
            game.ChooseRule(index);
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        Coroutine cardHint;

        readonly List<RectTransform> speechBubbles = new List<RectTransform>();

        /// <summary>棋子头顶的气泡：跟着棋子走（镜头转、棋子动都跟着），duration 秒后消失。</summary>
        IEnumerator SpeechBubble(int pieceId, string text, float duration)
        {
            var bubble = hud.ShowSpeech(text);
            speechBubbles.Add(bubble);
            for (float t = 0f; t < duration && bubble != null; t += Time.deltaTime)
            {
                bool shown = board.TryGetPieceTop(pieceId, out var top);
                var screen = shown ? boardCamera.WorldToScreenPoint(top) : Vector3.zero;
                shown &= screen.z > 0f;
                bubble.gameObject.SetActive(shown);
                if (shown) hud.PlaceSpeech(bubble, screen);
                yield return null;
            }
            speechBubbles.Remove(bubble);
            if (bubble != null) ViewUtil.Destroy(bubble.gameObject);
        }

        /// <summary>点了灰掉的卡：字幕里说一下为什么现在用不了，过几秒自己收起。</summary>
        void ShowCardUnavailable(RuleBase rule)
        {
            if (busy || game.Phase != GamePhase.ChoosingRule) return;
            if (cardHint != null) StopCoroutine(cardHint);
            cardHint = StartCoroutine(CardHint(rule.UnavailableReason));
        }

        IEnumerator CardHint(string text)
        {
            hud.ShowCaption(null, text);
            yield return new WaitForSeconds(2.5f);
            if (!busy) hud.HideCaption();
            cardHint = null;
        }

        /// <summary>Skip 按钮：跳过可选的技能卡，或跳过可选的点选。</summary>
        public void Skip()
        {
            if (busy) return;
            if (game.Phase == GamePhase.ChoosingRule && game.CanSkipOffers)
            {
                hud.ShowSkip(false);
                hud.HideOffers();
                game.SkipOffers();
                StartCoroutine(PlayEvents(game.DrainEvents()));
            }
            else if (game.Phase == GamePhase.ChoosingTarget && game.PendingTarget.AllowSkip)
            {
                if (game.PendingTarget.IsPieceRequest) ResolvePiece(null);
                else ResolveTarget(null);
            }
        }

        public void ResolveTarget(Coord? coord)
        {
            if (busy || game.Phase != GamePhase.ChoosingTarget || game.PendingTarget.IsPieceRequest) return;
            hud.ShowSkip(false);
            game.ResolveTarget(coord);
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        /// <summary>第三阶段技能栏：放常驻技能（象的光束、火龙、雷暴）。</summary>
        public void UseSkill(Stage3Skill skill)
        {
            if (busy || !game.CanUseSkill(skill)) return;
            Deselect();
            game.UseSkill(skill);
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        /// <summary>第三阶段卡死时：场上的棋子、岩浆重新撒一遍，还是玩家的回合。</summary>
        public void ResetStage3()
        {
            if (busy || !game.CanResetStage3) return;
            Deselect();
            game.ResetStage3();
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        /// <summary>第三阶段：放这枚棋子（象、马）身上的技能，不用再选棋子。</summary>
        public void UsePieceSkill(Piece piece)
        {
            var skill = ChessGame.PieceSkill(piece);
            if (busy || skill == null || !game.CanUseSkill(skill.Value, piece)) return;
            Deselect();
            castingPiece = piece;
            game.UseSkill(skill.Value, piece);
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        /// <summary>点了某枚棋子头顶的技能图标：没在放就直接放它的技能；正在选目标时点同一枚就取消，回到这枚棋子的走法。</summary>
        void OnPieceSkillClicked(int pieceId)
        {
            if (busy) return;
            if (castingPiece != null && game.Phase == GamePhase.ChoosingTarget)
            {
                if (castingPiece.Id != pieceId || !game.PendingTarget.AllowSkip) return;
                selectAfterEvents = castingPiece;
                ResolveTarget(null);
                return;
            }
            if (game.Phase != GamePhase.PlayerTurn) return;
            var piece = game.Board.GetPiece(pieceId);
            if (piece != null && piece.OnBoard) UsePieceSkill(piece);
        }

        readonly List<ChessHud.PieceSkillInfo> skillButtons = new List<ChessHud.PieceSkillInfo>();

        /// <summary>
        /// 第三阶段头顶的技能图标：轮到玩家时，每枚现在能放技能的象 / 马头顶一直挂着图标（用了、冷却中、被冻住就收起）；
        /// 选目标时只留正在放的那一枚（点它取消）。
        /// </summary>
        void UpdatePieceSkillButton()
        {
            skillButtons.Clear();
            if (!busy && !cameraTurning && game.InStage3)
            {
                if (castingPiece != null && game.Phase == GamePhase.ChoosingTarget) AddSkillButton(castingPiece, true);
                else if (game.Phase == GamePhase.PlayerTurn)
                    // 自己所有的象 / 马头顶都有图标：能放的亮着、有红光；放不了的变灰、点不了，鼠标停上去写原因
                    foreach (var piece in game.Board.PiecesOf(game.PlayerSide))
                        if (piece.OnBoard && ChessGame.PieceSkill(piece) != null) AddSkillButton(piece, false);
            }
            if (skillButtons.Count == 0) hud.HidePieceSkill();
            else hud.ShowPieceSkills(skillButtons);
        }

        void AddSkillButton(Piece piece, bool active)
        {
            var skill = ChessGame.PieceSkill(piece);
            if (skill == null || !board.TryGetPieceTop(piece.Id, out var top)) return;
            var screen = boardCamera.WorldToScreenPoint(top);
            if (screen.z <= 0f) return;
            bool ready = active || skillReady.Contains(piece.Id);
            string reason = null;
            if (!ready && !skillBlockedReason.TryGetValue(piece.Id, out reason))
            {
                // 每枚棋子只在名单变了之后算一次（要试着建一遍技能、找目标，不每帧算）
                reason = game.SkillUnavailableReason(piece) ?? "Not ready";
                skillBlockedReason[piece.Id] = reason;
            }
            skillButtons.Add(new ChessHud.PieceSkillInfo
            {
                PieceId = piece.Id,
                Screen = screen,
                Icon = desk == null ? null : skill == Stage3Skill.Beam ? desk.beamIcon : desk.dragonIcon,
                Word = skill == Stage3Skill.Beam ? "Beam" : "Dragon",
                // 小字只给正在放的、和选中的那一枚，满屏都是字会乱
                Detail = active ? "Click to cancel" : ready && piece == selected ? "Click to aim" : "",
                HoverDetail = ready ? null : reason,
                Interactable = ready,
                Active = active,
            });
        }

        /// <summary>在规则书下方的被吃区里点选了一枚棋子（复活技能）。</summary>
        public void ResolvePiece(int? pieceId)
        {
            if (busy || game.Phase != GamePhase.ChoosingTarget || !game.PendingTarget.IsPieceRequest) return;
            hud.ShowSkip(false);
            game.ResolvePiece(pieceId);
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        void PlayMove(Move move, int? effectTarget = null)
        {
            Deselect();
            lastMove = move;
            game.PlayMove(move, effectTarget);
            StartCoroutine(PlayEvents(game.DrainEvents()));
        }

        void Select(Piece piece)
        {
            StopLandingDemo();
            selected = piece;
            selectedMoves = game.MovesFor(piece);
            previewSquare = null;
            preview = null;
            board.Highlight(piece.Pos, selectedMoves, null, lastMove, DangerSquare());
            if (piece.IsFrozen)
                hud.SetStatus($"That {Name(piece)} is frozen.");
            else
                UpdateStatus();
        }

        void Deselect()
        {
            StopLandingDemo();
            selected = null;
            selectedMoves.Clear();
            previewSquare = null;
            preview = null;
            if (game.Phase != GamePhase.ChoosingTarget) board.Highlight(null, null, null, lastMove, DangerSquare());
            UpdateStatus();
        }

        /// <summary>
        /// 选中的是消防栓或青蛙时，鼠标移到哪个落点，就在一份棋盘拷贝上走一遍，标出落地后会喷谁、拉谁、落到哪。
        /// 同样近的目标有好几个时随机挑一个显示，玩家走这一步时就用这一个。
        /// </summary>
        void UpdatePreview(Vector2 mousePosition)
        {
            Coord? hovered = null;
            if (selected != null && game.Phase == GamePhase.PlayerTurn &&
                board.TryGetPointedCoord(boardCamera.ScreenPointToRay(mousePosition), out var c) && selectedMoves.Any(m => m.To == c))
                hovered = c;
            if (hovered == previewSquare) return;

            previewSquare = hovered;
            preview = null;
            StopLandingDemo();
            if (selected == null) return; // 选中的棋子已经没了（例如开了新局），只清掉记录
            if (hovered.HasValue)
            {
                var move = selectedMoves.First(m => m.To == hovered.Value);
                var next = game.Board.Clone();
                var result = next.Apply(move);
                var mover = next.GetPiece(move.PieceId);
                // 青蛙这一步本身就吃了子：不用舌头，没有预览
                bool frogAte = result.Captured != null && mover.Skin == FireHydrantRule.Frog;
                var options = result.CastleTaken || frogAte ? new List<HydrantSpray.Result>() : FireHydrantRule.EffectCandidates(next, mover);
                if (options.Count > 0) preview = options[Random.Range(0, options.Count)];
                // 青蛙、消防栓：除了箭头，再用幽灵循环演一遍：跳过去，舌头把猎物拖过来吃掉 / 喷水把目标冲走
                if (preview.HasValue && (mover.Skin == FireHydrantRule.Frog || mover.Skin == FireHydrantRule.Hydrant))
                    landingDemoRoutine = StartCoroutine(LandingDemoLoop(mover.Id, mover.Skin == FireHydrantRule.Hydrant, preview.Value, hovered.Value));
            }
            // 箭头颜色：消防栓喷水是蓝的，青蛙舌头是绿的（会掉进岩浆时 BoardView 画成红的）
            var arrow = selected.Skin == FireHydrantRule.Hydrant ? new Color(0.25f, 0.6f, 1f) : new Color(0.35f, 0.8f, 0.3f);
            board.Highlight(selected.Pos, selectedMoves, null, lastMove, DangerSquare(),
                preview.HasValue ? (preview.Value.Piece.Pos, preview.Value.To, preview.Value.Burns) : ((Coord, Coord, bool)?)null,
                effectArrow: arrow, effectGlow: selected.Skin == FireHydrantRule.Hydrant || selected.Skin == FireHydrantRule.Frog);
        }

        /// <summary>复活时挑位置：鼠标停在哪个可选格子上，就在那里显示这枚棋子复活后的样子。</summary>
        void UpdateRevivePreview(Vector2 mousePosition)
        {
            var request = game.Phase == GamePhase.ChoosingTarget ? game.PendingTarget : null;
            if (request == null || request.IsPieceRequest || !request.PreviewPieceId.HasValue)
            {
                board.HideGhost();
                return;
            }
            Coord? hovered = null;
            if (board.TryGetCoord(boardCamera.ScreenPointToRay(mousePosition), out var c) && request.Options.Contains(c)) hovered = c;
            board.ShowGhost(game.Board.GetPiece(request.PreviewPieceId.Value), request.PreviewSkin, hovered);
        }

        Coord? skillPreviewSquare;
        /// <summary>取消像走法一样显示的技能时点到的自己的棋子，事件播完后选中它。</summary>
        Piece selectAfterEvents;
        /// <summary>正在放头顶技能的棋子（选目标时它的图标亮着）；不在选目标了就清掉。</summary>
        Piece castingPiece;

        /// <summary>点选格子时的高亮：有 Origin 的（象的光束）像下棋一样显示，其余照普通点选显示。</summary>
        /// <summary>选目标时鼠标指着的可选格子（选格子的方形呼吸灯用它决定哪一格最亮）；不在选格子时为 null。</summary>
        Coord? PickHover()
        {
            var request = !busy && game.Phase == GamePhase.ChoosingTarget ? game.PendingTarget : null;
            var mouse = Mouse.current;
            if (request == null || request.IsPieceRequest || mouse == null) return null;
            if (board.TryGetPointedCoord(boardCamera.ScreenPointToRay(mouse.position.ReadValue()), out var c) && request.Options.Contains(c)) return c;
            return null;
        }

        void HighlightRequest(TargetRequest request, IEnumerable<Coord> affected = null)
        {
            if (request.Origin.HasValue)
                board.Highlight(request.Origin, null, null, lastMove, null, null, null, request.Options);
            else
                board.Highlight(null, null, request.Options, lastMove, null, null, affected);
        }

        /// <summary>点选技能目标时（光束的方向、雷暴的范围、自爆的棋子）：鼠标停在哪个可选格子上，就标出会打到哪些格子。</summary>
        void UpdateSkillPreview(Vector2 mousePosition)
        {
            var request = game.Phase == GamePhase.ChoosingTarget ? game.PendingTarget : null;
            // 像走法一样显示的（象的光束）不随鼠标变，和下棋时一样
            if (request == null || request.IsPieceRequest || request.Affected == null || request.Origin.HasValue)
            {
                skillPreviewSquare = null;
                return;
            }
            Coord? hovered = null;
            if (board.TryGetCoord(boardCamera.ScreenPointToRay(mousePosition), out var c) && request.Options.Contains(c)) hovered = c;
            if (hovered == skillPreviewSquare) return;
            skillPreviewSquare = hovered;
            HighlightRequest(request, hovered.HasValue ? request.Affected(hovered.Value) : null);
        }

        // ---------- 技能预览动画 ----------

        [Tooltip("技能预览：演完一遍停多少秒再演下一遍")]
        public float skillDemoPause = 0.6f;
        Coord? demoSquare;
        Coroutine demoRoutine;

        /// <summary>
        /// 选技能目标时（第三阶段象的光束、马的火龙；第一、二阶段的 Dragon 卡也算）：鼠标停在哪个能选的格子上，就在那里循环演一遍技能
        /// （半透明的光束沿这条斜线冲过去；马变成龙、目标溶解掉），不用真的放就能看到效果。鼠标移开或点下去就停。
        /// </summary>
        void UpdateSkillDemo(Vector2 mousePosition)
        {
            var request = game.Phase == GamePhase.ChoosingTarget ? game.PendingTarget : null;
            Coord? hovered = null;
            if (request != null && !request.IsPieceRequest && request.Origin.HasValue && request.Demo != null
                && board.TryGetPointedCoord(boardCamera.ScreenPointToRay(mousePosition), out var c) && request.Options.Contains(c))
                hovered = c;
            if (hovered == demoSquare) return;
            StopSkillDemo();
            demoSquare = hovered;
            var caster = hovered.HasValue ? game.Board.PieceAt(request.Origin.Value) : null;
            if (caster != null) demoRoutine = StartCoroutine(SkillDemoLoop(request.Demo, request.Origin.Value, hovered.Value, caster.Id));
        }

        IEnumerator SkillDemoLoop(string demo, Coord origin, Coord target, int casterId)
        {
            while (true)
            {
                if (demo == Demos.Beam)
                {
                    var line = BishopBeamSkill.LineThrough(game.Board, origin, target);
                    if (line.Count == 0) yield break;
                    yield return board.DemoBeam(origin, line[line.Count - 1]);
                }
                else if (demo == Demos.Dragon)
                    yield return board.DemoDragon(casterId, target);
                else yield break;
                yield return new WaitForSeconds(skillDemoPause);
            }
        }

        Coroutine landingDemoRoutine;

        /// <summary>
        /// 青蛙、消防栓走棋预览：鼠标停在落点上时，用半透明的幽灵反复演。
        /// 青蛙：跳到落点，猎物被舌头拖过来、缩小消失（吃撑倒下不演，留给玩家真走的时候看）。
        /// 消防栓：跳到落点，喷水，目标被冲到 effect.To（会掉进岩浆的冲到后缩小消失）。
        /// </summary>
        IEnumerator LandingDemoLoop(int rookId, bool hydrant, HydrantSpray.Result effect, Coord landing)
        {
            float hop = Mathf.Max(0.4f, moveDuration * 2f);
            while (true)
            {
                if (hydrant)
                    yield return board.DemoHydrant(rookId, effect.Piece.Id, landing, effect.To, effect.Burns, hop, effectDuration * 1.5f, effectDuration * 0.6f);
                else
                    yield return board.DemoFrog(rookId, effect.Piece.Id, landing, hop, effectDuration, effectDuration * 0.6f);
                yield return new WaitForSeconds(skillDemoPause);
            }
        }

        void StopLandingDemo()
        {
            if (landingDemoRoutine == null) return;
            StopCoroutine(landingDemoRoutine);
            landingDemoRoutine = null;
            if (board != null) board.StopSkillDemo();
        }

        void StopSkillDemo()
        {
            StopLandingDemo();
            if (demoRoutine != null) StopCoroutine(demoRoutine);
            demoRoutine = null;
            demoSquare = null;
            if (board != null) board.StopSkillDemo();
        }

        /// <summary>玩家被将军时王所在的格子（标红）。</summary>
        Coord? DangerSquare()
        {
            if (game.Phase == GamePhase.GameOver || game.InStage3 || !game.InCheck(game.PlayerSide)) return null;
            return game.Board.King(game.PlayerSide)?.Pos;
        }

        IEnumerator OpponentTurn()
        {
            busy = true;
            UpdateStatus();
            yield return new WaitForSeconds(aiThinkTime);
            var move = ai.ChooseMove(game.Board);
            if (move.HasValue)
            {
                lastMove = move;
                game.PlayMove(move.Value);
            }
            yield return PlayEvents(game.DrainEvents());
        }

        // ---------- 演出 ----------

        /// <summary>等玩家点一下鼠标（或按空格、回车）。至少等一帧，避免把触发这段演出的那一下也算进去。</summary>
        IEnumerator WaitForClick()
        {
            yield return null;
            if (autoContinueDialogue)
            {
                yield return new WaitForSeconds(dialogueDuration);
                yield break;
            }
            while (true)
            {
                var mouse = Mouse.current;
                var keyboard = Keyboard.current;
                // 退出确认框上的点击不算“继续”
                if (!ChessHud.QuitDialogBlocking)
                {
                    if (mouse != null && mouse.leftButton.wasPressedThisFrame) yield break;
                    if (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame)) yield break;
                }
                yield return null;
            }
        }

        /// <summary>冰枪从哪里飞出来：对方王后（在城堡里）的头顶；王后不在了就从棋子正上方掉下来。</summary>
        Vector3 IceLanceSource(int targetId)
        {
            foreach (var p in game.Board.PiecesOf(game.OpponentSide))
                if (p.Type == PieceType.Queen && board.TryGetPieceTop(p.Id, out var top)) return top + Vector3.up * 0.3f;
            board.TryGetPieceTop(targetId, out var target);
            return target + Vector3.up * 6f;
        }

        void PlaySound(System.Func<ChessSounds, ChessSounds.Sfx> pick)
        {
            if (sounds != null) sounds.Play(pick(sounds));
        }

        /// <summary>雷暴劈到、已经跟着爆炸一起演完消失的棋子（它们的 Captured 事件跳过）。</summary>
        readonly HashSet<int> thunderVanished = new HashSet<int>();

        IEnumerator PlayEvents(List<GameEvent> events)
        {
            StopSkillDemo();
            busy = true;
            RefreshSkillBar();
            board.HideGhost();
            board.Highlight(null, null, null, lastMove);
            foreach (var e in events)
            {
                switch (e.Type)
                {
                    case GameEventType.Moved:
                        yield return board.AnimateMove(e.PieceId, e.From, e.To, moveDuration);
                        // Bish-bird 落子不是"嗒"一声，是叫一声（没配音效就还是普通落子声）
                        bool bird = game.Board.GetPiece(e.PieceId)?.Skin == "bishbird";
                        PlaySound(s => bird && s.bishBird.clips.Length > 0 ? s.bishBird : s.pieceFall);
                        break;
                    case GameEventType.CakeDropped:
                        PlaySound(s => s.pieceFall);
                        yield return board.AnimateCakeDrop(e.To, 0.6f);
                        break;
                    case GameEventType.CakeMoved:
                        PlaySound(s => s.cakeHop);
                        yield return board.AnimateCakeMove(e.To, effectDuration * 1.2f);
                        break;
                    case GameEventType.CakeTaken:
                        PlaySound(s => s.pieceChange);
                        yield return board.AnimateCakeTaken(effectDuration);
                        break;
                    case GameEventType.CakeEscaped:
                        PlaySound(s => s.cakeHop);
                        yield return board.AnimateCakeEscape(effectDuration * 2f);
                        break;
                    case GameEventType.SteppedBack:
                        // 没抢到蛋糕的一方一起往后退：每枚只等一小会儿
                        StartCoroutine(board.AnimatePush(e.PieceId, e.To, effectDuration * 1.5f));
                        yield return new WaitForSeconds(0.03f);
                        break;
                    case GameEventType.PieceSpoke:
                        {
                            // 棋子自己说话：头顶冒个气泡，过一会儿自己消失，不用点。
                            // 有配音的：等这句播完（再隔 voiceGap）才演下一件事，几句语音一句接一句、不会叠在一起
                            float voiceLength = sounds != null && e.Voice != null ? sounds.Play(sounds.Voice(e.Voice)) : 0f;
                            float hold = voiceLength > 0f ? Mathf.Max(speechDuration, voiceLength + 0.5f) : speechDuration;
                            StartCoroutine(SpeechBubble(e.PieceId, e.Text, hold));
                            yield return new WaitForSeconds(voiceLength > 0f ? voiceLength + voiceGap : speechGap);
                        }
                        break;
                    case GameEventType.Pushed:
                        // 推子的是消防栓就是喷水，是青蛙就是舌头
                        var pusher = e.SourcePieceId >= 0 ? game.Board.GetPiece(e.SourcePieceId) : null;
                        if (pusher?.Skin == FireHydrantRule.Hydrant)
                        {
                            PlaySound(s => s.hydrant);
                            board.PlayHydrantSpray(pusher.Pos, e.From);
                        }
                        else if (pusher?.Skin == FireHydrantRule.Frog) PlaySound(s => s.frog);
                        yield return board.AnimatePush(e.PieceId, e.To, effectDuration * 1.5f);
                        break;
                    case GameEventType.KnockedBack:
                        // 爆炸时一圈棋子同时飞出去：每个只等一小会儿，不用一个一个慢慢飞
                        StartCoroutine(board.AnimateKnockback(e.PieceId, e.To, effectDuration * 1.6f));
                        yield return new WaitForSeconds(0.04f);
                        break;
                    case GameEventType.Exploded:
                        PlaySound(s => s.explosion.clips.Length > 0 ? s.explosion : s.burn);
                        board.PlayExplosion(e.To);
                        yield return new WaitForSeconds(0.15f);
                        break;
                    case GameEventType.Beam:
                        PlaySound(s => s.beam);
                        yield return board.AnimateBeam(e.From, e.To, effectDuration * 1.5f);
                        break;
                    case GameEventType.Thunder:
                        PlaySound(s => s.thunder.clips.Length > 0 ? s.thunder : s.burn);
                        yield return board.AnimateThunder(e.Squares, effectDuration * 2.5f);
                        // 闪完电：范围正中间炸一下，被劈到的棋子同时消失（后面的 Captured 事件就不再一个一个演）
                        board.PlayThunderBlast(e.Squares);
                        int after = events.IndexOf(e) + 1;
                        for (int k = after; k < events.Count; k++)
                        {
                            var hit = events[k];
                            if (hit.Type != GameEventType.Captured || hit.Text != "thunder") continue;
                            thunderVanished.Add(hit.PieceId);
                            StartCoroutine(board.AnimateCapture(hit.PieceId, false, effectDuration));
                        }
                        if (thunderVanished.Count > 0) yield return new WaitForSeconds(effectDuration);
                        break;
                    case GameEventType.Soaked:
                        PlaySound(s => s.rain.clips.Length > 0 ? s.rain : s.hydrant);
                        board.SetCloudRain(true);
                        board.PlayRain();
                        board.SyncAll();
                        yield return new WaitForSeconds(effectDuration * 2);
                        break;
                    case GameEventType.GateOpened:
                        PlaySound(s => s.gate);
                        board.RefreshCastleLabel();
                        board.SetWarnings(null);
                        board.Highlight(null, null, null, lastMove);
                        hud.ShowCaption(null, "The gate is open!");
                        yield return new WaitForSeconds(dialogueDuration);
                        break;
                    case GameEventType.SkillTelegraphed:
                        board.SetWarnings(e.Squares);
                        board.Highlight(null, null, null, lastMove);
                        hud.ShowCaption(Speakers.Friend, $"*the queen prepares {e.Rule.Title}*");
                        yield return new WaitForSeconds(dialogueDuration);
                        break;
                    case GameEventType.ShowRuleBook:
                        // 规则书自己举起来，等玩家看完放回去（点本子外面或 Esc）再继续。自动跳过对白时不举
                        if (ruleBookFocus != null && !autoContinueDialogue)
                        {
                            hud.HideCaption();
                            ruleBookFocus.PickUp();
                            forcedRuleBook = true;
                            while (ruleBookFocus.Active) yield return null;
                            forcedRuleBook = false;
                        }
                        break;
                    case GameEventType.Notice:
                        // 提示（目前只有“鼠标停在变身棋子上看说明”这一条）：和视角教程一样放在屏幕中间，
                        // 玩家真的把鼠标停到一枚棋子上、说明弹出来了，才算做到
                        yield return HoverTip(e.Text);
                        break;
                    case GameEventType.Captured:
                        // 青蛙的舌头：猎物被拖到青蛙脚下再消失
                        if (e.Text == "eaten" && e.SourcePieceId >= 0)
                        {
                            PlaySound(s => s.frog);
                            yield return board.AnimatePush(e.PieceId, game.Board.GetPiece(e.SourcePieceId).Pos, effectDuration);
                            yield return board.AnimateCapture(e.PieceId, false, effectDuration * 0.6f);
                            break;
                        }
                        // 雷暴劈到的已经跟着爆炸一起消失了
                        if (thunderVanished.Remove(e.PieceId)) break;
                        // 第三阶段马放火龙：马升空喷火，火喷到时目标溶解，再落地（第一、二阶段棋子是平的，升空喷火很怪，照常烧掉）
                        var burner = e.Text == "burned" && e.SourcePieceId >= 0 && game.InStage3 ? game.Board.GetPiece(e.SourcePieceId) : null;
                        if (burner != null && burner.Type == PieceType.Knight && burner.OnBoard)
                        {
                            int victimId = e.PieceId;
                            yield return board.AnimateDragonAttack(burner.Id, victimId, e.To, () =>
                            {
                                PlaySound(s => s.burn);
                                return board.AnimateCapture(victimId, true, effectDuration);
                            });
                            break;
                        }
                        bool burned = e.Text == "burned" || e.Text == "lava";
                        if (burned) PlaySound(s => s.burn);
                        yield return board.AnimateCapture(e.PieceId, burned, effectDuration);
                        break;
                    case GameEventType.Promoted:
                        yield return board.AnimatePop(e.PieceId, effectDuration);
                        break;
                    case GameEventType.AppearanceChanged:
                        // 王后的冰枪：飞过去扎上就冻住（扎中时变蓝），棋子不弹一下
                        if (e.Frozen && e.Text == IceLanceRule.Ice)
                        {
                            PlaySound(s => s.iceLance);
                            yield return board.AnimateIceLance(e.PieceId, IceLanceSource(e.PieceId));
                            board.RefreshPiece(e.PieceId);
                            break;
                        }
                        if (e.Frozen && e.Text == "tree") PlaySound(s => s.tree);
                        // 青蛙吃完撑倒
                        else if (e.Frozen && e.Text == FrogTongue.Stuffed) PlaySound(s => s.frogFull);
                        else if (e.Reverted)
                        {
                            // 变回原样（喷完火的龙变回马）：和树一样冒粉尘、播树的音效
                            PlaySound(s => s.tree);
                            board.PlayRevertEffect(e.PieceId);
                        }
                        else if (!e.Frozen && e.Text != null) PlaySound(s => s.pieceChange);
                        yield return board.AnimatePop(e.PieceId, e.Reverted ? revertDuration : effectDuration);
                        // 第一个 3D 模型冒出来了（主教变体、消防栓、树……）：相机斜过来才看得出立体
                        yield return TurnToMidViewIfNeeded();
                        break;
                    case GameEventType.Revived:
                        yield return board.AnimateSpawn(e.PieceId, effectDuration * 2);
                        PlaySound(s => s.pieceFall);
                        // 复活的是消防栓、主教变体这类 3D 模型：第一次出现 3D 时转到中间视角
                        yield return TurnToMidViewIfNeeded();
                        break;
                    case GameEventType.LavaAdded:
                        board.AddLavaEffects(e.Squares);
                        board.Highlight(null, null, null, lastMove);
                        yield return new WaitForSeconds(effectDuration);
                        break;
                    case GameEventType.Storm:
                        // 第一阶段的音乐淡出，第三阶段有自己的音乐（过场里放）
                        StopStage1Music(true);
                        // 有开场过场就交给过场演（在 BoardRebuilt 里播）
                        if (stage3Cutscene != null && stage3Cutscene.isActiveAndEnabled && stage3Cutscene.play && boardCamera != null)
                        {
                            cutscenePending = true;
                            break;
                        }
                        // 沙尘卷起，盖住整个画面；棋盘在 BoardRebuilt 时换掉
                        for (float t = 0; t < 1f; t += Time.deltaTime / stormDuration)
                        {
                            hud.SetStorm(t);
                            yield return null;
                        }
                        hud.SetStorm(1);
                        break;
                    case GameEventType.BoardRebuilt:
                        lastMove = null;
                        selected = null;
                        previewSquare = null;
                        preview = null;
                        if (cutscenePending)
                        {
                            cutscenePending = false;
                            yield return PlayStage3Cutscene();
                            break;
                        }
                        board.FinishStage3Reveal();
                        board.SyncAll();
                        // 沙尘盖着画面时换灯：平行光关掉，聚光灯打开
                        ApplyStageLighting(true);
                        board.Highlight(null, null, null, null);
                        // 第三阶段：棋子随着相机的角度立起来
                        FaceCamera.FollowCameraPitch = true;
                        hud.SetStage3(true);
                        // 沙尘还盖着画面时把相机转到斜视角，并把升起来的城堡框进画面
                        if (cameraFit != null)
                        {
                            cameraFit.extraPoints = board.TallPoints();
                            float pitch = stage3CameraPitch > 0f ? stage3CameraPitch : cameraFit.pitch;
                            cameraTurning = true;
                            // 沙尘盖着画面：玩家之前转过的视角直接回到正面，第三阶段从正面开始看
                            cameraFit.SetOrbit(0f, 0f, 1f);
                            PlaySound(s => s.cameraChange);
                            yield return cameraFit.TurnTo(pitch, stage3FieldOfView, stage3Zoom, cameraTurnDuration);
                            cameraTurning = false;
                            orbitUnlocked = true;
                        }
                        yield return new WaitForSeconds(0.3f);
                        for (float t = 1f; t > 0f; t -= Time.deltaTime / stormDuration)
                        {
                            hud.SetStorm(t);
                            yield return null;
                        }
                        hud.SetStorm(0);
                        break;
                    case GameEventType.Stage3Reset:
                    {
                        // 沙尘快速卷起盖住棋盘，底下换好地形和棋子，再散开
                        const float cover = 0.35f;
                        PlaySound(s => s.cameraChange);
                        for (float t = 0; t < 1f; t += Time.deltaTime / cover)
                        {
                            hud.SetStorm(t);
                            yield return null;
                        }
                        hud.SetStorm(1);
                        lastMove = null;
                        selected = null;
                        previewSquare = null;
                        preview = null;
                        board.SetWarnings(null);
                        board.RebuildTerrain();
                        board.SyncAll();
                        board.Highlight(null, null, null, null);
                        yield return new WaitForSeconds(0.15f);
                        for (float t = 1f; t > 0f; t -= Time.deltaTime / cover)
                        {
                            hud.SetStorm(t);
                            yield return null;
                        }
                        hud.SetStorm(0);
                        break;
                    }
                    case GameEventType.OpponentSkill:
                        board.SetWarnings(null);
                        board.Highlight(null, null, null, lastMove);
                        hud.ShowCaption(Speakers.Friend, game.InStage3 ? $"*the queen casts {e.Rule.Title}*" : $"*casts {e.Rule.Title}*");
                        yield return new WaitForSeconds(dialogueDuration);
                        break;
                    case GameEventType.TurnPassed:
                        hud.ShowCaption(null, e.Side == game.PlayerSide ? "You can't move. Turn skipped." : "Your friend can't move. Turn skipped.");
                        yield return new WaitForSeconds(dialogueDuration);
                        break;
                    case GameEventType.RulesOffered:
                        yield return ReturnToFront();
                        hud.SetSkipLabel("Skip");
                        hud.ShowOffers(e.Rules, e.OfferKind, game.DisabledOffers);
                        // 从上到下一张一张飞进来，每张一声
                        yield return hud.FlyInCards(cardFlyDuration, () => PlaySound(s => s.paperPopup));
                        // 第三阶段的卡不给跳过，挑一张用
                        hud.ShowSkip(e.OfferKind != OfferKind.Stage3);
                        break;
                    case GameEventType.RuleActivated:
                        hud.HideOffers();
                        hud.ShowSkip(false);
                        hud.AddRule(e.Rule);
                        break;
                    case GameEventType.TargetRequested:
                        hud.SetSkipLabel("Skip");
                        if (e.Request.IsPieceRequest) yield return ReturnToFront(); // 要在规则书的阵亡区里点
                        if (!e.Request.IsPieceRequest) HighlightRequest(e.Request);
                        // 头顶技能（象的光束、马的火龙）点图标就能取消（"Click to cancel"），不再另外放 Skip 按钮
                        hud.ShowSkip(e.Request.AllowSkip && castingPiece == null);
                        break;
                    case GameEventType.Dialogue:
                        hud.ShowCaption(e.Speaker, e.Text);
                        yield return WaitForClick();
                        break;
                    case GameEventType.GameOver:
                        hud.ShowGameOver(e.Text, MinigameSession.IsHosted);
                        break;
                }
                // 树被吃掉、掉进岩浆：和出现时一样播种树的音效
                if (board.ConsumeTreeVanished()) PlaySound(s => s.tree);
                // 冰冻到期、冰枪碎掉也一样：几根一起碎只播一次
                if (board.ConsumeIceShattered()) PlaySound(s => s.iceShatter);
            }
            // 对白播完就收起字幕，不挡住棋盘
            hud.HideCaption();
            board.SyncAll();
            // 树变回兵（冻结到期）在这里刷出来；好几棵同时变回也只播一次
            if (board.ConsumeTreeVanished()) PlaySound(s => s.tree);
            // 冰冻到期、冰枪碎掉也一样：几根一起碎只播一次
            if (board.ConsumeIceShattered()) PlaySound(s => s.iceShatter);
            bool pickingPiece = game.Phase == GamePhase.ChoosingTarget && game.PendingTarget.IsPieceRequest;
            hud.SetLostPieces(game.Board.CapturedOf(game.PlayerSide), pickingPiece ? game.PendingTarget.PieceOptions.ToList() : null);
            board.SetWarnings(game.FriendTelegraph);
            board.RefreshCastleLabel();
            // 雷雨云只在有棋子潮湿时下雨
            board.SetCloudRain(game.InStage3 && game.Board.AllPieces.Any(p => p.OnBoard && p.IsWet));
            skillPreviewSquare = null;
            if (game.Phase == GamePhase.ChoosingTarget && !pickingPiece)
                HighlightRequest(game.PendingTarget);
            else
                board.Highlight(null, null, null, lastMove, DangerSquare());
            UpdateStatus();
            busy = false;
            RefreshSkillBar();
            // 选目标时（放技能的中途）不重算，等放完或取消
            if (game.Phase != GamePhase.ChoosingTarget) RecomputeSkillReady();
            if (game.Phase != GamePhase.ChoosingTarget) castingPiece = null;
            var toSelect = selectAfterEvents;
            selectAfterEvents = null;
            if (toSelect != null && toSelect.OnBoard && toSelect.Side == game.PlayerSide && game.Phase == GamePhase.PlayerTurn) Select(toSelect);
        }

        /// <summary>现在能放技能的象 / 马（头顶图标亮着、有红光）。</summary>
        readonly HashSet<int> skillReady = new HashSet<int>();
        /// <summary>放不了技能的象 / 马为什么放不了（变灰的图标上鼠标停着时显示）；RecomputeSkillReady 时清掉重算。</summary>
        readonly Dictionary<int, string> skillBlockedReason = new Dictionary<int, string>();

        /// <summary>
        /// 重新算哪些象 / 马能放技能（冷却好了、有目标）。只在玩家回合、没在演出时算得准，
        /// 所以只在那时候重算；其他时候沿用上一次的结果（UpdateSkillReady 会把放过技能、被吃掉、冻住的去掉）。
        /// </summary>
        void RecomputeSkillReady()
        {
            skillReady.Clear();
            skillBlockedReason.Clear();
            if (game.InStage3 && game.Phase == GamePhase.PlayerTurn && !busy)
                foreach (var piece in game.Board.PiecesOf(game.PlayerSide))
                {
                    var skill = ChessGame.PieceSkill(piece);
                    if (skill != null && game.CanUseSkill(skill.Value, piece)) skillReady.Add(piece.Id);
                }
        }

        /// <summary>每帧：放完技能（进冷却）、被吃、被冻住的棋子马上从能放技能的名单里拿掉（头顶图标跟着收起）；第三阶段结束了全拿掉。</summary>
        void UpdateSkillReady()
        {
            if (skillReady.Count == 0) return;
            bool over = !game.InStage3 || game.Phase == GamePhase.GameOver;
            skillReady.RemoveWhere(id =>
            {
                var p = game.Board.GetPiece(id);
                var skill = ChessGame.PieceSkill(p);
                bool gone = over || p == null || !p.OnBoard || p.IsFrozen || skill == null || game.Cooldown(skill.Value, p) > 0;
                if (gone) skillBlockedReason.Remove(id); // 刚放完、刚冻住：原因重新算
                return gone;
            });
        }

        /// <summary>第三阶段左下角的雷暴按钮和积累条（吃掉敌人就涨，满了点按钮放）；满了云里闪电也变多。不是第三阶段就收起来。</summary>
        void RefreshSkillBar()
        {
            bool show = game.InStage3 && game.Phase != GamePhase.GameOver;
            if (!show)
            {
                hud.SetSkillBar(false, default, 0, 0);
                board.SetCloudCharged(false);
                return;
            }
            int charge = game.ThunderCharge, max = game.ThunderMax;
            bool thunderReady = game.CanUseSkill(Stage3Skill.Thunder) && !busy;
            var thunder = new ChessHud.SkillSlot
            {
                Title = "Thunderstorm",
                Detail = charge < max ? $"Take enemies to charge: {charge}/{max}" : thunderReady ? "READY! Click to strike" : "Charged",
                Interactable = thunderReady,
                Glow = thunderReady,
            };
            hud.SetSkillBar(true, thunder, charge, max, game.CanResetStage3 && !busy);
            board.SetCloudCharged(charge >= max);
        }

        void UpdateStatus()
        {
            int turn = game.Board.FullMove;
            var b = game.Board;
            switch (game.Phase)
            {
                case GamePhase.PlayerTurn:
                    if (game.InStage3)
                        hud.SetStatus(game.GateOpen
                            ? $"Turn {turn} - the gate is open! Walk any piece into the castle"
                            : $"Turn {turn} - {b.GuardCount} guard{(b.GuardCount == 1 ? "" : "s")} left");
                    else if (game.InCheck(game.PlayerSide))
                        hud.SetStatus($"Turn {turn} - Check! Your move");
                    else
                        hud.SetStatus($"Turn {turn} - your move");
                    break;
                case GamePhase.OpponentTurn:
                    hud.SetStatus($"Turn {turn} - your friend is thinking...");
                    break;
                case GamePhase.ChoosingRule:
                    hud.SetStatus(game.CurrentOfferKind == OfferKind.StageCard
                        ? $"Turn {turn} - pick a new house rule, or skip"
                        : game.CurrentOfferKind == OfferKind.Stage3
                            ? $"Turn {turn} - pick a card"
                            : $"Turn {turn} - pick a skill, or skip");
                    break;
                case GamePhase.ChoosingTarget:
                    hud.SetStatus(game.PendingTarget.Prompt);
                    break;
                case GamePhase.GameOver:
                    hud.SetStatus("Game over");
                    break;
            }

            if (game.Phase != GamePhase.ChoosingRule)
            {
                string hint;
                if (game.InStage3)
                    hint = "Storm the castle! A new card shows up every few turns.";
                else if (game.CakeActive)
                    hint = game.CakeRoundsLeft == 1 ? "Grab the cake! It runs off after this turn."
                        : $"Grab the cake! It runs off in {game.CakeRoundsLeft} turns.";
                else if (game.CakeEnabled && game.CakeDropTurn < 0 && (game.NextRuleTurn <= 0 || game.NextRuleTurn > game.Settings.CakeTurn))
                    hint = $"Something sweet lands on turn {game.Settings.CakeTurn}.";
                else if (game.NextRuleTurn > 0) hint = $"A new rule appears on turn {game.NextRuleTurn}.";
                else hint = "No more new rules... but something is brewing.";
                hud.SetNewHint(hint);
            }
        }

        static string Name(Piece piece) => piece.Type.ToString().ToLowerInvariant();

        void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.transform.SetParent(transform, false);
        }

        readonly List<Light> directionalLights = new List<Light>();
        readonly List<Light> spotLights = new List<Light>();

        /// <summary>记下本场景里摆好的灯（开局时就在的，特效自带的灯不算），按类型分开。</summary>
        void CollectStageLights()
        {
            directionalLights.Clear();
            spotLights.Clear();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                {
                    if (light.type == LightType.Directional) directionalLights.Add(light);
                    else if (light.type == LightType.Spot) spotLights.Add(light);
                }
        }

        /// <summary>第一、二阶段只亮平行光；第三阶段聚光灯亮，平行光调暗、变冷色，偶尔闪电。</summary>
        void ApplyStageLighting(bool stage3) => BlendStageLighting(stage3 ? 1f : 0f);

        // ---------- 天空 ----------

        /// <summary>运行时用的天空盒副本（改曝光、色调不会改到材质文件），以及原来的天空盒（第三阶段的环境光用它，退出时还原）。</summary>
        Material skyInstance;
        float skyExposure = 1f;
        Color skyTint = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        Material originalSkybox;
        /// <summary>棋盘相机自己的天空盒：一直显示房间（第三阶段暗下来），和管环境光的全局天空盒分开。</summary>
        Skybox cameraSky;
        bool skyShown;

        void SetUpSky()
        {
            originalSkybox = RenderSettings.skybox;
            if (stage12Skybox == null || boardCamera == null) return;
            skyInstance = new Material(stage12Skybox) { name = stage12Skybox.name + " (runtime)", hideFlags = HideFlags.DontSave };
            if (skyInstance.HasProperty("_Exposure")) skyExposure = skyInstance.GetFloat("_Exposure");
            if (skyInstance.HasProperty("_Tint")) skyTint = skyInstance.GetColor("_Tint");
            if (!boardCamera.TryGetComponent(out cameraSky)) cameraSky = boardCamera.gameObject.AddComponent<Skybox>();
            cameraSky.material = skyInstance;
            boardCamera.clearFlags = CameraClearFlags.Skybox;
            // 地面投影的天空盒（Saturday/Skybox Ground Projected）：HDRI 的地板铺在桌面下方，以场景里桌面的位置为准
            if (skyInstance.HasProperty("_DeskTop") && desk != null)
            {
                var top = desk.transform.Find("Background");
                var p = top != null ? top.position : desk.transform.position;
                skyInstance.SetVector("_DeskTop", new Vector4(p.x, p.y, p.z, 0f));
            }
        }

        /// <summary>
        /// 天空跟着阶段灯光走：房间一直在（相机自己的天空盒），t = 0（第一、二阶段）正常亮度；
        /// 往第三阶段过渡时慢慢暗到 stage3RoomBrightness、色调变成 stage3RoomTint，像风暴来了屋里没开灯。
        /// 环境光：第一、二阶段用房间算；t = 1（第三阶段）换回原来的天空盒，第三阶段的灯光不受房间影响。
        /// </summary>
        void ApplySky(float t)
        {
            if (skyInstance == null || boardCamera == null) return;
            if (skyInstance.HasProperty("_Exposure")) skyInstance.SetFloat("_Exposure", skyExposure * Mathf.Lerp(1f, stage3RoomBrightness, t));
            if (skyInstance.HasProperty("_Tint")) skyInstance.SetColor("_Tint", Color.Lerp(skyTint, stage3RoomTint, t));
            bool stage12 = t < 1f;
            if (stage12 == skyShown && RenderSettings.skybox == (stage12 ? skyInstance : originalSkybox)) return;
            skyShown = stage12;
            RenderSettings.skybox = stage12 ? skyInstance : originalSkybox;
            // 环境光（3D 模型的底色）按新的天空重新算一次
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>
        /// 天空盒材质上的房间参数（旋转、地板高度、虚化、桌下阴影……）每帧同步到运行时副本，
        /// Play 模式里直接改 Stage12Skybox 材质就能看到效果（曝光、色调、桌面位置由代码管，不同步）。
        /// </summary>
        static readonly string[] SkyLiveFloats = { "_Rotation", "_TableHeight", "_CaptureHeight", "_Radius", "_BlurMax", "_BlurNear", "_BlurFar", "_ShadowSoftness", "_ShadowStrength" };

        void LateUpdate()
        {
            if (skyInstance == null || stage12Skybox == null) return;
            foreach (var name in SkyLiveFloats)
                if (stage12Skybox.HasProperty(name)) skyInstance.SetFloat(name, stage12Skybox.GetFloat(name));
            if (stage12Skybox.HasProperty("_ShadowSize")) skyInstance.SetVector("_ShadowSize", stage12Skybox.GetVector("_ShadowSize"));
        }

        void OnDestroy()
        {
            // 小游戏场景卸载时把全局的天空盒还回去（它是整个游戏共用的设置）
            if (skyInstance != null)
            {
                if (RenderSettings.skybox == skyInstance) RenderSettings.skybox = originalSkybox;
                Destroy(skyInstance);
            }
        }

        /// <summary>
        /// 灯光在两个阶段之间过渡（开场过场里天慢慢变暗）：0 = 第一、二阶段（平行光照常、聚光灯关），
        /// 1 = 第三阶段（聚光灯亮，平行光暗到 stage3DirectionalIntensity、变成冷色，偶尔闪电，见 UpdateLightning）。
        /// </summary>
        void BlendStageLighting(float t)
        {
            t = Mathf.Clamp01(t);
            stageLightBlend = t;
            ApplySky(t);
            foreach (var light in directionalLights)
            {
                if (light == null) continue;
                float full = BaseIntensity(light);
                light.intensity = Mathf.Lerp(full, stage3DirectionalIntensity, t);
                light.color = Color.Lerp(BaseColor(light), stage3DirectionalColor, t);
                light.enabled = light.intensity > 0f;
            }
            foreach (var light in spotLights)
            {
                if (light == null) continue;
                float full = BaseIntensity(light);
                light.intensity = full * t;
                light.enabled = t > 0f;
            }
        }

        /// <summary>灯在场景里设的亮度（第一次碰到时记下来，之后按它的比例调）。</summary>
        float BaseIntensity(Light light)
        {
            if (!baseIntensities.TryGetValue(light, out float value))
            {
                value = light.intensity;
                baseIntensities[light] = value;
            }
            return value;
        }

        readonly Dictionary<Light, float> baseIntensities = new Dictionary<Light, float>();

        /// <summary>灯在场景里设的颜色（第一次碰到时记下来）。</summary>
        Color BaseColor(Light light)
        {
            if (!baseColors.TryGetValue(light, out var value))
            {
                value = light.color;
                baseColors[light] = value;
            }
            return value;
        }

        readonly Dictionary<Light, Color> baseColors = new Dictionary<Light, Color>();

        /// <summary>现在灯光过渡到哪了（0 = 第一、二阶段，1 = 第三阶段）。只有完全是第三阶段时才打闪电。</summary>
        float stageLightBlend;
        float nextLightning = -1f, lightningStart = -1f;
        /// <summary>一次闪电（两下闪 + 拖一点尾巴）多长。</summary>
        const float LightningDuration = 0.6f;

        /// <summary>
        /// 第三阶段每隔 lightningInterval 秒（随机）打一次闪电：平行光猛地亮到 lightningIntensity，闪两下再慢慢暗回去，同时打一声雷（stormThunder）。
        /// 不是第三阶段（或过场还在过渡）时什么都不做。
        /// </summary>
        void UpdateLightning()
        {
            if (stageLightBlend < 1f || directionalLights.Count == 0)
            {
                nextLightning = -1f;
                lightningStart = -1f;
                return;
            }
            float now = Time.time;
            if (nextLightning < 0f) nextLightning = now + Random.Range(lightningInterval.x, lightningInterval.y);
            if (lightningStart < 0f && now >= nextLightning)
            {
                lightningStart = now;
                PlaySound(s => s.stormThunder);
            }
            float flash = 0f;
            if (lightningStart >= 0f)
            {
                float t = now - lightningStart;
                if (t >= LightningDuration)
                {
                    lightningStart = -1f;
                    nextLightning = now + Random.Range(lightningInterval.x, lightningInterval.y);
                }
                else flash = LightningFlash(t);
            }
            float intensity = Mathf.Lerp(stage3DirectionalIntensity, lightningIntensity, flash);
            foreach (var light in directionalLights)
            {
                if (light == null) continue;
                light.intensity = intensity;
                light.enabled = intensity > 0f;
            }
        }

        /// <summary>闪电的亮度曲线（0–1）：一下很亮的闪，停一瞬，再闪一下，然后拖着尾巴暗下去。</summary>
        static float LightningFlash(float t)
        {
            float first = Mathf.Exp(-Mathf.Pow((t - 0.04f) / 0.035f, 2f));
            float second = 0.85f * Mathf.Exp(-Mathf.Pow((t - 0.2f) / 0.045f, 2f));
            float tail = t > 0.2f ? 0.85f * Mathf.Exp(-(t - 0.2f) / 0.12f) : 0f;
            return Mathf.Clamp01(Mathf.Max(first, Mathf.Max(second, tail)));
        }

        /// <summary>
        /// 第三阶段的开场过场（Stage3Cutscene）：演完或跳过后棋盘摆成第三阶段的样子，镜头回到第三阶段的视角。
        /// 和沙尘风暴那条路做的事一样，只是换成演出来。
        /// </summary>
        IEnumerator PlayStage3Cutscene()
        {
            cameraTurning = true;
            hud.HideCaption();
            hud.SetStage3(true);
            if (cameraFit != null) cameraFit.SetOrbit(0f, 0f, 1f);
            yield return stage3Cutscene.Play(new Stage3Cutscene.Context
            {
                Board = board,
                Camera = boardCamera,
                CameraFit = cameraFit,
                GamePitch = stage3CameraPitch > 0f ? stage3CameraPitch : cameraFit != null ? cameraFit.pitch : 65f,
                GameFieldOfView = stage3FieldOfView,
                GameZoom = stage3Zoom,
                BlendLighting = BlendStageLighting,
                FinishBoard = () =>
                {
                    board.FinishStage3Reveal();
                    board.SyncAll();
                    ApplyStageLighting(true);
                    board.Highlight(null, null, null, null);
                },
                HudRoot = transform,
            });
            FaceCamera.FollowCameraPitch = true;
            cameraTurning = false;
            orbitUnlocked = true;
        }

        /// <summary>3D 模型（例如树）用的是受光照的材质，场景里没有灯时补一盏平行光，不然模型是黑的。占位图形和贴图不受光照影响。</summary>
        void EnsureLight()
        {
            if (FindAnyObjectByType<Light>() != null) return;
            var go = new GameObject("Model Light");
            go.transform.SetParent(transform, false);
            go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;
        }
    }
}
