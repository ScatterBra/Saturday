using System;
using UnityEngine;

namespace SaturdayGame.Chess.View
{
    /// <summary>
    /// 棋盘小游戏的音效。挂在 Chess 物体上，ChessGameController 演出事件时调用。
    /// 全部是不分左右的 2D 声音；每个音效可以配好几个文件，随机挑一个播（不会连着两次同一个）。
    /// </summary>
    public class ChessSounds : MonoBehaviour
    {
        [Serializable]
        public class Sfx
        {
            public AudioClip[] clips = Array.Empty<AudioClip>();
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("每次随机把音高上下浮动这么多（0.05 = ±5%），听起来不机械")]
            [Range(0f, 0.3f)] public float pitchJitter;

            [NonSerialized] public int last = -1;
            /// <summary>每个音效用自己的 AudioSource，改音高不会影响正在播的别的音效。</summary>
            [NonSerialized] public AudioSource source;
        }

        [Range(0f, 1f)] public float masterVolume = 1f;
        [Tooltip("棋子落到格子上（双方走棋、吃子、复活）。不包括被喷开、被拉过来、被击飞")]
        public Sfx pieceFall = new Sfx { pitchJitter = 0.05f };
        [Tooltip("Bish-bird（主教变体）走棋落子时，代替 pieceFall 播的叫声")]
        public Sfx bishBird = new Sfx { pitchJitter = 0.05f };
        [Tooltip("棋子换外观（主教变体、车变消防栓或青蛙等）")]
        public Sfx pieceChange = new Sfx();
        [Tooltip("一枚棋子变成树（每棵树冒出来时各播一次）、树消失，以及临时变身的棋子变回原样（例如喷完火的龙变回马）")]
        public Sfx tree = new Sfx();
        [Tooltip("规则卡飞进来（每张卡各播一次）")]
        public Sfx paperPopup = new Sfx();
        [Tooltip("消防栓喷水")]
        public Sfx hydrant = new Sfx();
        [Tooltip("青蛙把棋子拉过来")]
        public Sfx frog = new Sfx();
        [Tooltip("棋子被烧掉（火龙、掉进岩浆），和溶解同时播")]
        public Sfx burn = new Sfx();
        [Tooltip("相机转到新视角（中间视角、第三阶段视角）")]
        public Sfx cameraChange = new Sfx();
        [Tooltip("第三阶段：潮湿的棋子遇火爆炸、自爆")]
        public Sfx explosion = new Sfx();
        [Tooltip("第三阶段：下雨")]
        public Sfx rain = new Sfx();
        [Tooltip("第三阶段：象的光束")]
        public Sfx beam = new Sfx();
        [Tooltip("第三阶段：雷暴大招")]
        public Sfx thunder = new Sfx();
        [Tooltip("第三阶段：天上偶尔打闪电（平行光闪一下）时的雷声，和闪电同时播")]
        public Sfx stormThunder = new Sfx { pitchJitter = 0.05f };
        [Tooltip("第三阶段：王后的冰枪飞出去（每根各播一次）")]
        public Sfx iceLance = new Sfx { pitchJitter = 0.08f };
        [Tooltip("第三阶段：冰冻到期，插在棋子上的冰枪碎掉（同时碎好几根也只播一次）")]
        public Sfx iceShatter = new Sfx { pitchJitter = 0.08f };
        [Tooltip("第三阶段：城门打开")]
        public Sfx gate = new Sfx();
        [Tooltip("规则书拿起来（点规则书，或第三阶段开始时自己举起来）")]
        public Sfx takeBook = new Sfx();
        [Tooltip("青蛙吃完一个、撑倒躺下时")]
        public Sfx frogFull = new Sfx();
        [Tooltip("蛋糕跳到别的格子、跳出棋盘跑掉时（原地蹦跳不播）")]
        public Sfx cakeHop = new Sfx { pitchJitter = 0.08f };
        [Tooltip("视角教程：每一步的提示出现时")]
        public Sfx tutorialShow = new Sfx();
        [Tooltip("视角教程：玩家照着做到一步（转视角 / 缩放 / 归位）时")]
        public Sfx tutorialStep = new Sfx();

        [Header("Voices")]
        [Tooltip("蛋糕落下：朋友的王后 \"Hey! I want that cake!\"")]
        public Sfx voiceCakeFriendQueen = new Sfx();
        [Tooltip("蛋糕落下：你的王后 \"I want it too! Go grab it for me!\"")]
        public Sfx voiceCakeYourQueen = new Sfx();
        [Tooltip("没抢到蛋糕：国王 \"You useless commander! ...\"（谁没抢到都用这条）")]
        public Sfx voiceCakeKing = new Sfx();

        /// <summary>按 Voices 里的 ID 找语音，没配的为 null。</summary>
        public Sfx Voice(string id)
        {
            switch (id)
            {
                case Voices.CakeFriendQueen: return voiceCakeFriendQueen;
                case Voices.CakeYourQueen: return voiceCakeYourQueen;
                case Voices.CakeKing: return voiceCakeKing;
                default: return null;
            }
        }

        /// <summary>播一个音效，返回这次播的音频有多长（秒，按音高换算）；没播返回 0。</summary>
        public float Play(Sfx sfx)
        {
            if (sfx == null || sfx.clips == null || sfx.clips.Length == 0) return 0f;
            if (sfx.source == null)
            {
                sfx.source = gameObject.AddComponent<AudioSource>();
                sfx.source.playOnAwake = false;
                sfx.source.spatialBlend = 0f;
            }
            int index = UnityEngine.Random.Range(0, sfx.clips.Length);
            if (sfx.clips.Length > 1 && index == sfx.last) index = (index + 1 + UnityEngine.Random.Range(0, sfx.clips.Length - 1)) % sfx.clips.Length;
            sfx.last = index;
            var clip = sfx.clips[index];
            if (clip == null) return 0f;
            // PlayOneShot 的音高跟着 AudioSource 走，所以每次播之前设一下
            sfx.source.pitch = 1f + UnityEngine.Random.Range(-sfx.pitchJitter, sfx.pitchJitter);
            sfx.source.PlayOneShot(clip, sfx.volume * masterVolume);
            return clip.length / sfx.source.pitch;
        }
    }
}
