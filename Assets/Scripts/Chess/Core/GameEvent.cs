using System.Collections.Generic;

namespace SaturdayGame.Chess
{
    public enum GameEventType
    {
        /// <summary>棋子移动。</summary>
        Moved,
        /// <summary>
        /// 棋子被吃、被规则消灭，或掉进岩浆。Text 是原因：captured（被吃）、burned（龙火）、lava（掉进岩浆）、
        /// beam（象的光束）、thunder（雷暴）、blast（自爆）。
        /// </summary>
        Captured,
        Promoted,
        /// <summary>被吃的棋子回到棋盘。</summary>
        Revived,
        /// <summary>外观、冻结等显示状态变了，表现层刷新这枚棋子即可。</summary>
        AppearanceChanged,
        LavaAdded,
        TurnPassed,
        StageStarted,
        RulesOffered,
        RuleActivated,
        TargetRequested,
        Dialogue,
        GameOver,
        /// <summary>某一方被将军（王正被攻击）。</summary>
        Check,
        /// <summary>第三阶段：对手掀起风暴。</summary>
        Storm,
        /// <summary>第三阶段：风暴过后棋盘换成新的地形和阵型，表现层整体重建。</summary>
        BoardRebuilt,
        /// <summary>第三阶段：棋子被爆炸炸开（From → To）；To == From 表示被挡住，撞一下留在原地。</summary>
        KnockedBack,
        /// <summary>对手放了一个技能（Rule）。</summary>
        OpponentSkill,
        /// <summary>棋子被规则推开（From → To），例如被消防栓喷开、山崩滑下去。SourcePieceId 是推它的棋子（山崩为 -1）。</summary>
        Pushed,
        /// <summary>第三阶段：潮湿的棋子遇火爆炸，To 是爆炸中心。</summary>
        Exploded,
        /// <summary>第三阶段：守卫全灭，城门打开。</summary>
        GateOpened,
        /// <summary>第三阶段：王后下一回合要放技能（Rule），Squares 是会被打到的格子。</summary>
        SkillTelegraphed,
        /// <summary>第三阶段：象放出光束，From 是象的位置，To 是光束打到的最后一格。</summary>
        Beam,
        /// <summary>第三阶段：雷暴劈下来，Squares 是 4 × 4 的范围。</summary>
        Thunder,
        /// <summary>第三阶段：下雨，Squares 是变潮湿的棋子所在的格子。</summary>
        Soaked,
        /// <summary>一句不用点击就自己消失的提示（例如“卡牌存进了雷暴”）。</summary>
        Notice,
        /// <summary>蛋糕争夺：蛋糕落在 To。</summary>
        CakeDropped,
        /// <summary>蛋糕争夺：蛋糕自己从 From 挪到 To。</summary>
        CakeMoved,
        /// <summary>蛋糕争夺：PieceId 走到 To 把蛋糕吃了，Side 是抢到的一方。</summary>
        CakeTaken,
        /// <summary>蛋糕争夺：没人抢到，蛋糕从 From 跑掉了。</summary>
        CakeEscaped,
        /// <summary>蛋糕争夺：没抢到的一方的棋子往后退一格（From → To）。一方的棋子一起退。</summary>
        SteppedBack,
        /// <summary>棋子自己说话（PieceId 头顶冒气泡，Text 是内容），不进对白框、不用点击。例如蛋糕落下时两个王后喊话。</summary>
        PieceSpoke,
        /// <summary>把规则书举到镜头前给玩家看（第三阶段开始时强制看一下新规则），玩家放回去之后才继续。</summary>
        ShowRuleBook,
        /// <summary>第三阶段玩家按了 Reset：棋子重新吹散、岩浆重新随机，表现层重建地形、同步棋子。</summary>
        Stage3Reset,
    }

    /// <summary>规则卡是在什么情况下弹出的。</summary>
    public enum OfferKind
    {
        /// <summary>第 10 回合的固定选卡（必须选）。第一阶段的规则按回合自动生效，不弹卡。</summary>
        StageCard,
        /// <summary>被将军时的救急技能（可以跳过）。</summary>
        Emergency,
        /// <summary>第三阶段的技能（可以跳过）。</summary>
        Stage3,
    }

    /// <summary>
    /// 逻辑层发给表现层的事件。逻辑瞬间算完，表现层按顺序把事件演出来。
    /// </summary>
    public sealed class GameEvent
    {
        public GameEventType Type;
        public int PieceId = -1;
        /// <summary>造成效果的棋子，例如喷火的龙。</summary>
        public int SourcePieceId = -1;
        public Coord From;
        public Coord To;
        public Side Side;
        /// <summary>GameOver 时的赢家，平局为 null。</summary>
        public Side? Winner;
        public int Stage = -1;
        public OfferKind OfferKind;
        public string Speaker;
        public string Text;
        /// <summary>PieceSpoke：配的语音（Voices 里的常量），没有配音为 null。</summary>
        public string Voice;
        public RuleBase Rule;
        public IReadOnlyList<RuleBase> Rules;
        public IReadOnlyList<Coord> Squares;
        public TargetRequest Request;
        /// <summary>AppearanceChanged：这次变的是冻结外观（例如树、鸟屎），Text 是外观 ID。</summary>
        public bool Frozen;
        /// <summary>AppearanceChanged：临时变身结束、变回原来的样子（例如喷完火的龙变回马）。</summary>
        public bool Reverted;

        public static GameEvent Moved(Piece piece, Coord from, Coord to) =>
            new GameEvent { Type = GameEventType.Moved, PieceId = piece.Id, From = from, To = to, Side = piece.Side };

        public static GameEvent Captured(Piece piece, Coord at, string cause, Piece source = null) =>
            new GameEvent
            {
                Type = GameEventType.Captured, PieceId = piece.Id, To = at, Side = piece.Side, Text = cause,
                SourcePieceId = source?.Id ?? -1,
            };

        public static GameEvent Promoted(Piece piece) =>
            new GameEvent { Type = GameEventType.Promoted, PieceId = piece.Id, To = piece.Pos, Side = piece.Side };

        public static GameEvent Revived(Piece piece) =>
            new GameEvent { Type = GameEventType.Revived, PieceId = piece.Id, To = piece.Pos, Side = piece.Side };

        /// <param name="look">变成的外观 ID（表现层据此选音效）。</param>
        /// <param name="frozen">变的是冻结外观。</param>
        /// <param name="reverted">临时变身结束、变回原来的样子。</param>
        public static GameEvent AppearanceChanged(Piece piece, string look = null, bool frozen = false, bool reverted = false) =>
            new GameEvent { Type = GameEventType.AppearanceChanged, PieceId = piece.Id, To = piece.Pos, Side = piece.Side, Text = look, Frozen = frozen, Reverted = reverted };

        public static GameEvent LavaAdded(IReadOnlyList<Coord> squares) =>
            new GameEvent { Type = GameEventType.LavaAdded, Squares = squares };

        public static GameEvent TurnPassed(Side side) =>
            new GameEvent { Type = GameEventType.TurnPassed, Side = side };

        public static GameEvent StageStarted(int stage) =>
            new GameEvent { Type = GameEventType.StageStarted, Stage = stage };

        public static GameEvent RulesOffered(int stage, OfferKind kind, IReadOnlyList<RuleBase> rules) =>
            new GameEvent { Type = GameEventType.RulesOffered, Stage = stage, OfferKind = kind, Rules = rules };

        public static GameEvent RuleActivated(RuleBase rule) =>
            new GameEvent { Type = GameEventType.RuleActivated, Rule = rule, Stage = rule.Stage };

        public static GameEvent TargetRequested(TargetRequest request) =>
            new GameEvent { Type = GameEventType.TargetRequested, Request = request, Squares = request.Options, Text = request.Prompt };

        public static GameEvent Dialogue(string speaker, string text) =>
            new GameEvent { Type = GameEventType.Dialogue, Speaker = speaker, Text = text };

        public static GameEvent PieceSpoke(Piece piece, string text, string voice = null) =>
            new GameEvent { Type = GameEventType.PieceSpoke, PieceId = piece.Id, Side = piece.Side, To = piece.Pos, Text = text, Voice = voice };

        public static GameEvent GameOver(Side? winner, string text) =>
            new GameEvent { Type = GameEventType.GameOver, Winner = winner, Text = text };

        public static GameEvent Check(Side side) =>
            new GameEvent { Type = GameEventType.Check, Side = side };

        public static GameEvent Storm() => new GameEvent { Type = GameEventType.Storm };

        public static GameEvent BoardRebuilt() => new GameEvent { Type = GameEventType.BoardRebuilt };

        public static GameEvent Stage3Reset() => new GameEvent { Type = GameEventType.Stage3Reset };


        public static GameEvent KnockedBack(Piece piece, Coord from, Coord to, Piece attacker) =>
            new GameEvent
            {
                Type = GameEventType.KnockedBack, PieceId = piece.Id, From = from, To = to, Side = piece.Side,
                SourcePieceId = attacker?.Id ?? -1,
            };

        public static GameEvent Pushed(Piece piece, Coord from, Coord to, Piece source) =>
            new GameEvent
            {
                Type = GameEventType.Pushed, PieceId = piece.Id, From = from, To = to, Side = piece.Side,
                SourcePieceId = source?.Id ?? -1,
            };

        public static GameEvent Exploded(Coord at) => new GameEvent { Type = GameEventType.Exploded, To = at };

        public static GameEvent GateOpened() => new GameEvent { Type = GameEventType.GateOpened };

        public static GameEvent SkillTelegraphed(RuleBase rule, IReadOnlyList<Coord> squares) =>
            new GameEvent { Type = GameEventType.SkillTelegraphed, Rule = rule, Squares = squares };

        public static GameEvent Beam(Piece bishop, Coord from, Coord to) =>
            new GameEvent { Type = GameEventType.Beam, PieceId = bishop.Id, SourcePieceId = bishop.Id, From = from, To = to, Side = bishop.Side };

        public static GameEvent Thunder(IReadOnlyList<Coord> squares) =>
            new GameEvent { Type = GameEventType.Thunder, Squares = squares };

        public static GameEvent Soaked(IReadOnlyList<Coord> squares) =>
            new GameEvent { Type = GameEventType.Soaked, Squares = squares };

        public static GameEvent Notice(string text) => new GameEvent { Type = GameEventType.Notice, Text = text };

        public static GameEvent ShowRuleBook() => new GameEvent { Type = GameEventType.ShowRuleBook };

        public static GameEvent CakeDropped(Coord at) => new GameEvent { Type = GameEventType.CakeDropped, To = at };

        public static GameEvent CakeMoved(Coord from, Coord to) => new GameEvent { Type = GameEventType.CakeMoved, From = from, To = to };

        public static GameEvent CakeTaken(Piece piece, Coord at) =>
            new GameEvent { Type = GameEventType.CakeTaken, PieceId = piece.Id, To = at, Side = piece.Side };

        public static GameEvent CakeEscaped(Coord from) => new GameEvent { Type = GameEventType.CakeEscaped, From = from };

        public static GameEvent SteppedBack(Piece piece, Coord from, Coord to) =>
            new GameEvent { Type = GameEventType.SteppedBack, PieceId = piece.Id, From = from, To = to, Side = piece.Side };

        public static GameEvent OpponentSkill(RuleBase rule) =>
            new GameEvent { Type = GameEventType.OpponentSkill, Rule = rule, Stage = rule.Stage };

        public override string ToString() => $"{Type} piece={PieceId} {From}->{To} {Text}";
    }

    /// <summary>棋子说话（PieceSpoke）配的语音。表现层 ChessSounds 按这些 ID 找音频。</summary>
    public static class Voices
    {
        /// <summary>蛋糕落下：朋友的王后 "Hey! I want that cake!"</summary>
        public const string CakeFriendQueen = "cake_friend_queen";
        /// <summary>蛋糕落下：你的王后 "I want it too! Go grab it for me!"</summary>
        public const string CakeYourQueen = "cake_your_queen";
        /// <summary>没抢到蛋糕：国王 "You useless commander! ..."</summary>
        public const string CakeKing = "cake_king";
    }
}
