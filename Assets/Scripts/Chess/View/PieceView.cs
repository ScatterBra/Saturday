using System.Collections.Generic;
using UnityEngine;

namespace SaturdayGame.Chess.View
{
    /// <summary>
    /// 一枚棋子的占位显示：圆柱底座（阵营颜色）+ 字母，外观（Skin）用底下的彩色圆环和小字表示，
    /// 冻结用头顶的小方块表示。PieceArt 里配了贴图的棋子类型改用朝向镜头的贴图显示，配了 3D 模型的外观（例如树）用模型显示。
    /// </summary>
    public sealed class PieceView
    {
        static readonly Color WhiteBody = new Color(0.96f, 0.93f, 0.86f);
        static readonly Color BlackBody = new Color(0.2f, 0.2f, 0.25f);
        static readonly Color WhiteInk = new Color(0.15f, 0.12f, 0.1f);
        static readonly Color BlackInk = new Color(0.95f, 0.93f, 0.88f);

        public readonly int PieceId;
        public readonly GameObject Root;

        readonly ChessViewFactory factory;
        readonly GameObject disc;
        readonly GameObject ring;
        readonly GameObject frozenMarker;
        readonly TextMesh letter;
        readonly TextMesh caption;
        /// <summary>被冰枪冻住时，平躺在棋子前面（靠玩家一侧）格子上的白色剩余回合数。</summary>
        readonly TextMesh frozenTurns;
        static readonly Color IceTint = new Color(0.45f, 0.7f, 1f);
        readonly SpriteRenderer sprite;
        readonly FaceCamera spriteFacing;
        GameObject model;
        GameObject modelSource;

        public PieceView(ChessViewFactory factory, Transform parent, Piece piece)
        {
            this.factory = factory;
            PieceId = piece.Id;
            Root = new GameObject($"Piece {piece.Id} {piece.Side} {piece.Type}");
            Root.transform.SetParent(parent, false);

            disc = factory.Primitive(PrimitiveType.Cylinder, Root.transform, new Vector3(0, 0.1f, 0), new Vector3(0.72f, 0.1f, 0.72f));
            ring = factory.Primitive(PrimitiveType.Cylinder, Root.transform, new Vector3(0, 0.02f, 0), new Vector3(0.9f, 0.02f, 0.9f));
            frozenMarker = factory.Primitive(PrimitiveType.Cube, Root.transform, new Vector3(0.28f, 0.45f, 0.28f), new Vector3(0.22f, 0.22f, 0.22f));

            letter = factory.Label(Root.transform, new Vector3(0, 0.32f, 0), 0.06f, "");
            caption = factory.Label(Root.transform, new Vector3(0, 0.3f, -0.46f), 0.036f, "", title: true);
            frozenTurns = factory.Label(Root.transform, new Vector3(0f, 0.03f, -0.34f), 0.05f, "", title: true, faceCamera: false);
            frozenTurns.color = Color.white;
            frozenTurns.gameObject.name = "Frozen Turns";
            frozenTurns.gameObject.SetActive(false);
            // 调整棋子在棋盘上的高度
            if (factory.Art != null)
            {
                sprite = factory.Billboard(Root.transform, new Vector3(0, 0.01f, -0.45f));
                spriteFacing = sprite.GetComponent<FaceCamera>();
            }

            Refresh(piece);
        }

        bool lyingDown;

        /// <param name="stage3">棋盘已经是第三阶段：配了第三阶段模型的棋子换成 3D 模型。</param>
        public void Refresh(Piece piece, bool stage3 = false)
        {
            bool white = piece.Side == Side.White;
            var art = factory.Art;
            var resolved = art != null ? art.Resolve(piece, stage3) : default;
            UpdateModel(resolved, piece);
            bool useModel = model != null;
            // 第三阶段敌方（朋友的黑棋）：模型外面套一圈浅色描边，压在暗色草地上也分得清；贴图棋子用剪影描边
            UpdateOutline(stage3 && !white && useModel);
            // 第三阶段模型没有黑方版本时压暗；其他模型（例如树）保持原色
            var wet = piece.IsWet ? factory.WetTint : Color.white;
            // 被冰枪冻住：整枚棋子变冰蓝
            bool ice = piece.IsFrozen && piece.FrozenSkin == IceLanceRule.Ice;
            if (ice) wet *= IceTint;
            if (useModel)
            {
                var tint = resolved.Standee && resolved.Tint != default ? resolved.Tint : Color.white;
                factory.TintModel(model, tint * wet);
            }
            bool useSprite = !useModel && resolved.Sprite != null;
            if (sprite != null)
            {
                sprite.enabled = useSprite;
                sprite.sprite = resolved.Sprite;
                sprite.color = resolved.Tint;
                sprite.transform.localScale = Vector3.one * art.pieceHeight;
                // 纸片棋子第三阶段也和第一阶段一样平躺在棋盘上，不跟着相机立起来
                if (spriteFacing != null) spriteFacing.alwaysFlat = resolved.Paper;
            }
            letter.gameObject.SetActive(!useSprite && !useModel);

            disc.SetActive(!useSprite && !useModel);
            factory.SetColor(disc, (white ? WhiteBody : BlackBody) * wet);

            // 贴图已经画出来的外观就不再显示占位圆环 / 冻结方块和对应的小字
            // 用贴图显示时不画圆环（俯视角下圆环会盖住贴图），改成给贴图染上外观的颜色
            string skin = resolved.ShowsSkin ? null : piece.Skin;
            // 第三阶段马喷火时会短暂变成 dragon 外观，但没有龙的图：不显示占位的橙色圆环和 dragon 字样，保持马的样子
            if (stage3 && skin == "dragon") skin = null;
            ring.SetActive(skin != null && !useSprite);
            if (skin != null && !useSprite) factory.SetColor(ring, SkinColor(skin));
            if (skin != null && useSprite && sprite != null)
                sprite.color = resolved.Tint * Color.Lerp(Color.white, SkinColor(skin), 0.6f);
            if (sprite != null && useSprite) sprite.color *= wet;
            UpdateSpriteOutline(stage3 && !white && useSprite);

            // 冻住的棋子（树、冰枪、鸟屎……）剩几回合统一写在棋子前面的地上，平贴棋盘，不悬空。
            // 冰冻不用头顶的小方块，用插着的冰枪表示；吃撑躺倒的青蛙：不要小方块，也不写回合数，倒着就够了
            bool stuffed = piece.IsFrozen && piece.FrozenSkin == FrogTongue.Stuffed;
            bool showTurns = piece.IsFrozen && !stuffed;
            frozenMarker.SetActive(piece.IsFrozen && !resolved.ShowsFrozen && !ice && !stuffed);
            frozenTurns.gameObject.SetActive(showTurns);
            if (showTurns) frozenTurns.text = piece.FrozenTurns.ToString();
            if (piece.IsFrozen) factory.SetColor(frozenMarker, SkinColor(piece.FrozenSkin));

            // 吃撑的青蛙平躺在自己那一格上；起来时扶正（只在状态变了、或模型换了时改）
            if (stuffed != lyingDown || (stuffed && model != tiltedModel))
            {
                lyingDown = stuffed;
                LieDown(stuffed);
            }
            if (spriteFacing != null && stuffed) spriteFacing.alwaysFlat = true;

            letter.text = PieceValues.Letter(piece.Type);
            letter.color = white ? WhiteInk : BlackInk;

            string text = skin ?? "";
            // 冻结外观还没有图时，头顶写外观名（回合数在地上）
            if (piece.IsFrozen && !ice && !stuffed && !resolved.ShowsFrozen)
                text = piece.FrozenSkin + (text.Length > 0 ? "\n" + text : "");
            if (piece.IsWet && !useSprite && !useModel) text = $"wet {piece.WetTurns}" + (text.Length > 0 ? "\n" + text : "");
            caption.text = text;
            caption.color = new Color(0.1f, 0.06f, 0.04f);
        }

        /// <summary>
        /// 外观要用的模型变了才重新生成。立牌模型（第三阶段的棋子）正面朝着相机；
        /// 其他模型（例如树）按棋子编号固定一个朝向，几棵树看起来不会一模一样。
        /// </summary>
        void UpdateModel(PieceArt.Resolved resolved, Piece piece)
        {
            var source = resolved.Model;
            if (source == modelSource) return;
            if (model != null) ViewUtil.Destroy(model);
            // 描边是模型的子物体，跟着模型一起删了
            outlines.Clear();
            outlinedModel = null;
            modelSource = source;
            float yaw = resolved.Standee ? factory.CameraYaw + factory.Art.stage3ModelYaw : piece.Id * 137f;
            modelYaw = yaw;
            // 立牌朝着生成时的相机：记下“朝相机的方向”，倒下时让这一面朝上
            modelFacesCameraYaw = factory.CameraYaw;
            // 例如树：每棵生成时随机歪一点，不会整整齐齐朝着同一个方向（模型换掉前保持这个角度）
            if (resolved.RandomYaw > 0f) yaw += Random.Range(-resolved.RandomYaw, resolved.RandomYaw);
            model = source != null
                ? factory.Model(source, Root.transform, factory.Art.modelHeight * resolved.ModelScale, factory.Art.modelWidth * resolved.ModelScale, yaw)
                : null;
        }

        // ---------- 黑棋描边 ----------

        /// <summary>描边物体的名字（染色、溶解按这个名字跳过它）。</summary>
        public const string OutlineName = "Piece Outline";
        /// <summary>描边颜色、粗细（世界单位），由 BoardView 从 ChessDesk 读进来。</summary>
        public static Color OutlineColor = new Color(0.9f, 0.88f, 0.82f);
        public static float OutlineWidth = 0.025f;
        /// <summary>描边外壳的深度往后推多远（世界单位），要比棋子的厚度大。</summary>
        const float OutlineDepthPush = 0.3f;
        static Material outlineMaterial;
        /// <summary>外壳网格按（原网格, 缩放, 粗细）缓存，同一种棋子只算一次。</summary>
        static readonly Dictionary<(Mesh, Vector3Int), Mesh> hullCache = new Dictionary<(Mesh, Vector3Int), Mesh>();
        readonly List<GameObject> outlines = new List<GameObject>();
        GameObject outlinedModel;

        /// <summary>
        /// 描边：模型的每块网格复制一份，顶点沿法线往外推 OutlineWidth，只画背面（Saturday/Outline Hull），
        /// 原模型挡住中间，露出来的一圈就是轮廓。同一位置的顶点法线先求平均，棱角处不会裂开。
        /// </summary>
        void UpdateOutline(bool want)
        {
            if (!want || model == null || OutlineWidth <= 0f)
            {
                foreach (var go in outlines) ViewUtil.Destroy(go);
                outlines.Clear();
                outlinedModel = null;
                return;
            }
            if (outlinedModel == model) return;
            outlinedModel = model;
            if (outlineMaterial == null)
            {
                var shader = Shader.Find("Saturday/Outline Hull");
                if (shader == null) return;
                outlineMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            outlineMaterial.color = OutlineColor;
            // 外壳的深度推到棋子后面：只在轮廓外面露出一圈，不会从正面的凹凸处戳出来变成白线
            outlineMaterial.SetFloat("_DepthPush", OutlineDepthPush);
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || filter.name == OutlineName) continue;
                // 网格要在导入设置里勾 Read/Write 才读得到顶点；没勾的模型就不描边（不报错）
                if (!filter.sharedMesh.isReadable) continue;
                var go = new GameObject(OutlineName);
                go.transform.SetParent(filter.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = Hull(filter.sharedMesh, filter.transform.lossyScale, OutlineWidth);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = outlineMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                outlines.Add(go);
            }
        }

        static Material silhouetteMaterial;
        /// <summary>贴图棋子的描边：8 份剪影，往八个方向各错开 OutlineWidth，摆在贴图后面。</summary>
        SpriteRenderer[] spriteOutlines;
        static readonly Vector2[] OutlineDirections =
        {
            new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1),
            new Vector2(0.7071f, 0.7071f), new Vector2(-0.7071f, 0.7071f), new Vector2(0.7071f, -0.7071f), new Vector2(-0.7071f, -0.7071f),
        };

        /// <summary>
        /// 贴图（不是 3D 模型）显示的敌方棋子的描边：贴图后面摆 8 份纯色剪影（Saturday/Sprite Silhouette，只取贴图的透明度），
        /// 往四周各错开一点，露出来的一圈就是轮廓。剪影是贴图的子物体，跟着贴图朝相机、平躺。
        /// </summary>
        void UpdateSpriteOutline(bool want)
        {
            if (sprite == null) return;
            want &= OutlineWidth > 0f && sprite.sprite != null;
            if (!want)
            {
                if (spriteOutlines != null)
                    foreach (var r in spriteOutlines) r.gameObject.SetActive(false);
                return;
            }
            if (silhouetteMaterial == null)
            {
                var shader = Resources.Load<Shader>("SpriteSilhouette");
                if (shader == null) return;
                silhouetteMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            if (spriteOutlines == null)
            {
                spriteOutlines = new SpriteRenderer[OutlineDirections.Length];
                for (int i = 0; i < spriteOutlines.Length; i++)
                {
                    var go = new GameObject(OutlineName);
                    go.transform.SetParent(sprite.transform, false);
                    var r = go.AddComponent<SpriteRenderer>();
                    r.sharedMaterial = silhouetteMaterial;
                    // 排在贴图前面画（order 小），贴图自己盖住中间
                    r.sortingLayerID = sprite.sortingLayerID;
                    r.sortingOrder = sprite.sortingOrder - 1;
                    spriteOutlines[i] = r;
                }
            }
            float scale = Mathf.Max(1e-4f, Mathf.Abs(sprite.transform.lossyScale.x));
            for (int i = 0; i < spriteOutlines.Length; i++)
            {
                var r = spriteOutlines[i];
                r.gameObject.SetActive(true);
                r.sprite = sprite.sprite;
                r.flipX = sprite.flipX;
                r.color = OutlineColor;
                var offset = OutlineDirections[i] * (OutlineWidth / scale);
                // 往后挪一点点，和贴图不在同一个面上
                r.transform.localPosition = new Vector3(offset.x, offset.y, 0.002f / scale);
            }
        }

        /// <summary>外壳网格：顶点沿（同位置平均过的）法线往外推，推的距离按缩放换算，放大后各处粗细一样都是 width。</summary>
        static Mesh Hull(Mesh source, Vector3 scale, float width)
        {
            var s = new Vector3(Mathf.Max(1e-4f, Mathf.Abs(scale.x)), Mathf.Max(1e-4f, Mathf.Abs(scale.y)), Mathf.Max(1e-4f, Mathf.Abs(scale.z)));
            var key = (source, new Vector3Int(Mathf.RoundToInt(s.x * 1000f / width), Mathf.RoundToInt(s.y * 1000f / width), Mathf.RoundToInt(s.z * 1000f / width)));
            if (hullCache.TryGetValue(key, out var cached) && cached != null) return cached;

            var vertices = source.vertices;
            var normals = source.normals;
            if (normals == null || normals.Length != vertices.Length)
            {
                var copy = Object.Instantiate(source);
                copy.RecalculateNormals();
                normals = copy.normals;
                Object.Destroy(copy);
            }
            // 同一位置的顶点（棱角处被拆开的）法线加起来求平均
            var sums = new Dictionary<Vector3Int, Vector3>();
            Vector3Int Key(Vector3 v) => new Vector3Int(Mathf.RoundToInt(v.x * 10000f), Mathf.RoundToInt(v.y * 10000f), Mathf.RoundToInt(v.z * 10000f));
            for (int i = 0; i < vertices.Length; i++)
            {
                var k = Key(vertices[i]);
                sums.TryGetValue(k, out var sum);
                sums[k] = sum + normals[i];
            }
            var pushed = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var n = sums[Key(vertices[i])];
                // 法线换到世界里的方向（缩放取逆），推 width，再换回模型自己的单位
                var world = new Vector3(n.x / s.x, n.y / s.y, n.z / s.z).normalized * width;
                pushed[i] = vertices[i] + new Vector3(world.x / s.x, world.y / s.y, world.z / s.z);
            }
            var triangles = new List<int>();
            for (int m = 0; m < source.subMeshCount; m++) triangles.AddRange(source.GetTriangles(m));
            var hull = new Mesh { name = source.name + " Outline", hideFlags = HideFlags.DontSave };
            if (pushed.Length > 65535) hull.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            hull.vertices = pushed;
            hull.SetTriangles(triangles, 0);
            hull.RecalculateBounds();
            hullCache[key] = hull;
            return hull;
        }

        float modelYaw, modelFacesCameraYaw;
        /// <summary>青蛙躺倒后在棋盘上歪多少度。</summary>
        const float LieTwist = 18f;
        /// <summary>现在是平躺状态的那个模型（模型换了要重新放倒）。</summary>
        GameObject tiltedModel;

        /// <summary>
        /// 把模型放倒 / 扶起：朝着相机的那一面翻到朝上（像往后倒），再挪到格子正中、贴着棋盘。
        /// 只动模型外面那层 holder，不动 Root（Root 的位置归移动动画管）。没有模型（贴图）时贴图本来就能平躺。
        /// </summary>
        void LieDown(bool down)
        {
            Root.transform.localRotation = Quaternion.identity;
            tiltedModel = null;
            if (model == null) return;
            var holder = model.transform;
            var standing = Quaternion.Euler(0f, modelYaw, 0f);
            holder.localRotation = standing;
            holder.localPosition = Vector3.zero;
            if (!down) return;

            var towardCamera = Quaternion.Euler(0f, modelFacesCameraYaw, 0f) * Vector3.back;
            // 平躺后再绕竖直方向歪一点，看起来是随手倒下的，不是摆正的
            holder.localRotation = Quaternion.AngleAxis(LieTwist, Vector3.up) * Quaternion.FromToRotation(towardCamera, Vector3.up) * standing;
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                var center = Root.transform.InverseTransformPoint(bounds.center);
                var bottom = Root.transform.InverseTransformPoint(bounds.min);
                holder.localPosition = new Vector3(-center.x, -bottom.y + 0.01f, -center.z);
            }
            tiltedModel = model;
        }

        /// <summary>做成半透明的预览（复活前看看它会出现在哪）。贴图变半透明；3D 模型的材质不透明，保持原样。</summary>
        public void MakeGhost()
        {
            if (sprite != null) sprite.color = new Color(sprite.color.r, sprite.color.g, sprite.color.b, 0.55f);
        }

        static readonly int GhostMainTexId = Shader.PropertyToID("_MainTex");
        static readonly int GhostBaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int GhostAlphaId = Shader.PropertyToID("_Alpha");

        /// <summary>
        /// 整枚棋子（贴图或模型）换成半透明的幽灵材质（模型的贴图、颜色照抄），用来演“还没发生的事”。
        /// 小字、描边直接收起来。新建的材质放进 created，由调用的一方用完删掉。
        /// </summary>
        public void MakeTranslucent(Material ghost, float alpha, List<Material> created)
        {
            foreach (var renderer in Root.GetComponentsInChildren<Renderer>())
            {
                if (renderer.GetComponent<TextMesh>() != null || renderer.name == OutlineName)
                {
                    renderer.enabled = false;
                    continue;
                }
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var originals = renderer.sharedMaterials;
                var replaced = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++)
                {
                    var material = new Material(ghost);
                    var original = originals[i];
                    if (original != null && !(renderer is SpriteRenderer))
                    {
                        var texture = original.HasProperty("_BaseMap") ? original.GetTexture("_BaseMap") : original.mainTexture;
                        if (texture != null) material.SetTexture(GhostMainTexId, texture);
                        if (original.HasProperty(GhostBaseColorId)) material.SetColor(GhostBaseColorId, original.GetColor(GhostBaseColorId));
                        else if (original.HasProperty("_Color")) material.SetColor(GhostBaseColorId, original.color);
                    }
                    material.SetFloat(GhostAlphaId, alpha);
                    replaced[i] = material;
                    created.Add(material);
                }
                renderer.sharedMaterials = replaced;
            }
        }

        /// <summary>现在用 3D 模型显示。</summary>
        public bool HasModel => model != null;

        /// <summary>
        /// 鼠标射线有没有碰到这枚棋子看得见的部分（贴图、模型或占位圆柱的包围盒），distance 是碰到的距离。
        /// 用来点中、悬停高高立着的棋子（只按格子顶面算的话，会点到立牌后面那一格）。
        /// </summary>
        public bool Raycast(Ray ray, out float distance)
        {
            distance = float.MaxValue;
            bool hit = false;
            if (model != null)
            {
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                    hit |= HitBounds(r, ray, ref distance);
            }
            else if (sprite != null && sprite.enabled) hit |= HitBounds(sprite, ray, ref distance);
            else if (disc.activeSelf) hit |= HitBounds(disc.GetComponent<Renderer>(), ray, ref distance);
            return hit;
        }

        static bool HitBounds(Renderer renderer, Ray ray, ref float distance)
        {
            if (renderer == null || !renderer.enabled) return false;
            var bounds = renderer.bounds;
            // 平躺的贴图包围盒是扁的，加一点厚度射线才碰得到
            bounds.Expand(0.02f);
            if (!bounds.IntersectRay(ray, out float d) || d >= distance) return false;
            distance = d;
            return true;
        }

        public void SetPosition(Vector3 localPosition) => Root.transform.localPosition = localPosition;

        public void Destroy() => ViewUtil.Destroy(Root);

        /// <summary>外观对应的占位颜色。</summary>
        public static Color SkinColor(string skin)
        {
            switch (skin)
            {
                case "hydrant": return new Color(0.9f, 0.15f, 0.15f);
                case "frog": return new Color(0.35f, 0.8f, 0.3f);
                case "elephant": return new Color(0.55f, 0.62f, 0.75f);
                case "bish_hop": return new Color(0.6f, 0.3f, 0.85f);
                case "fish_shop": return new Color(0.2f, 0.6f, 0.9f);
                case "bishbug": return new Color(0.4f, 0.75f, 0.2f);
                case "bishbird": return new Color(0.95f, 0.75f, 0.2f);
                case "bishblob": return new Color(0.3f, 0.9f, 0.6f);
                case "cake": return new Color(1f, 0.6f, 0.8f);
                case "dragon": return new Color(1f, 0.45f, 0.05f);
                case "tree": return new Color(0.15f, 0.55f, 0.2f);
                case IceLanceRule.Ice: return new Color(0.6f, 0.85f, 1f);
                // queen 的两个变种：美术图进来之前的占位颜色
                case ChessGame.MarieSkin: return new Color(1f, 0.72f, 0.85f);
                case ChessGame.CleopatraSkin: return new Color(0.95f, 0.8f, 0.3f);
                default: return Color.magenta;
            }
        }
    }
}
