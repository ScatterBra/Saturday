using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SaturdayGame.Chess.View
{
    /// <summary>
    /// 桌面布局（按草图）：左边 “NEW” 规则卡区、中间棋盘、右边规则书，三者平放在同一张桌面上，
    /// 被同一台斜视相机拍到。规则卡区和规则书是平躺在桌面上的 World Space Canvas。
    /// 状态栏、对白字幕、Skip 按钮、结束面板仍然是屏幕最上层的 UI。全部在代码里生成。
    /// </summary>
    public sealed class ChessHud : MonoBehaviour
    {
        /// <summary>桌面上两块区域的尺寸和位置（世界单位，一格 = 1）。DeskCameraFit 用它来框住整个布局。</summary>
        public static class DeskLayout
        {
            public const float PanelWidth = 4.2f;
            public const float PanelDepth = 9f;
            /// <summary>左右两块区域中心离棋盘中心的距离。</summary>
            public const float PanelCenterX = 7f;
            /// <summary>Canvas 每个世界单位的像素数（UI 尺寸按像素写）。</summary>
            public const float PixelsPerUnit = 100f;
            public const float HalfExtentX = PanelCenterX + PanelWidth / 2 + 0.2f;
            public const float HalfExtentZ = PanelDepth / 2 + 0.1f;
        }

        static readonly Color Paper = new Color(0.95f, 0.92f, 0.84f, 0.96f);
        static readonly Color Ink = new Color(0.16f, 0.12f, 0.1f);
        /// <summary>直接写在深色木桌上的字（左边 NEW 区没有底图时）。</summary>
        static readonly Color DeskInk = new Color(0.96f, 0.91f, 0.82f);

        public event Action<int> RuleCardClicked;
        /// <summary>点了一张灰掉（现在用不了）的规则卡。</summary>
        public event Action<RuleBase> DisabledCardClicked;
        public event Action SkipClicked;
        public event Action PlayAgainClicked;
        public event Action BackClicked;
        /// <summary>点了被吃区里的一枚棋子（只有在复活技能等待点选时才能点）。</summary>
        public event Action<int> LostPieceClicked;
        /// <summary>第三阶段技能栏：点了常驻技能（光束、火龙、雷暴）。</summary>
        public event Action<Stage3Skill> SkillClicked;
        /// <summary>第三阶段技能栏：点了手里的卡（用掉）。</summary>
        /// <summary>第三阶段技能栏：把手里的卡存进雷暴。</summary>
        /// <summary>第三阶段：点了棋子头顶弹出的技能图标。</summary>
        /// <summary>点了某枚棋子头顶的技能图标（参数是棋子编号）。</summary>
        public event Action<int> PieceSkillClicked;
        /// <summary>第三阶段：点了雷暴卡上面的 Reset（卡死时把棋子、岩浆重新撒一遍）。</summary>
        public event Action ResetClicked;
        /// <summary>第三阶段：点了左上角的 Quit 并确认（回到整局游戏的开头）。</summary>
        public event Action QuitClicked;

        /// <summary>技能栏上一个按钮的样子。</summary>
        public struct SkillSlot
        {
            public string Title;
            /// <summary>第二行小字，例如 Ready、2 turns、没有象了。</summary>
            public string Detail;
            public bool Interactable;
            /// <summary>亮起来提醒（冷却好了、积累条满了）。</summary>
            public bool Glow;
        }

        Font font;
        /// <summary>标题字体（原来用粗体的地方）；为 null 时用 font 加粗。</summary>
        Font titleFont;
        Text statusText;
        Text newHintText;
        Text ruleBookText;
        Text captionSpeaker;
        Text captionText;
        Text gameOverText;
        GameObject captionRoot;
        GameObject tutorialRoot;
        Text tutorialStep;
        Text tutorialText;
        Outline tutorialBorder;
        float tutorialPopTime = -10f, tutorialPopSize;
        static readonly Color TutorialGold = new Color(1f, 0.84f, 0.4f);
        static readonly Color TutorialGreen = new Color(0.5f, 0.95f, 0.45f);
        GameObject skipButton;
        GameObject gameOverRoot;
        GameObject backButton;
        GameObject exitButton;
        GameObject quitDialogRoot;
        RectTransform cardsRoot;
        readonly List<GameObject> cards = new List<GameObject>();

        // ---------- 规则卡悬停放大 ----------
        // 鼠标停在桌上的纸片上：纸片飘起来、正对镜头、变大；移开就落回桌面
        /// <summary>飘起来的卡片占屏幕高度的比例。</summary>
        const float CardLiftScreenHeight = 0.42f;
        /// <summary>飘起来的卡片离镜头多远（世界单位）。只影响和别的东西谁挡谁，大小由上面的比例决定。</summary>
        const float CardLiftDistance = 2.5f;
        /// <summary>飘起 / 落下用多少秒。</summary>
        const float CardLiftDuration = 0.18f;
        /// <summary>飘起来的卡片比原来的位置再往上抬多少（占屏幕高度的比例），少盖住下面那张。</summary>
        const float CardLiftRaise = 0.08f;
        Camera deskCamera;
        bool cardsFlying;
        RectTransform liftedCard;
        readonly Dictionary<RectTransform, float> cardLift = new Dictionary<RectTransform, float>();
        readonly List<RuleBase> ruleBook = new List<RuleBase>();
        RectTransform lostRoot;
        GridLayoutGroup lostGrid;
        float lostWidth;
        /// <summary>Lost pieces 标题离规则书上边多远（像素，规则书高 900）。</summary>
        const float LostTitleTop = 540f;
        /// <summary>被吃区：一排几个、几排（4 × 3 = 12 个），每格多大、间隔多少（像素）。</summary>
        const int LostColumns = 4, LostRows = 3;
        const float LostCell = 70f, LostSpacing = 8f;

        /// <summary>按被吃棋子的数量排格子：12 个以内一排 4 个；更多时每排多放几个、格子缩小，还是 3 排装下。</summary>
        void FitLostGrid(int count)
        {
            int columns = Mathf.Max(LostColumns, Mathf.CeilToInt(count / (float)LostRows));
            float cell = Mathf.Min(LostCell, (lostWidth - (columns - 1) * LostSpacing) / columns);
            lostGrid.constraintCount = columns;
            lostGrid.cellSize = new Vector2(cell, cell);
        }
        Image stormOverlay;
        RectTransform tooltipRoot;
        Text tooltipTitle;
        Text tooltipOwner;
        Text tooltipBody;
        Text tooltipStatus;
        /// <summary>风暴之后：规则书换成第三阶段的规则。</summary>
        bool stage3;
        GameObject skillBar;
        Button thunderButton;
        Text thunderTitle, thunderDetail;
        Button resetButton;
        GameObject stage3Buttons;
        // 棋子头顶的技能图标
        /// <summary>头顶技能按钮：每枚能放技能的棋子一个，用完的收起来留着下次用。</summary>
        sealed class PieceSkillWidget
        {
            public RectTransform Root;
            public Button Button;
            public Image Icon;
            public Outline Outline;
            public Text Word, Detail;
            /// <summary>图标外面一圈红色呼吸光：技能能放的时候一涨一落。</summary>
            public Image Glow;
            public float Phase;
            public int PieceId;
            /// <summary>平时图标下面的小字，和鼠标停上去时换成的小字（变灰的图标写为什么放不了）。</summary>
            public string BaseDetail, HoverDetail;
        }
        static readonly Color SkillGlowColor = new Color(1f, 0.18f, 0.12f);
        /// <summary>红色呼吸光一呼一吸多少秒。</summary>
        const float SkillGlowPeriod = 1.4f;
        readonly List<PieceSkillWidget> pieceSkills = new List<PieceSkillWidget>();
        RectTransform pieceSkillParent;

        /// <summary>一枚棋子头顶的技能按钮要显示的内容。</summary>
        public struct PieceSkillInfo
        {
            public int PieceId;
            /// <summary>棋子头顶的屏幕像素坐标。</summary>
            public Vector2 Screen;
            public Sprite Icon;
            /// <summary>没有图标时按钮上写的字。</summary>
            public string Word;
            /// <summary>图标下面的小字（可以为空）。</summary>
            public string Detail;
            /// <summary>鼠标停在图标上时换成的小字（例如变灰的技能为什么放不了）；为空就不换。</summary>
            public string HoverDetail;
            public bool Interactable;
            /// <summary>正在选这个技能的目标。</summary>
            public bool Active;
        }
        RectTransform thunderFill;
        PieceArt art;
        ChessDesk desk;

        public static ChessHud Create(Transform parent, Camera deskCamera, PieceArt art = null, ChessDesk desk = null,
            Font titleFont = null, Font bodyFont = null)
        {
            var go = new GameObject("HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var hud = go.AddComponent<ChessHud>();
            hud.art = art;
            hud.desk = desk;
            hud.font = bodyFont;
            hud.titleFont = titleFont;
            hud.deskCamera = deskCamera;
            hud.Build(parent, deskCamera);
            return hud;
        }

        /// <summary>
        /// 平躺在桌面上的一块 World Space Canvas。场景里摆了这块区域（ChessDesk.newArea / ruleBook）时挂在它下面、跟着它走；
        /// 没摆就放在 (centerX, -0.075, 0)（没有场景桌面时的旧布局）。
        /// </summary>
        static RectTransform DeskCanvas(Transform parent, Transform area, string name, float centerX, Camera camera)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var rt = (RectTransform)go.transform;
            rt.SetParent(area != null ? area : parent, false);
            rt.sizeDelta = new Vector2(DeskLayout.PanelWidth, DeskLayout.PanelDepth) * DeskLayout.PixelsPerUnit;
            // 场景里的区域本身已经在纸面高度（NEW 区在桌面上，规则书在本子顶面），字只抬高一点点；没有场景桌面时贴在旧的桌面高度 y = -0.08
            rt.localPosition = area != null ? new Vector3(0f, 0.001f, 0f) : new Vector3(centerX, -0.075f, 0f);
            // Canvas 默认面朝 -Z，绕 X 转 90° 后面朝上、顶边朝远处，平躺在桌面上
            rt.localRotation = Quaternion.Euler(90f, 0f, 0f);
            rt.localScale = Vector3.one / DeskLayout.PixelsPerUnit;
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            // 世界空间里的文字按 3 倍分辨率栅格化，斜着看也不糊
            go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            return rt;
        }

        void Build(Transform deskParent, Camera deskCamera)
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = (RectTransform)transform;

            // 左边：NEW 规则卡区（平放在桌面上）
            var newArea = desk != null ? desk.newArea : null;
            var leftCanvas = DeskCanvas(deskParent, newArea, "Desk New", -DeskLayout.PanelCenterX, deskCamera);
            var left = Panel(leftCanvas, "New", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Paper);
            // 场景里摆了桌面：NEW 区有底图就透出底图；没有底图就不铺纸，字直接写在木桌上
            bool bareDesk = desk != null && !ChessDesk.HasArt(newArea);
            if (desk != null) left.GetComponent<Image>().color = Color.clear;
            var title = Label(left, "Title", "NEW", 44, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(24, -18), new Vector2(-48, 60));
            newHintText = Label(left, "Hint", "", 22, FontStyle.Italic, TextAnchor.UpperLeft, new Vector2(24, -84), new Vector2(-48, 120));
            if (bareDesk) title.color = newHintText.color = DeskInk;
            // NEW 标题和下面的说明文字不显示（状态栏已经说了要做什么），规则卡从这一栏顶上开始排
            title.gameObject.SetActive(false);
            newHintText.gameObject.SetActive(false);
            cardsRoot = Rect(left, "Cards", new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(-40, -44));
            var layout = cardsRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;

            // 右边：规则书（平放在桌面上）
            var bookArea = desk != null ? desk.ruleBook : null;
            var rightCanvas = DeskCanvas(deskParent, bookArea, "Desk RuleBook", DeskLayout.PanelCenterX, deskCamera);
            var right = Panel(rightCanvas, "RuleBook", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Paper);
            bool bookArt = ChessDesk.HasArt(bookArea);
            // 规则书的底图是场景里的 SpriteRenderer，这里的纸就不画了
            if (bookArt) right.GetComponent<Image>().color = Color.clear;
            // 规则书底图左边是线圈，字往右让开；右边是本子的厚度
            float bookLeft = bookArt ? 72f : 24f, bookRight = bookArt ? 40f : 24f;
            Label(right, "Title", "Rule Book", 40, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(bookLeft, -22), new Vector2(-(bookLeft + bookRight), 60));
            ruleBookText = Label(right, "Rules", "", 26, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(bookLeft, -84), new Vector2(-(bookLeft + bookRight), -110));
            // 规则多了就自动缩小字号，不会压到下面的被吃区
            ruleBookText.resizeTextForBestFit = true;
            ruleBookText.resizeTextMinSize = 12;
            ruleBookText.resizeTextMaxSize = RuleBookFontSize;
            ruleBookText.verticalOverflow = VerticalWrapMode.Truncate;
            // 正文的下边停在 Lost pieces 标题上面
            ruleBookText.rectTransform.anchorMin = new Vector2(0, 1f - (LostTitleTop - 5f) / (DeskLayout.PanelDepth * DeskLayout.PixelsPerUnit));
            ruleBookText.rectTransform.sizeDelta = new Vector2(-(bookLeft + bookRight), -110);

            // 规则书下半部分：我方被吃的棋子（复活技能在这里点选）
            // 一排 LostColumns 个、LostRows 排，正好装 12 个；标题下面紧跟着从上往下排
            Label(right, "LostTitle", "Lost pieces", 26, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(bookLeft, -LostTitleTop), new Vector2(-(bookLeft + bookRight), 34));
            lostWidth = DeskLayout.PanelWidth * DeskLayout.PixelsPerUnit - bookLeft - bookRight;
            lostRoot = Rect(right, "Lost", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2((bookLeft - bookRight) / 2, -(LostTitleTop + 40f)), new Vector2(-(bookLeft + bookRight), LostRows * LostCell + (LostRows - 1) * LostSpacing));
            lostGrid = lostRoot.gameObject.AddComponent<GridLayoutGroup>();
            lostGrid.spacing = new Vector2(LostSpacing, LostSpacing);
            lostGrid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            lostGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            FitLostGrid(0);

            // 上方状态栏
            var statusPanel = Panel(root, "Status", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(980, 56), new Color(0.1f, 0.08f, 0.08f, 0.8f));
            statusText = Label(statusPanel, "Text", "", 26, FontStyle.Bold, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, stretch: true);
            statusText.color = Color.white;

            // 下方字幕
            // 宽 1200：左下角的技能栏（x 16~346）露在外面，不会被盖住
            var caption = Panel(root, "Caption", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(1200, 150), new Color(0.03f, 0.02f, 0.02f, 0.96f));
            captionRoot = caption.gameObject;
            captionSpeaker = Label(caption, "Speaker", "", 28, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(30, -14), new Vector2(-60, 36));
            captionSpeaker.color = new Color(1f, 0.8f, 0.45f);
            captionText = Label(caption, "Line", "", 34, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(30, -54), new Vector2(-60, 84));
            captionText.color = Color.white;
            // 右下角的小提示：对白要点一下才继续
            var hint = Label(caption, "Continue", "click to continue >", 20, FontStyle.Normal, TextAnchor.LowerRight, new Vector2(-14, 8), new Vector2(-28, 22));
            var hintRect = hint.rectTransform;
            hintRect.anchorMin = hintRect.anchorMax = hintRect.pivot = new Vector2(1, 0);
            hintRect.anchoredPosition = new Vector2(-20, 10);
            hintRect.sizeDelta = new Vector2(320, 26);
            hint.color = new Color(1f, 1f, 1f, 0.6f);
            captionRoot.SetActive(false);

            // 屏幕正中间的操作教程（转视角 / 缩放 / 归位），不挡鼠标
            // 深色几乎不透明的底 + 一圈亮边，字用粗体，压在什么画面上都看得清
            var tutorial = Panel(root, "Tutorial", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000, 170), new Color(0.05f, 0.04f, 0.04f, 0.95f));
            tutorial.GetComponent<Image>().raycastTarget = false;
            tutorialBorder = tutorial.gameObject.AddComponent<Outline>();
            tutorialBorder.effectDistance = new Vector2(3, -3);
            tutorialBorder.effectColor = TutorialGold;
            tutorialRoot = tutorial.gameObject;
            tutorialStep = Label(tutorial, "Step", "", 24, FontStyle.Bold, TextAnchor.UpperCenter, new Vector2(0, -12), new Vector2(0, 32));
            // 字放在小标题下面的那块区域里，太长就自动缩小字号，不会出框
            tutorialText = Label(tutorial, "Text", "", 34, FontStyle.Bold, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, stretch: true);
            tutorialText.rectTransform.offsetMin = new Vector2(30, 14);
            tutorialText.rectTransform.offsetMax = new Vector2(-30, -50);
            tutorialText.resizeTextForBestFit = true;
            tutorialText.resizeTextMinSize = 18;
            tutorialText.resizeTextMaxSize = 34;
            tutorialText.verticalOverflow = VerticalWrapMode.Truncate;
            tutorialText.color = Color.white;
            tutorialRoot.SetActive(false);

            // 跳过按钮（城堡选藏身棋子时用）
            skipButton = Button(root, "Skip", "Skip", new Vector2(0.5f, 0), new Vector2(0, 184), new Vector2(220, 56), () => SkipClicked?.Invoke()).gameObject;
            skipButton.SetActive(false);

            // 结束面板
            var dim = Panel(root, "GameOver", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.55f));
            gameOverRoot = dim.gameObject;
            var box = Panel(dim, "Box", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(720, 320), Paper);
            gameOverText = Label(box, "Text", "", 34, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0, -30), new Vector2(-60, 160));
            var buttonRow = Rect(box, "Buttons", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(600, 64));
            Button(buttonRow, "PlayAgain", "Play again", new Vector2(0.5f, 0.5f), new Vector2(-150, 0), new Vector2(260, 64), () => PlayAgainClicked?.Invoke());
            backButton = Button(buttonRow, "Back", "Back to office", new Vector2(0.5f, 0.5f), new Vector2(150, 0), new Vector2(260, 64), () => BackClicked?.Invoke()).gameObject;
            // 单独运行（打包出来的游戏）时没有办公室可回，这个位置放退出按钮
            exitButton = Button(buttonRow, "Exit", "Exit", new Vector2(0.5f, 0.5f), new Vector2(150, 0), new Vector2(260, 64), QuitGame).gameObject;
            gameOverRoot.SetActive(false);

            BuildSkillBar(root);
            BuildPieceSkill(root);
            BuildTooltip(root);

            // 风暴：盖住整个画面的沙尘，透明度由控制器控制
            stormOverlay = Panel(root, "Storm", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.62f, 0.55f, 0.45f, 0f)).GetComponent<Image>();
            stormOverlay.raycastTarget = false;

            BuildQuitDialog(root);
        }

        /// <summary>按 Esc 弹出的“退出游戏？”确认框。单独一块画布、排在最上层，盖住所有 HUD。</summary>
        void BuildQuitDialog(RectTransform root)
        {
            var layer = Rect(root, "QuitDialog", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var canvas = layer.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 100;
            layer.gameObject.AddComponent<GraphicRaycaster>();
            quitDialogRoot = layer.gameObject;
            var dim = Panel(layer, "Dim", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.55f));
            var box = Panel(dim, "Box", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640, 260), Paper);
            dialogText = Label(box, "Text", "Quit the game?", 34, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0, -30), new Vector2(-60, 110));
            var buttonRow = Rect(box, "Buttons", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(560, 64));
            dialogConfirmLabel = Button(buttonRow, "Quit", "Quit", new Vector2(0.5f, 0.5f), new Vector2(-140, 0), new Vector2(240, 64), ConfirmDialog).GetComponentInChildren<Text>();
            Button(buttonRow, "Cancel", "Keep playing", new Vector2(0.5f, 0.5f), new Vector2(140, 0), new Vector2(240, 64), HideQuitDialog);
            quitDialogRoot.SetActive(false);
        }

        // ---------- 对外接口 ----------

        public void ResetForNewGame()
        {
            ruleBook.Clear();
            stage3 = false;
            HideTooltip();
            RefreshRuleBook();
            HideOffers();
            HideCaption();
            HideTutorial();
            ShowSkip(false);
            skillBar.SetActive(false);
            stage3Buttons.SetActive(false);
            HidePieceSkill();
            gameOverRoot.SetActive(false);
        }

        public void SetStatus(string text) => statusText.text = text;

        public void SetNewHint(string text) => newHintText.text = text;

        /// <summary>弹出规则卡。disabled = 现在用不了的卡，排在后面、灰着显示，点了触发 DisabledCardClicked。</summary>
        public void ShowOffers(IReadOnlyList<RuleBase> rules, OfferKind kind = OfferKind.StageCard, IReadOnlyList<RuleBase> disabled = null)
        {
            HideOffers();
            switch (kind)
            {
                case OfferKind.Emergency: newHintText.text = "Check! Pick a skill, or skip:"; break;
                case OfferKind.Stage3: newHintText.text = "Pick a card - it works right away and doesn't use your turn:"; break;
                default: newHintText.text = "Pick a house rule:"; break;
            }
            var looks = ShuffledCardSprites();
            for (int i = 0; i < rules.Count; i++)
            {
                int index = i;
                var look = looks.Count > 0 ? looks[i % looks.Count] : null;
                cards.Add(Card(rules[i], look, () => RuleCardClicked?.Invoke(index)));
            }
            if (disabled == null) return;
            for (int i = 0; i < disabled.Count; i++)
            {
                var rule = disabled[i];
                var look = looks.Count > 0 ? looks[(rules.Count + i) % looks.Count] : null;
                cards.Add(Card(rule, look, () => DisabledCardClicked?.Invoke(rule), usable: false));
            }
        }

        public void HideOffers()
        {
            foreach (var card in cards) ViewUtil.Destroy(card);
            cards.Clear();
            cardsFlying = false;
        }

        /// <summary>规则生效了：一直生效的规则（有 RuleBookText）写进规则书，一次性的技能不写。</summary>
        public void AddRule(RuleBase rule)
        {
            if (string.IsNullOrEmpty(rule.RuleBookText) || ruleBook.Contains(rule)) return;
            ruleBook.Add(rule);
            RefreshRuleBook();
        }

        /// <summary>进入第三阶段：规则书的基本规则换成城堡营救的规则。</summary>
        public void SetStage3(bool value)
        {
            stage3 = value;
            RefreshRuleBook();
        }

        /// <summary>在鼠标旁边显示棋子说明。screenPosition 是鼠标的屏幕像素坐标。</summary>
        public void ShowTooltip(PieceTooltip.Info info, Vector2 screenPosition)
        {
            tooltipTitle.text = info.Title;
            tooltipOwner.text = info.Owner;
            tooltipOwner.color = info.IsYours ? new Color(0.15f, 0.4f, 0.75f) : new Color(0.7f, 0.2f, 0.15f);
            tooltipBody.text = info.Body ?? "";
            tooltipBody.gameObject.SetActive(!string.IsNullOrEmpty(info.Body));
            tooltipStatus.text = info.Status ?? "";
            tooltipStatus.gameObject.SetActive(!string.IsNullOrEmpty(info.Status));
            tooltipRoot.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(tooltipRoot);

            // 屏幕像素 → 参考分辨率下的 Canvas 坐标；放在鼠标右下方，靠近屏幕边缘就翻到另一边
            var canvasRect = (RectTransform)transform;
            float scale = canvasRect.lossyScale.x > 0f ? canvasRect.lossyScale.x : 1f;
            var p = screenPosition / scale;
            var size = tooltipRoot.rect.size;
            var canvasSize = canvasRect.rect.size;
            const float offset = 24f;
            float x = p.x + offset;
            float y = p.y - offset;
            if (x + size.x > canvasSize.x - 8f) x = p.x - offset - size.x;
            if (y - size.y < 8f) y = p.y + offset + size.y;
            tooltipRoot.anchoredPosition = new Vector2(Mathf.Max(8f, x), Mathf.Min(canvasSize.y - 8f, y));
        }

        public void HideTooltip()
        {
            if (tooltipRoot != null) tooltipRoot.gameObject.SetActive(false);
        }

        public void ShowCaption(string speaker, string text)
        {
            captionRoot.SetActive(true);
            captionSpeaker.text = speaker ?? "";
            captionText.text = text;
        }

        public void HideCaption() => captionRoot.SetActive(false);

        /// <summary>屏幕中间的操作教程：step 是“1 / 3”这样的小标题，text 是要玩家做的事。</summary>
        public void ShowTutorial(string step, string text)
        {
            tutorialRoot.SetActive(true);
            tutorialStep.text = step;
            tutorialStep.color = TutorialGold;
            tutorialText.text = text;
            tutorialText.color = Color.white;
            tutorialBorder.effectColor = TutorialGold;
            PopTutorial(0.06f);
        }

        /// <summary>玩家照着做到了：小标题变成绿色的 NICE!，整块变绿、弹一下。</summary>
        public void TutorialSucceeded()
        {
            tutorialStep.text = "NICE!";
            tutorialStep.color = TutorialGreen;
            tutorialText.color = TutorialGreen;
            tutorialBorder.effectColor = TutorialGreen;
            PopTutorial(0.14f);
        }

        void PopTutorial(float size)
        {
            tutorialPopTime = Time.unscaledTime;
            tutorialPopSize = size;
        }

        /// <summary>教程框弹一下：0.35 秒内先放大再缩回。</summary>
        void UpdateTutorialPop()
        {
            if (tutorialRoot == null || !tutorialRoot.activeSelf) return;
            float k = (Time.unscaledTime - tutorialPopTime) / 0.35f;
            tutorialRoot.transform.localScale = Vector3.one * (k < 1f ? 1f + tutorialPopSize * Mathf.Sin(k * Mathf.PI) : 1f);
        }

        public void HideTutorial() => tutorialRoot.SetActive(false);

        public void ShowSkip(bool show) => skipButton.SetActive(show);

        /// <summary>Skip 按钮上的字。</summary>
        public void SetSkipLabel(string text)
        {
            var label = skipButton.GetComponentInChildren<Text>();
            if (label != null) label.text = text;
        }

        /// <summary>刷新第三阶段的技能栏（visible = false 时收起来）。charge / max 是雷暴积累条。</summary>
        bool thunderGlow;

        /// <summary>雷暴充满、能放的时候按钮一闪一闪（颜色在两种橙色之间来回，微微放大）。</summary>
        void Update()
        {
            UpdateTutorialPop();
            UpdateSkillGlows();
            UpdateCardHover();
            if (!thunderGlow || thunderButton == null || !skillBar.activeSelf) return;
            float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
            thunderButton.image.color = Color.Lerp(new Color(0.85f, 0.5f, 0.12f, 0.95f), new Color(0.95f, 0.68f, 0.2f, 1f), k);
            thunderButton.transform.localScale = Vector3.one * (1f + 0.04f * k);
        }

        public void SetSkillBar(bool visible, SkillSlot thunder, int charge, int max, bool canReset = false)
        {
            skillBar.SetActive(visible);
            stage3Buttons.SetActive(visible);
            if (!visible) return;
            resetButton.interactable = canReset;
            resetButton.GetComponent<Image>().color = canReset ? new Color(0.3f, 0.24f, 0.2f, 0.92f) : new Color(0.25f, 0.22f, 0.2f, 0.6f);
            Apply(thunderButton, thunderTitle, thunderDetail, thunder);
            thunderGlow = thunder.Glow;
            if (!thunderGlow) thunderButton.transform.localScale = Vector3.one;
            thunderFill.anchorMax = new Vector2(max > 0 ? Mathf.Clamp01((float)charge / max) : 0f, 1f);
        }

        static void Apply(Button button, Text title, Text detail, SkillSlot slot)
        {
            title.text = slot.Title;
            detail.text = slot.Detail ?? "";
            button.interactable = slot.Interactable;
            var image = button.GetComponent<Image>();
            image.color = !slot.Interactable ? new Color(0.25f, 0.22f, 0.2f, 0.75f)
                : slot.Glow ? new Color(0.85f, 0.55f, 0.15f, 0.95f) : new Color(0.3f, 0.24f, 0.2f, 0.92f);
            title.color = slot.Interactable ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            detail.color = slot.Interactable ? new Color(1f, 0.92f, 0.75f) : new Color(1f, 1f, 1f, 0.35f);
        }

        /// <summary>
        /// 在每枚棋子头顶弹出技能图标（list 里一枚一个），多出来的收起来。
        /// 有图标时不画方形底，圆形图标本身就是按钮；正在瞄准时图标放大一点，用不了时变灰变淡。
        /// </summary>
        public void ShowPieceSkills(IReadOnlyList<PieceSkillInfo> list)
        {
            var canvasRect = (RectTransform)transform;
            float scale = canvasRect.lossyScale.x > 0f ? canvasRect.lossyScale.x : 1f;
            while (pieceSkills.Count < list.Count) pieceSkills.Add(CreatePieceSkill());
            for (int i = 0; i < pieceSkills.Count; i++)
            {
                var w = pieceSkills[i];
                if (i >= list.Count)
                {
                    w.Root.gameObject.SetActive(false);
                    continue;
                }
                var info = list[i];
                w.PieceId = info.PieceId;
                w.Root.anchoredPosition = info.Screen / scale + new Vector2(0f, 10f);
                bool hasIcon = info.Icon != null;
                w.Icon.sprite = info.Icon;
                w.Icon.enabled = hasIcon;
                // 放不了：图标去色变灰，但不调淡（原来半透明太浅，看不清）
                w.Icon.material = info.Interactable ? null : GrayscaleMaterial();
                w.Icon.color = info.Interactable ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f);
                w.Icon.rectTransform.localScale = Vector3.one * (hasIcon && info.Active ? 1.12f : 1f);
                w.Word.text = hasIcon ? "" : info.Word;
                w.Word.color = info.Interactable ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                w.BaseDetail = info.Detail ?? "";
                w.HoverDetail = info.HoverDetail;
                w.Detail.text = PointerOver(w) && !string.IsNullOrEmpty(w.HoverDetail) ? w.HoverDetail : w.BaseDetail;
                w.Button.interactable = info.Interactable;
                var buttonColor = info.Active ? new Color(1f, 0.82f, 0.3f, 0.98f)
                    : info.Interactable ? new Color(0.85f, 0.5f, 0.12f, 0.95f) : new Color(0.25f, 0.22f, 0.2f, 0.8f);
                w.Button.GetComponent<Image>().color = hasIcon ? Color.clear : buttonColor;
                w.Outline.enabled = !hasIcon;
                // 能放的技能图标外面一圈红光；正在选目标的那一枚不亮（它已经放大了）
                w.Glow.enabled = info.Interactable && !info.Active;
                w.Root.gameObject.SetActive(true);
            }
        }

        /// <summary>鼠标在不在这个技能图标上（HUD 是 Screen Space Overlay，不用相机）。</summary>
        static bool PointerOver(PieceSkillWidget w)
        {
            var mouse = Mouse.current;
            return mouse != null && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)w.Button.transform, mouse.position.ReadValue(), null);
        }

        static Material grayscaleMaterial;

        /// <summary>把 UI 图标变成灰度的材质（Resources 里的 UIGrayscale）；找不到着色器时返回 null（图标保持原色）。</summary>
        static Material GrayscaleMaterial()
        {
            if (grayscaleMaterial != null) return grayscaleMaterial;
            var shader = Resources.Load<Shader>("UIGrayscale");
            if (shader == null) return null;
            grayscaleMaterial = new Material(shader) { name = "UI Grayscale", hideFlags = HideFlags.DontSave };
            return grayscaleMaterial;
        }

        static Sprite glowRing;

        /// <summary>一圈柔光的贴图（运行时生成）：中间淡、边上一圈亮、往外渐隐。技能图标外面的红光用它。</summary>
        static Sprite GlowRingSprite()
        {
            if (glowRing != null) return glowRing;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // 一圈亮环（在 0.72 处最亮）+ 里面一层淡淡的底光，到边缘为 0
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.13f, 2f));
                    float fill = 0.3f * Mathf.Clamp01(1f - r / 0.8f);
                    float a = Mathf.Clamp01(ring + fill) * Mathf.Clamp01((1f - r) / 0.1f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            glowRing = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            glowRing.hideFlags = HideFlags.DontSave;
            return glowRing;
        }

        /// <summary>技能图标外面那圈红光一涨一落（亮度 0.3–1，大小 ±10%），几个图标各自错开。</summary>
        void UpdateSkillGlows()
        {
            foreach (var w in pieceSkills)
            {
                if (!w.Root.gameObject.activeSelf || !w.Glow.enabled) continue;
                float t = (Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / SkillGlowPeriod + w.Phase) + 1f) * 0.5f;
                var c = SkillGlowColor;
                c.a = Mathf.Lerp(0.3f, 1f, t);
                w.Glow.color = c;
                w.Glow.rectTransform.localScale = Vector3.one * (0.95f + 0.15f * t);
            }
        }

        public void HidePieceSkill()
        {
            foreach (var w in pieceSkills) w.Root.gameObject.SetActive(false);
        }

        /// <summary>风暴沙尘的浓度，0 = 看不见，1 = 完全盖住画面。</summary>
        public void SetStorm(float amount)
        {
            var c = stormOverlay.color;
            c.a = Mathf.Clamp01(amount);
            stormOverlay.color = c;
        }

        /// <summary>
        /// 刷新规则书下半部分的被吃棋子。pickable 里的棋子可以点（复活技能等待点选时），其余只是显示。
        /// </summary>
        public void SetLostPieces(IEnumerable<Piece> lost, ICollection<int> pickable)
        {
            for (int i = lostRoot.childCount - 1; i >= 0; i--) ViewUtil.Destroy(lostRoot.GetChild(i).gameObject);
            var lostList = new List<Piece>(lost);
            FitLostGrid(lostList.Count);
            foreach (var piece in lostList)
            {
                int id = piece.Id;
                bool canPick = pickable != null && pickable.Contains(id);
                var go = new GameObject($"Lost {piece.Type}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(lostRoot, false);
                var image = go.GetComponent<Image>();
                var sprite = art != null ? art.Resolve(piece).Sprite : null;
                if (sprite != null)
                {
                    image.sprite = sprite;
                    image.preserveAspect = true;
                    image.color = canPick || pickable == null ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                }
                else
                {
                    image.color = new Color(0.85f, 0.8f, 0.7f, canPick || pickable == null ? 1f : 0.45f);
                    var letter = Label((RectTransform)go.transform, "Letter", PieceValues.Letter(piece.Type), 40, FontStyle.Bold, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, stretch: true);
                    letter.color = Ink;
                }
                if (canPick)
                {
                    var outline = go.AddComponent<Outline>();
                    outline.effectColor = new Color(0.2f, 0.6f, 1f);
                    outline.effectDistance = new Vector2(4, 4);
                    go.AddComponent<Button>().onClick.AddListener(() => LostPieceClicked?.Invoke(id));
                    // 平时不描边，鼠标停上去才描蓝色轮廓；停在上面时规则书不描黄边、点了也不会被拿起来
                    go.AddComponent<LostPieceHover>();
                }
            }
        }

        public void ShowGameOver(string text, bool canGoBack)
        {
            gameOverText.text = text;
            backButton.SetActive(canGoBack);
            exitButton.SetActive(!canGoBack);
            gameOverRoot.SetActive(true);
        }

        // ---------- 退出 ----------

        static bool quitDialogOpen;
        static int quitDialogClosedFrame = -1;
        float timeScaleBeforeQuitDialog = 1f;
        Text dialogText, dialogConfirmLabel;
        Action dialogConfirm;

        public bool QuitDialogOpen => quitDialogOpen;

        /// <summary>退出确认框开着，或者这一帧刚关掉：棋盘、对白、过场都不要响应这一帧的输入（关框的那一下点击 / Esc 不能漏下去）。</summary>
        public static bool QuitDialogBlocking => quitDialogOpen || Time.frameCount == quitDialogClosedFrame;

        /// <summary>弹出退出确认框，游戏暂停（时间和声音都停）。</summary>
        public void ShowQuitDialog() => ShowConfirm("Quit the game?", "Quit", QuitGame);

        /// <summary>
        /// 同一个确认框换上别的文字和确认动作（Reset、Quit 用）。点确认先关框、恢复暂停，再执行 onConfirm；点 Keep playing 或按 Esc 什么都不做。
        /// </summary>
        public void ShowConfirm(string text, string confirmLabel, Action onConfirm)
        {
            if (quitDialogOpen) return;
            dialogText.text = text;
            dialogConfirmLabel.text = confirmLabel;
            dialogConfirm = onConfirm;
            quitDialogOpen = true;
            HideTooltip();
            timeScaleBeforeQuitDialog = Time.timeScale;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            quitDialogRoot.SetActive(true);
        }

        public void HideQuitDialog()
        {
            if (!quitDialogOpen) return;
            quitDialogOpen = false;
            quitDialogClosedFrame = Time.frameCount;
            Time.timeScale = timeScaleBeforeQuitDialog;
            AudioListener.pause = false;
            quitDialogRoot.SetActive(false);
        }

        void ConfirmDialog()
        {
            var action = dialogConfirm;
            dialogConfirm = null;
            HideQuitDialog();
            action?.Invoke();
        }

        static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnDestroy()
        {
            // 场景卸载时框还开着：把暂停恢复，不然下一个场景时间是停的
            if (quitDialogOpen) HideQuitDialog();
        }

        // ---------- 内部 ----------

        /// <summary>规则书正文最大字号（第一、二阶段）；规则多了会自动缩小。</summary>
        const int RuleBookFontSize = 22;
        /// <summary>第三阶段规则书正文最大字号。</summary>
        const int Stage3RuleBookFontSize = 34;

        /// <summary>
        /// 规则书只写一直生效的规则：基本规则（第三阶段换成城堡营救的规则）+ 生效中的常驻规则（各一两句）。
        /// 一次性技能的说明只在规则卡上；棋子的细节在悬浮窗里。
        /// </summary>
        void RefreshRuleBook()
        {
            // 第三阶段只写风暴后的规则，字大一点（放不下时自动缩小）
            ruleBookText.resizeTextMaxSize = stage3 ? Stage3RuleBookFontSize : RuleBookFontSize;
            var sb = new StringBuilder();
            if (!stage3)
            {
                sb.Append("<b>Regular chess, except:</b>\n");
                sb.Append("  • get checkmated and you lose\n");
                sb.Append("  • in check? you may use a skill\n");
                sb.Append("  • no castling, no en passant\n");
                sb.Append("  • pawns always promote to queens\n");
            }
            else
            {
                sb.Append("<b>After the storm:</b>\n");
                sb.Append("  • the king and queen hide in the castle\n");
                sb.Append("  • take out every guard, then walk any piece in to take the castle!\n");
                sb.Append("  • lose all your pieces and you lose\n");
                sb.Append("  • no check, no coming back, kings can be taken\n");
                sb.Append("  • nobody can step on lava; whatever falls in is gone\n");
                sb.Append("  • wet + fire = boom (blasts neighbours away)\n");
                sb.Append("  • click a bishop or knight to use its skill\n");
                sb.Append("  • take enemy pieces to charge the thunderstorm\n");
                sb.Append("  • skills and thunder take your turn; cards don't\n");
            }
            // 第一、二阶段的常驻规则（主教、车）第三阶段不再列出来
            if (!stage3)
                foreach (var rule in ruleBook)
                {
                    sb.Append($"\n<b>{rule.Title}</b>\n");
                    sb.Append($"{rule.RuleBookText}\n");
                }
            ruleBookText.text = sb.ToString();
        }

        /// <summary>
        /// 第三阶段的技能栏：屏幕左下角，只有一个雷暴按钮（带积累条），没有标题。积累条满了按钮一闪一闪，点它就放。
        /// 卡牌点了就马上用，不进技能栏。
        /// 象的光束、马的火龙点棋子时在棋子头顶弹出（BuildPieceSkill）。
        /// </summary>
        void BuildSkillBar(RectTransform root)
        {
            // 雷暴卡（2026-12-04 放大到约 1.5 倍，原来 330 × 68 太小看不清）
            const float width = 500f, step = 104f;
            var bar = Rect(root, "Skill Bar", Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(16, 16), new Vector2(width, step));
            skillBar = bar.gameObject;
            float y = 0;
            thunderButton = SkillButton(bar, "Thunder", y, width, () => SkillClicked?.Invoke(Stage3Skill.Thunder), out thunderTitle, out thunderDetail);
            // 积累条：按钮底部一条细长的进度
            var track = Panel((RectTransform)thunderButton.transform, "Track", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(-36, 12), new Color(0, 0, 0, 0.45f));
            track.GetComponent<Image>().raycastTarget = false;
            thunderFill = Panel(track, "Fill", Vector2.zero, new Vector2(0, 1), new Vector2(0, 0.5f), Vector2.zero, Vector2.zero, new Color(0.55f, 0.75f, 1f));
            thunderFill.GetComponent<Image>().raycastTarget = false;
            skillBar.SetActive(false);

            // 左上角：Reset（卡死时把场上棋子和岩浆重新撒一遍）和 Quit（从头开始），都先弹确认框
            const float buttonW = 200f, buttonH = 72f;
            var corner = Rect(root, "Stage3 Buttons", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -16), new Vector2(buttonW * 2 + 12, buttonH));
            stage3Buttons = corner.gameObject;
            resetButton = CornerButton(corner, "Reset", 0f, new Vector2(buttonW, buttonH),
                () => ShowConfirm("Reset the board?\n<size=26>Pieces and lava get scattered again.</size>", "Reset", () => ResetClicked?.Invoke()));
            CornerButton(corner, "Quit", buttonW + 12, new Vector2(buttonW, buttonH),
                () => ShowConfirm("Quit and start over?\n<size=26>The game goes back to the very beginning.</size>", "Quit", () => QuitClicked?.Invoke()));
            stage3Buttons.SetActive(false);
        }

        Button CornerButton(RectTransform parent, string text, float x, Vector2 size, Action onClick)
        {
            var rt = Panel(parent, text, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, 0), size, new Color(0.3f, 0.24f, 0.2f, 0.92f));
            var button = rt.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => onClick());
            var label = Label(rt, "Label", text, 36, FontStyle.Bold, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, true);
            label.color = Color.white;
            return button;
        }

        /// <summary>棋子头顶的技能图标挂在这一层下面（按钮用到时才建，见 CreatePieceSkill）。</summary>
        void BuildPieceSkill(RectTransform root)
        {
            pieceSkillParent = Rect(root, "Piece Skills", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        }

        /// <summary>一个头顶技能按钮：圆形图标（没有图标时是写着字的方形按钮），下面一行小字。</summary>
        PieceSkillWidget CreatePieceSkill()
        {
            const float size = 56f;
            var w = new PieceSkillWidget();
            w.Root = Rect(pieceSkillParent, "Piece Skill", Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(200, size + 24));
            // 红色呼吸光垫在按钮下面，比按钮大一圈，从图标边上往外透出来
            var glowRect = Rect(w.Root, "Glow", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -size / 2f), new Vector2(size * 1.6f, size * 1.6f));
            w.Glow = glowRect.gameObject.AddComponent<Image>();
            w.Glow.sprite = GlowRingSprite();
            w.Glow.color = SkillGlowColor;
            w.Glow.raycastTarget = false;
            w.Phase = UnityEngine.Random.value * Mathf.PI * 2f;
            var buttonRect = Panel(w.Root, "Button", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(size, size), new Color(0.85f, 0.5f, 0.12f, 0.95f));
            w.Outline = buttonRect.gameObject.AddComponent<Outline>();
            w.Outline.effectColor = new Color(0.12f, 0.08f, 0.05f, 0.9f);
            w.Outline.effectDistance = new Vector2(2, -2);
            w.Button = buttonRect.gameObject.AddComponent<Button>();
            w.Button.onClick.AddListener(() => PieceSkillClicked?.Invoke(w.PieceId));
            var iconRect = Rect(buttonRect, "Icon", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            w.Icon = iconRect.gameObject.AddComponent<Image>();
            w.Icon.preserveAspect = true;
            w.Icon.raycastTarget = false;
            w.Word = Label(buttonRect, "Word", "", 15, FontStyle.Bold, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(-6, -6), stretch: true);
            w.Word.raycastTarget = false;
            w.Detail = Label(w.Root, "Detail", "", 16, FontStyle.Bold, TextAnchor.LowerCenter, Vector2.zero, Vector2.zero);
            var detailRect = w.Detail.rectTransform;
            detailRect.anchorMin = new Vector2(0f, 0f);
            detailRect.anchorMax = new Vector2(1f, 0f);
            detailRect.pivot = new Vector2(0.5f, 0f);
            detailRect.anchoredPosition = Vector2.zero;
            detailRect.sizeDelta = new Vector2(0f, 22f);
            w.Detail.color = Color.white;
            w.Detail.raycastTarget = false;
            w.Detail.horizontalOverflow = HorizontalWrapMode.Overflow;
            var shadow = w.Detail.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shadow.effectDistance = new Vector2(2, -2);
            w.Root.gameObject.SetActive(false);
            return w;
        }

        Button SkillButton(RectTransform parent, string name, float y, float width, Action onClick, out Text title, out Text detail)
        {
            var rt = Panel(parent, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, y), new Vector2(width, 104), new Color(0.3f, 0.24f, 0.2f, 0.92f));
            var button = rt.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => onClick());
            title = Label(rt, "Title", "", 34, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(18, -6), new Vector2(-30, 42));
            detail = Label(rt, "Detail", "", 24, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(18, -48), new Vector2(-30, 32));
            title.color = Color.white;
            title.horizontalOverflow = detail.horizontalOverflow = HorizontalWrapMode.Overflow;
            return button;
        }

        /// <summary>棋子说明的小纸条：屏幕最上层，跟着鼠标走，高度随文字自动撑开。</summary>
        void BuildTooltip(RectTransform root)
        {
            tooltipRoot = Panel(root, "Piece Tooltip", Vector2.zero, Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(440, 0), Paper);
            tooltipRoot.GetComponent<Image>().raycastTarget = false;
            var layout = tooltipRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 12, 14);
            layout.spacing = 4;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = tooltipRoot.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var outline = tooltipRoot.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.16f, 0.12f, 0.1f, 0.8f);
            outline.effectDistance = new Vector2(2, -2);

            tooltipTitle = Label(tooltipRoot, "Title", "", 28, FontStyle.Bold, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero);
            tooltipOwner = Label(tooltipRoot, "Owner", "", 22, FontStyle.Italic, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero);
            tooltipBody = Label(tooltipRoot, "Body", "", 24, FontStyle.Normal, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero);
            tooltipStatus = Label(tooltipRoot, "Status", "", 24, FontStyle.Italic, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero);
            tooltipStatus.color = new Color(0.55f, 0.25f, 0.1f);
            tooltipRoot.gameObject.SetActive(false);
        }

        /// <summary>
        /// 棋子头顶的说话气泡（棋子自己说话，不进对白框）：纸色小框里一句话。位置每帧用 PlaceSpeech 跟着棋子走，用完 Destroy。
        /// </summary>
        public RectTransform ShowSpeech(string text)
        {
            var bubble = Panel((RectTransform)transform, "Speech Bubble", Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(320, 0), Paper);
            bubble.GetComponent<Image>().raycastTarget = false;
            var layout = bubble.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 8, 10);
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = bubble.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var outline = bubble.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.16f, 0.12f, 0.1f, 0.8f);
            outline.effectDistance = new Vector2(2, -2);
            Label(bubble, "Text", text, 24, FontStyle.Normal, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            // 压在字幕、提示框下面
            if (tooltipRoot != null) bubble.SetSiblingIndex(tooltipRoot.GetSiblingIndex());
            return bubble;
        }

        /// <summary>把气泡的底边中点放到 screenPosition（屏幕像素）上方一点。</summary>
        public void PlaceSpeech(RectTransform bubble, Vector2 screenPosition)
        {
            var canvasRect = (RectTransform)transform;
            float scale = canvasRect.lossyScale.x > 0f ? canvasRect.lossyScale.x : 1f;
            bubble.anchoredPosition = screenPosition / scale + new Vector2(0f, 12f);
        }

        /// <summary>规则卡的几张底图打乱顺序；没有配图时为空。</summary>
        List<Sprite> ShuffledCardSprites()
        {
            var list = new List<Sprite>();
            if (desk == null || desk.ruleCards == null) return list;
            foreach (var sprite in desk.ruleCards)
                if (sprite != null) list.Add(sprite);
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

        /// <summary>
        /// 一张规则卡。外层（返回值）只在竖排布局里占位置；里面的 "Paper" 才是看得见的卡片，飞进来的动画挪的是它。
        /// </summary>
        GameObject Card(RuleBase rule, Sprite cardSprite, Action onClick, bool usable = true)
        {
            var slot = new GameObject($"Card {rule.Id}", typeof(RectTransform), typeof(LayoutElement));
            slot.transform.SetParent(cardsRoot, false);
            slot.GetComponent<LayoutElement>().preferredHeight = 230;
            var go = new GameObject("Paper", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(slot.transform, false);
            // 自带一个子 Canvas：飘起来时排到最上层，不被别的卡压住（GraphicRaycaster 让它照样能点）
            var paperCanvas = go.AddComponent<Canvas>();
            paperCanvas.overrideSorting = true;
            go.AddComponent<GraphicRaycaster>();
            var paperRect = (RectTransform)go.transform;
            paperRect.anchorMin = Vector2.zero;
            paperRect.anchorMax = Vector2.one;
            paperRect.offsetMin = paperRect.offsetMax = Vector2.zero;
            var image = go.GetComponent<Image>();
            go.GetComponent<Button>().onClick.AddListener(() => onClick());
            var rt = (RectTransform)go.transform;
            // 卡片底图是撕下来的横线纸，左边有孔，字往右让开；类型改用类型色的字标出来
            float pad = cardSprite != null ? 52f : 18f;
            var kind = Label(rt, "Kind", KindLabel(rule.Kind), 18, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(pad, -14), new Vector2(-(pad + 18), 26));
            var title = Label(rt, "Title", rule.Title, 28, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(pad, -40), new Vector2(-(pad + 18), 40));
            // 标题太长就缩小字号，保持一行，不压到下面的描述
            title.verticalOverflow = VerticalWrapMode.Truncate;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 16;
            title.resizeTextMaxSize = 28;
            var description = Label(rt, "Description", rule.Description, 21, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(pad, -86), new Vector2(-(pad + 18), 140));
            if (cardSprite != null)
            {
                image.sprite = cardSprite;
                image.color = Color.white;
                kind.color = Color.Lerp(KindColor(rule.Kind), Color.black, 0.55f);
            }
            else image.color = KindColor(rule.Kind);
            if (!usable)
            {
                // 用不了的卡：纸变灰、字变淡，还能点（点了说明为什么用不了）
                image.color = Color.Lerp(image.color, new Color(0.45f, 0.45f, 0.45f), 0.6f);
                foreach (var text in new[] { kind, title, description })
                    text.color = new Color(text.color.r, text.color.g, text.color.b, 0.45f);
            }
            return slot;
        }

        /// <summary>
        /// 规则卡从上到下一张一张从左边飞进来（每张飞 duration 秒），每张开始飞的时候调用 onEach（放音效）。
        /// 调用前先 ShowOffers；卡片在飞进来之前是看不见的。
        /// </summary>
        public IEnumerator FlyInCards(float duration, Action onEach)
        {
            var papers = new List<RectTransform>();
            cardsFlying = true;
            foreach (var card in cards)
            {
                var paper = (RectTransform)card.transform.Find("Paper");
                papers.Add(paper);
                paper.gameObject.SetActive(false);
            }
            // 从卡片区左边外面出发：一张卡宽 + 一点余量
            float start = -(cardsRoot.rect.width + 120f);
            foreach (var paper in papers)
            {
                if (paper == null) continue;
                paper.gameObject.SetActive(true);
                onEach?.Invoke();
                for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, duration))
                {
                    if (paper == null) yield break; // 中途被收起（例如开了新局）
                    float k = 1f - Mathf.Pow(1f - t, 3f); // 先快后慢
                    paper.anchoredPosition = new Vector2(Mathf.Lerp(start, 0f, k), 0f);
                    paper.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(14f, 0f, k));
                    yield return null;
                }
                if (paper == null) yield break;
                paper.anchoredPosition = Vector2.zero;
                paper.localRotation = Quaternion.identity;
            }
            cardsFlying = false;
        }

        /// <summary>
        /// 每帧：找出鼠标停在哪张卡上（已经飘起来的那张优先，按它放大后的范围算，免得在两张之间来回跳），
        /// 那张往上飘，别的往下落。
        /// </summary>
        void UpdateCardHover()
        {
            if (cards.Count == 0 || deskCamera == null)
            {
                liftedCard = null;
                cardLift.Clear();
                return;
            }
            var mouse = Mouse.current;
            RectTransform hovered = null;
            if (mouse != null && !cardsFlying && !QuitDialogBlocking)
            {
                var point = mouse.position.ReadValue();
                // 先按桌上的位置（slot）找：鼠标在哪张卡原来的位置上就是哪张。
                // 飘起来的大卡会盖住下面几张的位置，所以 slot 优先，不然从第一张往下滑会被大卡挡住、直接跳到第三张
                foreach (var card in cards)
                {
                    if (card == null) continue;
                    if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)card.transform, point, deskCamera))
                    {
                        hovered = (RectTransform)card.transform.Find("Paper");
                        break;
                    }
                }
                // 不在任何一张卡的原位上、但还在飘起来的大卡上：保持这张飘着（鼠标在大卡上看字时不会落下去）
                if (hovered == null && liftedCard != null && RectTransformUtility.RectangleContainsScreenPoint(liftedCard, point, deskCamera))
                    hovered = liftedCard;
            }
            liftedCard = hovered;
            foreach (var card in cards)
            {
                if (card == null) continue;
                var paper = (RectTransform)card.transform.Find("Paper");
                if (paper == null) continue;
                cardLift.TryGetValue(paper, out float lift);
                float target = paper == hovered ? 1f : 0f;
                if (lift == target && lift == 0f) continue; // 平放着没动，别碰它（飞入动画还在挪它）
                lift = Mathf.MoveTowards(lift, target, Time.unscaledDeltaTime / CardLiftDuration);
                cardLift[paper] = lift;
                ApplyCardLift((RectTransform)card.transform, paper, lift);
            }
        }

        /// <summary>lift = 0 平放在桌上的原位，1 = 飘到镜头前、正对镜头、放大到屏幕高度的 CardLiftScreenHeight。</summary>
        void ApplyCardLift(RectTransform slot, RectTransform paper, float lift)
        {
            var canvas = paper.GetComponent<Canvas>();
            if (lift <= 0f)
            {
                paper.anchoredPosition = Vector2.zero;
                paper.localRotation = Quaternion.identity;
                paper.localScale = Vector3.one;
                if (canvas != null) canvas.sortingOrder = 0;
                return;
            }
            if (canvas != null) canvas.sortingOrder = 10;
            var cam = deskCamera;
            Vector3 homeCenter = slot.TransformPoint(slot.rect.center);
            // 放大多少：飘起来后卡片高度占屏幕 CardLiftScreenHeight
            float viewHeight = 2f * CardLiftDistance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float cardHeight = slot.rect.height * slot.lossyScale.y;
            float scale = cardHeight > 0f ? CardLiftScreenHeight * viewHeight / cardHeight : 1f;
            // 飘到哪：尽量留在卡片原来所在的位置上方，但整张都要在屏幕里
            var screen = cam.WorldToScreenPoint(homeCenter);
            screen.y += CardLiftRaise * cam.pixelHeight;
            float halfH = CardLiftScreenHeight * cam.pixelHeight * 0.5f;
            float halfW = halfH * (slot.rect.width / Mathf.Max(1f, slot.rect.height));
            float margin = cam.pixelHeight * 0.03f;
            screen.x = Mathf.Clamp(screen.x, halfW + margin, cam.pixelWidth - halfW - margin);
            screen.y = Mathf.Clamp(screen.y, halfH + margin, cam.pixelHeight - halfH - margin);
            var targetPosition = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, CardLiftDistance));
            float k = Mathf.SmoothStep(0f, 1f, lift);
            paper.position = Vector3.Lerp(homeCenter, targetPosition, k);
            paper.rotation = Quaternion.Slerp(slot.rotation, cam.transform.rotation, k);
            paper.localScale = Vector3.one * Mathf.Lerp(1f, scale, k);
        }

        static Color KindColor(RuleKind kind)
        {
            switch (kind)
            {
                case RuleKind.Cosmetic: return new Color(0.78f, 0.88f, 0.98f);
                case RuleKind.Buff: return new Color(0.78f, 0.95f, 0.75f);
                case RuleKind.Debuff: return new Color(0.98f, 0.8f, 0.78f);
                default: return new Color(1f, 0.82f, 0.6f);
            }
        }

        static string KindLabel(RuleKind kind)
        {
            switch (kind)
            {
                case RuleKind.Cosmetic: return "LOOKS ONLY";
                case RuleKind.Buff: return "BOOSTS YOU";
                case RuleKind.Debuff: return "HITS YOUR FRIEND";
                default: return "HITS EVERYONE";
            }
        }

        static RectTransform Rect(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        static RectTransform Panel(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size, Color color)
        {
            var rt = Rect(parent, name, anchorMin, anchorMax, pivot, position, size);
            rt.gameObject.AddComponent<Image>().color = color;
            return rt;
        }

        /// <summary>顶部对齐、横向撑满父物体（左右各留边距）的文字。</summary>
        Text Label(RectTransform parent, string name, string text, int size, FontStyle style, TextAnchor anchor,
            Vector2 position, Vector2 sizeDelta, bool stretch = false)
        {
            var rt = stretch
                ? Rect(parent, name, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), position, sizeDelta)
                : Rect(parent, name, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), position, sizeDelta);
            var label = rt.gameObject.AddComponent<Text>();
            // 手写体不做假粗体、假斜体（会糊）：粗体改用标题字体，斜体直接用正文字体
            bool title = style == FontStyle.Bold || style == FontStyle.BoldAndItalic;
            label.font = title && titleFont != null ? titleFont : font;
            if (titleFont != null && title) style = FontStyle.Normal;
            if (font != null && !title && font.name != "LegacyRuntime") style = FontStyle.Normal;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = style;
            label.alignment = anchor;
            label.color = Ink;
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        Button Button(RectTransform parent, string name, string text, Vector2 anchor, Vector2 position, Vector2 size, Action onClick)
        {
            var rt = Panel(parent, name, anchor, anchor, new Vector2(0.5f, 0.5f), position, size, new Color(0.25f, 0.2f, 0.18f));
            var button = rt.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => onClick());
            var label = Label(rt, "Text", text, 26, FontStyle.Bold, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, stretch: true);
            label.color = Color.white;
            return button;
        }
    }
}
