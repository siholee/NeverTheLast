using System.Collections.Generic;
using Entities.Status;
using UnityEngine;

namespace Managers.UI.Theme
{
    /// <summary>아이콘이 그리는 대상. 무엇에 관한 상태인지를 나타낸다.</summary>
    public enum StatusGlyph
    {
        Buff,       // 분류만 아는 이로운 상태
        Debuff,     // 분류만 아는 해로운 상태
        Attack,
        Defense,
        Speed,
        Crit,
        Shield,
        Heal,
        Poison,
        Burn,
        Shock,
        Weathering,
        Bleed,
        Stun,
        Freeze,
        Airborne,
        Silence,
        Root,
        Taunt,
        Thorns,
        Mark,
        Focus,
        Guard,
        Surge,
    }

    /// <summary>아이콘 오른쪽 위에 붙는 방향 표식. 올라갔는지 내려갔는지를 알린다.</summary>
    public enum StatusArrow
    {
        None,
        Up,
        Down,
    }

    /// <summary>색 대신 받침 실루엣으로 상태 성격을 가른다.</summary>
    public enum StatusFrameKind
    {
        Beneficial,
        Harmful,
        Control,
        Neutral,
    }

    /// <summary>
    /// 버프 · 디버프 · 모디파이어 아이콘을 한 장의 흑백 아틀라스에서 읽는다.
    ///
    /// 아이콘을 한 장씩 그려 모으면 선 굵기도 여백도 제각각이 되어 결국 따로 논다.
    /// 여기서는 <b>같은 격자 · 같은 선 굵기 · 같은 여백</b>으로 전부 찍어 내고,
    /// 뜻이 겹치는 것은 그림을 나누는 대신 <b>같은 그림 + 방향 표식</b>으로 구분한다.
    /// 공격 상승과 공격 하락이 같은 검 위에 ▲ · ▼만 달라지는 식이다.
    ///
    /// 색은 넣지 않는다. 이로움은 열린 원, 해로움은 마름모, 행동 불가는 이중 마름모 받침으로
    /// 갈라 8배속에서도 색을 외우지 않고 종류를 읽게 한다.
    /// </summary>
    public static class StatusIcons
    {
        /// <summary>아이콘 한 변(px). 카드 위에서는 10~14px로 줄어드니 단순해야 한다.</summary>
        private const int Size = 40;

        /// <summary>선 굵기(px). 모든 그림이 이 값 하나를 쓴다.</summary>
        private const float Stroke = 3.4f;

        /// <summary>방향 표식이 붙을 때 본 그림을 이만큼 줄이고 왼쪽 아래로 물린다.</summary>
        private const float SubjectScale = 0.84f;

        private static readonly Dictionary<int, Sprite> Cache = new();
        private static readonly Dictionary<int, Sprite> AtlasCache = new();
        private static readonly Dictionary<int, Sprite> FrameCache = new();
        private static readonly Dictionary<string, Sprite> ExternalSprites = new();
        private static Texture2D _atlas;
        private static Sprite _allElementWeakness;

        private const int AtlasColumns = 6;
        private const int AtlasRows = 6;

        /// <summary>생성 아틀라스의 행 우선 셀 번호. enum 순서와 에셋 순서를 분리해 ID 추가에 안전하다.</summary>
        private static readonly Dictionary<StatusGlyph, int> AtlasCells = new()
        {
            [StatusGlyph.Buff] = 0,
            [StatusGlyph.Debuff] = 1,
            [StatusGlyph.Attack] = 2,
            [StatusGlyph.Defense] = 3,
            [StatusGlyph.Speed] = 4,
            [StatusGlyph.Crit] = 5,
            [StatusGlyph.Focus] = 6,
            [StatusGlyph.Shield] = 7,
            [StatusGlyph.Heal] = 8,
            [StatusGlyph.Guard] = 9,
            [StatusGlyph.Thorns] = 10,
            [StatusGlyph.Poison] = 11,
            [StatusGlyph.Burn] = 12,
            [StatusGlyph.Shock] = 13,
            [StatusGlyph.Weathering] = 14,
            [StatusGlyph.Bleed] = 15,
            [StatusGlyph.Stun] = 16,
            [StatusGlyph.Freeze] = 17,
            [StatusGlyph.Airborne] = 18,
            [StatusGlyph.Silence] = 19,
            [StatusGlyph.Root] = 20,
            [StatusGlyph.Taunt] = 21,
            [StatusGlyph.Mark] = 22,
        };

        /// <summary>
        /// 현행 상태 ID의 1차 매핑. 같은 ID를 여러 반응이 공유하는 5913은 아래 키 레지스트리가 먼저 가른다.
        /// 이름 유추는 콘텐츠 추가 때 등록을 놓친 경우에만 쓰는 마지막 안전망이다.
        /// </summary>
        private static readonly Dictionary<int, (StatusGlyph Glyph, StatusArrow Arrow)> ByStatusId = new()
        {
            [1] = (StatusGlyph.Poison, StatusArrow.None),
            [2] = (StatusGlyph.Burn, StatusArrow.None),
            [3] = (StatusGlyph.Poison, StatusArrow.None),
            [4] = (StatusGlyph.Silence, StatusArrow.None),
            [5900] = (StatusGlyph.Heal, StatusArrow.Down),
            [5910] = (StatusGlyph.Shock, StatusArrow.None),
            [5911] = (StatusGlyph.Burn, StatusArrow.None),
            [5912] = (StatusGlyph.Weathering, StatusArrow.None),
            [5913] = (StatusGlyph.Buff, StatusArrow.None),
            [5914] = (StatusGlyph.Defense, StatusArrow.Down),
            [5920] = (StatusGlyph.Freeze, StatusArrow.None),
            [5921] = (StatusGlyph.Airborne, StatusArrow.None),
            [5922] = (StatusGlyph.Stun, StatusArrow.None),
            [5923] = (StatusGlyph.Root, StatusArrow.None),
            [5930] = (StatusGlyph.Bleed, StatusArrow.None),
            [5940] = (StatusGlyph.Taunt, StatusArrow.None),
            [5941] = (StatusGlyph.Guard, StatusArrow.Up),
            [7001] = (StatusGlyph.Attack, StatusArrow.Up),
            [7002] = (StatusGlyph.Focus, StatusArrow.Up),
        };

        /// <summary>공유 ID와 시전자별 키를 실제 의미로 분기하는 키 레지스트리.</summary>
        private static readonly Dictionary<string, (StatusGlyph Glyph, StatusArrow Arrow)> ByKey = new()
        {
            ["healing_reduction"] = (StatusGlyph.Heal, StatusArrow.Down),
            ["burn"] = (StatusGlyph.Burn, StatusArrow.None),
            ["reaction_weathering"] = (StatusGlyph.Weathering, StatusArrow.None),
            ["reaction_Forge"] = (StatusGlyph.Speed, StatusArrow.Up),
            ["reaction_Essence"] = (StatusGlyph.Attack, StatusArrow.Up),
            ["reaction_Bloom"] = (StatusGlyph.Defense, StatusArrow.Up),
            ["reaction_Growth"] = (StatusGlyph.Defense, StatusArrow.Up),
            ["reaction_Charge"] = (StatusGlyph.Attack, StatusArrow.Up),
            ["reaction_Activation"] = (StatusGlyph.Defense, StatusArrow.Down),
            ["vayu_erosion"] = (StatusGlyph.Defense, StatusArrow.Down),
            ["reaction_Superconduct"] = (StatusGlyph.Defense, StatusArrow.Down),
            ["reaction_Slow"] = (StatusGlyph.Speed, StatusArrow.Down),
            ["cc_frozen"] = (StatusGlyph.Freeze, StatusArrow.None),
            ["cc_airborne"] = (StatusGlyph.Airborne, StatusArrow.None),
            ["cc_stun"] = (StatusGlyph.Stun, StatusArrow.None),
            ["cc_bind"] = (StatusGlyph.Root, StatusArrow.None),
            ["bleed"] = (StatusGlyph.Bleed, StatusArrow.None),
            ["taunt"] = (StatusGlyph.Taunt, StatusArrow.None),
            ["friendly_reaction_guard"] = (StatusGlyph.Guard, StatusArrow.Up),
            ["sei_song_buff"] = (StatusGlyph.Attack, StatusArrow.Up),
            ["sei_song_marker"] = (StatusGlyph.Focus, StatusArrow.Up),
            ["yama_death_verdict"] = (StatusGlyph.Mark, StatusArrow.None),
        };

        /// <summary>
        /// 상태 이름 → 아이콘. 이름이 같으면 효과 구성도 같으므로 한 번만 판정한다.
        /// 상태 아이콘은 매 프레임 다시 그려지는 자리에서 불리기 때문에,
        /// 문자열 검사와 효과 훅 탐침을 그때마다 돌리면 안 된다.
        /// </summary>
        private static readonly Dictionary<string, (StatusGlyph Glyph, StatusArrow Arrow)> Resolved = new();

        // ── 바깥에서 쓰는 입구 ───────────────────────────────────────

        /// <summary>
        /// 상태 본체 글리프를 얻는다. 방향 화살표는 카드에서 별도 레이어로 얹어 본체 크기를 줄이지 않는다.
        /// 원소와 같은 미니멀 고딕 세트를 사용한다. 과거 생성 아틀라스는 호환 자료로만 보존한다.
        /// </summary>
        public static Sprite Get(StatusGlyph glyph, StatusArrow arrow = StatusArrow.None)
        {
            // 방향은 Arrow()의 독립 레이어다. 본체에 합성하면 카드에서 화살표가 두 번 그려진다.
            return glyph == StatusGlyph.Surge ? Procedural(glyph, StatusArrow.None) : ModernCombatIcons.Status(glyph);
        }

        private static Sprite Procedural(StatusGlyph glyph, StatusArrow arrow)
        {
            int key = (int)glyph * 4 + (int)arrow;
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var painter = new Painter();
            if (arrow != StatusArrow.None) painter.PushSubjectTransform();
            Draw(painter, glyph);
            if (arrow != StatusArrow.None)
            {
                painter.PopSubjectTransform();
                DrawArrow(painter, arrow);
            }

            Sprite sprite = painter.ToSprite($"icon_{glyph}_{arrow}");
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>우상단 방향 표식. None이면 null이라 호출부가 레이어를 숨길 수 있다.</summary>
        public static Sprite Arrow(StatusArrow arrow) => ModernCombatIcons.Arrow(arrow);

        /// <summary>중첩 수용 탭형 숫자. 9를 넘는 값은 9로 압축한다.</summary>
        public static Sprite StackDigit(int value)
        {
            value = Mathf.Clamp(value, 0, 9);
            return UIShapes.Digit(value, Color.white);
        }

        // Card 전용 5×7 숫자. Stage·상단 바의 기존 스프라이트/크기는 보존한다.
        public static Sprite PixelStackDigit(int value, bool uncapped = false)
        {
            value = uncapped ? Mathf.Max(0, value) : Mathf.Clamp(value, 0, 99);
            string key = "pixel_digit_" + value;
            if (ExternalSprites.TryGetValue(key, out var cached) && cached != null) return cached;
            string[] glyphs = {
                "01110/10001/10011/10101/11001/10001/01110", "00100/01100/00100/00100/00100/00100/01110",
                "01110/10001/00001/00010/00100/01000/11111", "11110/00001/00001/01110/00001/00001/11110",
                "00010/00110/01010/10010/11111/00010/00010", "11111/10000/10000/11110/00001/00001/11110",
                "01110/10000/10000/11110/10001/10001/01110", "11111/00001/00010/00100/01000/01000/01000",
                "01110/10001/10001/01110/10001/10001/01110", "01110/10001/10001/01111/00001/00001/01110" };
            string digits = value.ToString();
            int width = digits.Length * 6 - 1;
            var texture = new Texture2D(width,7,TextureFormat.RGBA32,false) { filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp, hideFlags=HideFlags.HideAndDontSave };
            var pixels = new Color[width*7];
            for(int i=0;i<digits.Length;i++)
            {
                var rows = glyphs[digits[i]-'0'].Split('/');
                for(int y=0;y<7;y++) for(int x=0;x<5;x++)
                    if(rows[y][x]=='1') pixels[(6-y)*width+i*6+x]=Color.white;
            }
            texture.SetPixels(pixels); texture.Apply();
            var sprite = Sprite.Create(texture,new Rect(0,0,width,7),new Vector2(.5f,.5f),100f,0,SpriteMeshType.FullRect);
            ExternalSprites[key]=sprite;
            return sprite;
        }

        public static Sprite OdysseyLifeGlyph
        {
            get
            {
                const string key = "odyssey_life_pixel";
                if (ExternalSprites.TryGetValue(key, out var cached) && cached != null) return cached;
                const int size = 14;
                var texture = new Texture2D(size,size,TextureFormat.RGBA32,false) { filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp, hideFlags=HideFlags.HideAndDontSave };
                var pixels = new Color[size*size];
                for(int y=1;y<13;y++) for(int x=1;x<13;x++)
                    if(x is 6 or 7 || y is 6 or 7) pixels[y*size+x]=Color.white;
                texture.SetPixels(pixels); texture.Apply();
                return ExternalSprites[key]=Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),100f,0,SpriteMeshType.FullRect);
            }
        }

        /// <summary>소형 LOD 넘침 표식.</summary>
        public static Sprite Overflow => ModernCombatIcons.Overflow;

        /// <summary>분류 색을 없앤 상태 받침. 검은 면과 흰 림이 같은 실루엣을 공유한다.</summary>
        public static Sprite Frame(UnitStatus status, bool rim)
        {
            StatusFrameKind kind = FrameKind(status);
            int key = 10000 + (int)kind * 2 + (rim ? 1 : 0);
            if (FrameCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var painter = new Painter();
            switch (kind)
            {
                case StatusFrameKind.Harmful:
                    DrawDiamond(painter, rim, false);
                    break;
                case StatusFrameKind.Control:
                    DrawDiamond(painter, rim, true);
                    break;
                default:
                    if (rim) painter.Ring(0.50f, 0.50f, 0.43f);
                    else painter.Disc(0.50f, 0.50f, 0.47f);
                    break;
            }

            Sprite sprite = painter.ToSprite($"status_frame_{kind}_{(rim ? "rim" : "fill")}");
            FrameCache[key] = sprite;
            return sprite;
        }

        public static int DisplayCount(UnitStatus status)
            => status != null && status.DisplayStackCount >= 0 ? status.DisplayStackCount : Codes.Restored.OdysseyEnemyTrait.DisplayCount(status);

        public static StatusFrameKind FrameKind(UnitStatus status)
        {
            if (status == null) return StatusFrameKind.Neutral;
            if (IsControl(Resolve(status).Glyph)) return StatusFrameKind.Control;
            if (status.IsBeneficial || status.Category == BaseClasses.BaseEnums.StatusCategory.Positive)
                return StatusFrameKind.Beneficial;
            return status.Category == BaseClasses.BaseEnums.StatusCategory.Negative
                ? StatusFrameKind.Harmful
                : StatusFrameKind.Neutral;
        }

        private static void DrawDiamond(Painter painter, bool rim, bool doubleRim)
        {
            if (!rim)
            {
                painter.Triangle(0.50f, 0.98f, 0.98f, 0.50f, 0.50f, 0.02f);
                painter.Triangle(0.50f, 0.98f, 0.50f, 0.02f, 0.02f, 0.50f);
                return;
            }

            painter.Poly(true, 0.50f, 0.96f, 0.96f, 0.50f, 0.50f, 0.04f, 0.04f, 0.50f);
            if (doubleRim)
                painter.Poly(true, 0.50f, 0.78f, 0.78f, 0.50f, 0.50f, 0.22f, 0.22f, 0.50f);
        }

        private static Sprite AtlasSprite(int cell)
        {
            if (AtlasCache.TryGetValue(cell, out Sprite cached) && cached != null) return cached;
            _atlas ??= Resources.Load<Texture2D>("UI/CardHud/status_glyph_atlas");
            if (_atlas == null || _atlas.width < AtlasColumns || _atlas.height < AtlasRows) return null;

            int width = _atlas.width / AtlasColumns;
            int height = _atlas.height / AtlasRows;
            int column = cell % AtlasColumns;
            int row = cell / AtlasColumns;
            var rect = new Rect(column * width, _atlas.height - (row + 1) * height, width, height);
            Sprite sprite = Sprite.Create(_atlas, rect, new Vector2(0.5f, 0.5f), Mathf.Max(width, height),
                0, SpriteMeshType.FullRect);
            sprite.name = $"StatusAtlas_{cell}";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            AtlasCache[cell] = sprite;
            return sprite;
        }

        /// <summary>상태 하나에 맞는 아이콘.</summary>
        /// <summary>원소 부착은 고유 원소와 별개다. 전장과 고정 HUD에서 같은 모양을 사용한다.</summary>
        public static Sprite Element(BaseClasses.BaseEnums.UnitElement element) => ModernCombatIcons.Element(element);

        public static Sprite For(UnitStatus status)
        {
            if (status?.Key == Codes.Restored.OdysseyEnemyTrait.HeadsKey) return Get(StatusGlyph.Mark);
            if (status?.Key == Codes.Restored.OdysseyEnemyTrait.LivesKey) return OdysseyLifeGlyph;
            if (status?.Key == "restored_charge") return Get(StatusGlyph.Focus);
            if (status?.Key == "vayu_gale_all") return ModernCombatIcons.AllElements;
            // 공용 상태 ID보다 원소 키를 먼저 읽어 같은 바유 상태의 원소를 구분한다.
            if (status != null && (status.Key?.StartsWith("vayu_vuln_") == true || status.Key?.StartsWith("vayu_gale_vuln_") == true)
                && status.Key.EndsWith("Geo"))
                return ModernCombatIcons.Element(BaseClasses.BaseEnums.UnitElement.Geo);
            // 과거 래스터 아이콘 경로보다 의미 레지스트리를 사용해 전투 HUD/상세/알림을 통일한다.
            (StatusGlyph glyph, StatusArrow arrow) = Resolve(status);
            return Get(glyph, arrow);
        }

        /// <summary>단일 전원소 취약 상태의 일곱색 고리. 전체 표시는 한 아이콘만 차지한다.</summary>
        private static Sprite AllElementWeakness()
        {
            if (_allElementWeakness != null) return _allElementWeakness;
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color[] colors = { new(0.94f,0.72f,0.58f), new(0.55f,0.82f,0.87f), new(0.68f,0.84f,0.58f),
                new(0.76f,0.65f,0.88f), new(0.72f,0.89f,0.94f), new(0.90f,0.79f,0.55f), new(0.62f,0.85f,0.77f) };
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
            {
                float dx = x - 19.5f, dy = y - 19.5f;
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                if (radius < 11f || radius > 17f) continue;
                float angle = (Mathf.Atan2(dy, dx) + Mathf.PI) / (2f * Mathf.PI);
                pixels[y * Size + x] = colors[Mathf.Min(6, (int)(angle * 7f))];
            }
            texture.SetPixels(pixels); texture.Apply();
            _allElementWeakness = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f,0.5f), 100f);
            return _allElementWeakness;
        }

        private static Sprite ExternalSprite(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (ExternalSprites.TryGetValue(path, out Sprite cached)) return cached;

            Sprite sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
            {
                Texture2D texture = Resources.Load<Texture2D>(path);
                if (texture != null)
                {
                    sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f), Mathf.Max(texture.width, texture.height));
                    sprite.name = "StatusIcon_" + texture.name;
                    sprite.hideFlags = HideFlags.HideAndDontSave;
                }
            }

            ExternalSprites[path] = sprite;
            return sprite;
        }

        /// <summary>
        /// 상태를 보고 어떤 그림을 쓸지 고른다.
        ///
        /// 현행 상태는 ID/키 레지스트리로 고정하고, 새 상태가 아직 등록되지 않았을 때만
        /// <b>효과 클래스 이름과 상태 이름</b>에서 유추한다. 유추도 못 하면 마지막에 분류만 보고
        /// 이로움/해로움 기본 글리프로 떨어진다.
        /// </summary>
        public static (StatusGlyph Glyph, StatusArrow Arrow) Resolve(UnitStatus status)
        {
            if (status?.Key == Codes.Restored.OdysseyEnemyTrait.HeadsKey) return (StatusGlyph.Mark, StatusArrow.None);
            if (status?.Key == Codes.Restored.OdysseyEnemyTrait.LivesKey) return (StatusGlyph.Heal, StatusArrow.None);
            if (status == null) return (StatusGlyph.Buff, StatusArrow.None);

            string cacheKey = $"{status.StatusId}|{status.Key}|{status.StatusName}|{status.Category}";
            if (Resolved.TryGetValue(cacheKey, out (StatusGlyph, StatusArrow) hit)) return hit;

            (StatusGlyph, StatusArrow) result = ResolveUncached(status);
            Resolved[cacheKey] = result;
            return result;
        }

        private static (StatusGlyph Glyph, StatusArrow Arrow) ResolveUncached(UnitStatus status)
        {
            // 특성 오라는 버프 이벤트를 피하려 Neutral로 등록될 수 있다. UI에서 디버프로 오인하지 않는다.
            bool good = status.IsBeneficial || status.Category == BaseClasses.BaseEnums.StatusCategory.Positive ||
                (status.Category == BaseClasses.BaseEnums.StatusCategory.Neutral && !status.CountsAsDebuff);
            StatusArrow arrow = good ? StatusArrow.Up : StatusArrow.Down;

            string name = status.StatusName ?? "";
            if (name == "타키온") return (StatusGlyph.Speed, StatusArrow.None);
            string effects = EffectTypeNames(status);

            if (!string.IsNullOrEmpty(status.Key))
            {
                if (ByKey.TryGetValue(status.Key, out (StatusGlyph, StatusArrow) keyed)) return keyed;
                if (status.Key == "vayu_gale_all") return (StatusGlyph.Focus, StatusArrow.Down);
                if (status.Key == "agni_raise_stakes") return (StatusGlyph.Attack, StatusArrow.Up);
                if (status.Key == "surya_wanted") return (StatusGlyph.Mark, StatusArrow.Down);
                if (status.Key == "vayu_erosion") return (StatusGlyph.Defense, StatusArrow.Down);
                if (status.Key.StartsWith("vayu_vuln_") || status.Key.StartsWith("vayu_gale_vuln_"))
                {
                    string element = status.Key.Substring(status.Key.LastIndexOf('_') + 1);
                    return (element switch
                    {
                        "Pyro" => StatusGlyph.Burn,
                        "Hydro" => StatusGlyph.Bleed,
                        "Dendro" => StatusGlyph.Thorns,
                        "Electro" => StatusGlyph.Crit,
                        "Cryo" => StatusGlyph.Freeze,
                        "Geo" => StatusGlyph.Defense,
                        "Anemo" => StatusGlyph.Speed,
                        _ => StatusGlyph.Debuff,
                    }, StatusArrow.Down);
                }
                if (status.Key.StartsWith("reaction_shock_")) return (StatusGlyph.Shock, StatusArrow.None);
            }
            if (ByStatusId.TryGetValue(status.StatusId, out (StatusGlyph, StatusArrow) identified)) return identified;

            // ── 이름으로 바로 잡히는 것들 ──
            if (Has(name, "맹독", "중독", "독")) return (StatusGlyph.Poison, StatusArrow.None);
            if (Has(name, "화상", "발화", "연소")) return (StatusGlyph.Burn, StatusArrow.None);
            if (Has(name, "감전")) return (StatusGlyph.Shock, StatusArrow.None);
            if (Has(name, "풍화")) return (StatusGlyph.Weathering, StatusArrow.None);
            if (Has(name, "출혈", "열상")) return (StatusGlyph.Bleed, StatusArrow.None);
            if (Has(name, "빙결", "동결")) return (StatusGlyph.Freeze, StatusArrow.None);
            if (Has(name, "에어본", "공중")) return (StatusGlyph.Airborne, StatusArrow.None);
            if (Has(name, "기절", "스턴", "혼절")) return (StatusGlyph.Stun, StatusArrow.None);
            if (Has(name, "속박", "구속", "결박")) return (StatusGlyph.Root, StatusArrow.None);
            if (Has(name, "침묵", "행동불가")) return (StatusGlyph.Silence, StatusArrow.None);
            if (Has(name, "도발")) return (StatusGlyph.Taunt, StatusArrow.None);
            if (Has(name, "가시")) return (StatusGlyph.Thorns, StatusArrow.None);
            if (Has(name, "치유")) return (StatusGlyph.Heal, arrow);
            if (Has(name, "방어막", "보호막")) return (StatusGlyph.Shield, StatusArrow.None);

            // ── 효과 클래스 이름으로 잡히는 것들 ──
            if (Has(effects, "DamageOverTime")) return (StatusGlyph.Poison, StatusArrow.None);
            if (Has(effects, "HealingReduction")) return (StatusGlyph.Heal, StatusArrow.Down);
            if (Has(effects, "Taunt")) return (StatusGlyph.Taunt, StatusArrow.None);
            if (Has(effects, "Thorn")) return (StatusGlyph.Thorns, StatusArrow.None);
            if (Has(effects, "DisableNormalAttack", "ActionLock")) return (StatusGlyph.Silence, StatusArrow.None);
            if (Has(effects, "Shield")) return (StatusGlyph.Shield, StatusArrow.None);
            if (Has(effects, "CritChance", "CritMultiplier")) return (StatusGlyph.Crit, arrow);
            if (Has(effects, "CodeAcceleration", "ActionSpeed", "Speed")) return (StatusGlyph.Speed, arrow);
            if (Has(effects, "ReceivingDamage", "Armor", "Defense", "Bastion", "IronWall", "Bulwark"))
            {
                return (StatusGlyph.Defense, arrow);
            }

            if (Has(effects, "Attack", "Damage")) return (StatusGlyph.Attack, arrow);
            if (Has(effects, "Marker")) return (StatusGlyph.Mark, StatusArrow.None);

            // 이름으로도 클래스로도 못 잡았으면 효과가 실제로 무엇을 건드리는지 물어본다.
            if (Probe(status, arrow, out (StatusGlyph, StatusArrow) probed)) return probed;

            return (good ? StatusGlyph.Buff : StatusGlyph.Debuff, StatusArrow.None);
        }

        /// <summary>
        /// 효과의 스탯 질의 훅을 실제로 불러 보고, 값이 바뀌는 축으로 그림을 고른다.
        ///
        /// 이름 규칙은 새 상태가 생길 때마다 빠뜨리게 되지만 이 탐침은 빠뜨릴 수가 없다.
        /// <b>Unit 하나만 받는 훅</b>만 부른다 — DamageContext를 받는 훅은 문맥 없이 부르면
        /// 구현 쪽에서 터질 수 있다. 훅은 전부 스탯 계산에서 매 프레임 불리는 순수 조회다.
        /// </summary>
        private static bool Probe(UnitStatus status, StatusArrow arrow,
            out (StatusGlyph Glyph, StatusArrow Arrow) result)
        {
            result = default;

            Entities.Unit owner = status.Owner;
            if (owner == null || status.Effects == null) return false;


            foreach (UnitStatus.EffectInstance instance in status.Effects)
            {
                Effects.Base.BaseEffect effect = instance?.EffectObject;
                if (effect == null) continue;

                if (effect.IsDamageOverTime) return Take(out result, StatusGlyph.Poison, StatusArrow.None);
                if (effect.BlocksNormalAttack(owner)) return Take(out result, StatusGlyph.Silence, StatusArrow.None);
                if (effect.TargetPriorityAdditiveModifier(owner) > 0) return Take(out result, StatusGlyph.Taunt, StatusArrow.None);
                if (!Mathf.Approximately(effect.ShieldReceivedMultiplierModifier(owner), 1f))
                {
                    return Take(out result, StatusGlyph.Shield, StatusArrow.None);
                }

                float healing = effect.HealingReceivedMultiplierModifier(owner);
                if (!Mathf.Approximately(healing, 1f))
                {
                    return Take(out result, StatusGlyph.Heal, healing > 1f ? StatusArrow.Up : StatusArrow.Down);
                }

                if (!Mathf.Approximately(effect.ManaRecoveryMultiplierModifier(owner), 1f))
                {
                    return Take(out result, StatusGlyph.Speed, arrow);
                }

                float taken = effect.ReceivingDamageModifier(owner, null);
                if (!Mathf.Approximately(taken, 1f))
                {
                    // 받는 피해가 줄면 방어가 오른 것이다. 화살표 방향이 뒤집힌다.
                    return Take(out result, StatusGlyph.Defense, taken < 1f ? StatusArrow.Up : StatusArrow.Down);
                }

                for (int i = 0; i < Entities.UnitStats.StatCount; i++)
                {
                    var stat = (BaseClasses.BaseEnums.StatType)i;
                    float flat = effect.StatFlatModifier(owner, stat);
                    float percent = effect.StatPercentModifier(owner, stat);
                    if (Mathf.Approximately(flat, 0f) && Mathf.Approximately(percent, 0f)) continue;
                    StatusArrow direction = flat + percent > 0f ? StatusArrow.Up : StatusArrow.Down;
                    return Take(out result, GlyphForStat(stat), direction);
                }
            }
            return false;


        }

        /// <summary>탐침에서 맞는 축을 찾았을 때 결과를 담아 true를 돌려주는 자잘한 도우미.</summary>
        private static bool Take(out (StatusGlyph Glyph, StatusArrow Arrow) result,
            StatusGlyph glyph, StatusArrow arrow)
        {
            result = (glyph, arrow);
            return true;
        }

        /// <summary>스탯이 오르내릴 때 그 스탯이 하는 일에 맞는 그림.</summary>
        private static StatusGlyph GlyphForStat(BaseClasses.BaseEnums.StatType stat) => stat switch
        {
            BaseClasses.BaseEnums.StatType.Attack => StatusGlyph.Attack,
            BaseClasses.BaseEnums.StatType.SpecialAttack => StatusGlyph.Attack,
            BaseClasses.BaseEnums.StatType.Speed => StatusGlyph.Speed,
            BaseClasses.BaseEnums.StatType.Defense => StatusGlyph.Defense,
            BaseClasses.BaseEnums.StatType.SpecialDefense => StatusGlyph.Defense,
            BaseClasses.BaseEnums.StatType.MaxHp => StatusGlyph.Defense,
            BaseClasses.BaseEnums.StatType.CritRate => StatusGlyph.Crit,
            BaseClasses.BaseEnums.StatType.CritDamage => StatusGlyph.Crit,
            _ => StatusGlyph.Buff,
        };
        /// <summary>상태 아이콘은 의미와 관계없이 웜 화이트 한 색만 쓴다.</summary>
        public static int SortPriority(UnitStatus status) => FrameKind(status) switch
        {
            StatusFrameKind.Control => 0,
            StatusFrameKind.Harmful => 1,
            StatusFrameKind.Neutral => 2,
            _ => 3,
        };

        public static bool OdysseyCharge(UnitStatus status) => status?.Key == "restored_charge" &&
            (status.Caster?.ID == 11145 || status.Caster?.ID == 12071);

        public static readonly Color ChargeWarning = new(1f, .28f, .08f, 1f);

        public static Color Tint(UnitStatus status)
        {
            if (status?.Key == "restored_charge" && (status.Caster?.ID == 11145 || status.Caster?.ID == 12071))
                return new Color(1f, .28f, .08f, 1f);
            // 카드의 스모크 받침은 진영과 상태 종류가 달라도 같으므로 색이 아니라
            // 받침 실루엣과 화살표로 분류하고, 글리프는 냉백색 한 톤을 유지한다.
            return new Color(0.969f, 0.984f, 1f, 1f);
        }

        /// <summary>행동을 묶는 상태인가. 색 분류가 여기서 갈린다.</summary>
        public static bool IsControl(StatusGlyph glyph) => glyph is StatusGlyph.Stun
            or StatusGlyph.Freeze
            or StatusGlyph.Airborne
            or StatusGlyph.Silence
            or StatusGlyph.Root
            or StatusGlyph.Taunt;

        private static string EffectTypeNames(UnitStatus status)
        {
            if (status.Effects == null || status.Effects.Count == 0) return "";

            var builder = new System.Text.StringBuilder();
            foreach (UnitStatus.EffectInstance instance in status.Effects)
            {
                if (instance?.EffectObject == null) continue;
                builder.Append(instance.EffectObject.GetType().Name).Append(' ');
            }

            return builder.ToString();
        }

        private static bool Has(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack)) return false;

            foreach (string needle in needles)
            {
                if (haystack.Contains(needle)) return true;
            }

            return false;
        }

        // ── 그림 ─────────────────────────────────────────────────────

        private static void Draw(Painter p, StatusGlyph glyph)
        {
            switch (glyph)
            {
                case StatusGlyph.Surge:
                    p.Poly(false, .12f,.62f, .30f,.76f, .50f,.62f, .70f,.76f, .88f,.62f);
                    p.Poly(false, .12f,.30f, .30f,.44f, .50f,.30f, .70f,.44f, .88f,.30f);
                    break;
                case StatusGlyph.Buff:
                    p.Triangle(0.50f, 0.88f, 0.14f, 0.24f, 0.86f, 0.24f);
                    break;

                case StatusGlyph.Debuff:
                    p.Triangle(0.50f, 0.12f, 0.14f, 0.76f, 0.86f, 0.76f);
                    break;

                case StatusGlyph.Attack:
                    // 칼날 + 코등이 + 자루 끝.
                    p.Line(0.30f, 0.22f, 0.82f, 0.80f);
                    p.Line(0.22f, 0.46f, 0.44f, 0.24f);
                    p.Disc(0.24f, 0.20f, 0.07f);
                    break;

                case StatusGlyph.Defense:
                case StatusGlyph.Shield:
                    // 위는 평평하고 아래는 한 점으로 모이는 방패. 육각형처럼 보이지 않도록
                    // 윗변을 길게 두고 아래 삼각을 깊게 판다.
                    p.Poly(true, 0.16f, 0.90f, 0.84f, 0.90f, 0.84f, 0.52f,
                        0.50f, 0.10f, 0.16f, 0.52f);
                    break;

                case StatusGlyph.Speed:
                    p.Poly(false, 0.22f, 0.20f, 0.50f, 0.50f, 0.22f, 0.80f);
                    p.Poly(false, 0.52f, 0.20f, 0.80f, 0.50f, 0.52f, 0.80f);
                    break;

                case StatusGlyph.Crit:
                    // 네 갈래 반짝임. 가운데가 두툼해 작게 줄여도 뭉치지 않는다.
                    p.Triangle(0.50f, 0.96f, 0.41f, 0.50f, 0.59f, 0.50f);
                    p.Triangle(0.50f, 0.04f, 0.41f, 0.50f, 0.59f, 0.50f);
                    p.Triangle(0.96f, 0.50f, 0.50f, 0.41f, 0.50f, 0.59f);
                    p.Triangle(0.04f, 0.50f, 0.50f, 0.41f, 0.50f, 0.59f);
                    break;

                case StatusGlyph.Heal:
                    p.Line(0.50f, 0.16f, 0.50f, 0.84f);
                    p.Line(0.16f, 0.50f, 0.84f, 0.50f);
                    break;

                case StatusGlyph.Poison:
                    Droplet(p);
                    p.Disc(0.50f, 0.34f, 0.10f);
                    break;

                case StatusGlyph.Bleed:
                    Droplet(p);
                    break;

                case StatusGlyph.Burn:
                    // 좌우대칭으로 그리면 마름모로 읽힌다. 왼쪽 허리를 안으로 꺾어
                    // 불꽃 특유의 S자를 만든다.
                    p.Poly(true, 0.50f, 0.97f, 0.30f, 0.64f, 0.43f, 0.47f,
                        0.26f, 0.24f, 0.50f, 0.05f, 0.76f, 0.27f, 0.73f, 0.60f);
                    break;

                case StatusGlyph.Shock:
                    p.Poly(false, 0.66f, 0.95f, 0.27f, 0.49f, 0.51f, 0.49f,
                        0.34f, 0.05f, 0.78f, 0.60f, 0.54f, 0.60f);
                    break;

                case StatusGlyph.Weathering:
                    p.Arc(0.36f, 0.68f, 0.34f, 205f, 350f);
                    p.Arc(0.58f, 0.48f, 0.27f, 205f, 350f);
                    p.Arc(0.72f, 0.29f, 0.18f, 205f, 350f);
                    break;

                case StatusGlyph.Stun:
                    Spiral(p);
                    break;

                case StatusGlyph.Freeze:
                    // 눈 결정. 세 축이 가운데에서 만난다.
                    p.Line(0.50f, 0.08f, 0.50f, 0.92f);
                    p.Line(0.14f, 0.29f, 0.86f, 0.71f);
                    p.Line(0.14f, 0.71f, 0.86f, 0.29f);
                    break;

                case StatusGlyph.Airborne:
                    p.Poly(false, 0.20f, 0.52f, 0.50f, 0.86f, 0.80f, 0.52f);
                    p.Line(0.24f, 0.20f, 0.76f, 0.20f);
                    break;

                case StatusGlyph.Silence:
                    p.Ring(0.50f, 0.50f, 0.34f);
                    p.Line(0.26f, 0.74f, 0.74f, 0.26f);
                    break;

                case StatusGlyph.Root:
                    // 가로로 나란히 두면 무한대(∞), 세로로 세우면 숫자 8로 읽힌다.
                    // 비스듬히 겹쳐 놓아야 고리 두 개가 맞물린 사슬로 보인다.
                    p.Ring(0.38f, 0.64f, 0.21f);
                    p.Ring(0.62f, 0.36f, 0.21f);
                    break;

                case StatusGlyph.Taunt:
                    p.Ring(0.50f, 0.50f, 0.28f);
                    p.Line(0.50f, 0.82f, 0.50f, 0.96f);
                    p.Line(0.50f, 0.04f, 0.50f, 0.18f);
                    p.Line(0.82f, 0.50f, 0.96f, 0.50f);
                    p.Line(0.04f, 0.50f, 0.18f, 0.50f);
                    break;

                case StatusGlyph.Thorns:
                    p.Ring(0.50f, 0.50f, 0.20f);
                    for (int i = 0; i < 6; i++)
                    {
                        float angle = i * Mathf.PI / 3f;
                        float dx = Mathf.Cos(angle);
                        float dy = Mathf.Sin(angle);
                        p.Line(0.50f + dx * 0.26f, 0.50f + dy * 0.26f,
                            0.50f + dx * 0.46f, 0.50f + dy * 0.46f);
                    }

                    break;

                case StatusGlyph.Mark:
                    // 마름모로 그렸더니 불꽃과 실루엣이 겹쳤다. 아래로 뾰족한 핀으로 바꾼다.
                    p.Ring(0.50f, 0.64f, 0.22f);
                    p.Triangle(0.50f, 0.06f, 0.33f, 0.52f, 0.67f, 0.52f);
                    break;

                case StatusGlyph.Focus:
                    p.Poly(true, 0.50f, 0.94f, 0.81f, 0.50f, 0.50f, 0.08f, 0.19f, 0.50f);
                    p.Line(0.50f, 0.86f, 0.50f, 0.16f);
                    p.Line(0.28f, 0.50f, 0.72f, 0.50f);
                    break;

                case StatusGlyph.Guard:
                    p.Poly(true, 0.20f, 0.82f, 0.50f, 0.95f, 0.80f, 0.82f,
                        0.73f, 0.30f, 0.50f, 0.08f, 0.27f, 0.30f);
                    p.Poly(false, 0.34f, 0.51f, 0.46f, 0.38f, 0.68f, 0.68f);
                    break;
            }
        }

        private static void Droplet(Painter p)
        {
            p.Poly(false, 0.50f, 0.94f, 0.24f, 0.52f);
            p.Poly(false, 0.50f, 0.94f, 0.76f, 0.52f);
            p.Arc(0.50f, 0.40f, 0.28f, 200f, 340f);
        }

        private static void Spiral(Painter p)
        {
            // 두 바퀴 반. 가운데에서 바깥으로 감긴다.
            const int steps = 26;
            var points = new List<float>();
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float angle = t * Mathf.PI * 4.4f;
                float radius = 0.06f + t * 0.34f;
                points.Add(0.50f + Mathf.Cos(angle) * radius);
                points.Add(0.50f + Mathf.Sin(angle) * radius);
            }

            p.Poly(false, points.ToArray());
        }

        private static void DrawArrow(Painter p, StatusArrow arrow)
        {
            // 오른쪽 위 구석. 본 그림과 겹치지 않도록 그림 쪽을 줄이고 아래로 물려 자리를 만든다.
            if (arrow == StatusArrow.Up)
            {
                p.Triangle(0.82f, 1.00f, 0.62f, 0.64f, 1.00f, 0.64f);
            }
            else
            {
                p.Triangle(0.82f, 0.64f, 0.62f, 1.00f, 1.00f, 1.00f);
            }
        }

        // ── 래스터라이저 ─────────────────────────────────────────────

        /// <summary>
        /// 0~1 좌표로 받은 선·원·삼각형을 알파 버퍼에 찍는다.
        /// 경계는 거리 기반으로 1px 감쇠시켜 계단이 보이지 않게 한다.
        /// </summary>
        private sealed class Painter
        {
            private readonly float[] _alpha = new float[Size * Size];
            private float _scale = 1f;
            private Vector2 _offset = Vector2.zero;

            /// <summary>방향 표식이 붙을 동안 본 그림을 줄이고 왼쪽 위로 물린다.</summary>
            public void PushSubjectTransform()
            {
                _scale = SubjectScale;
                _offset = new Vector2(-0.05f, -0.04f);
            }

            public void PopSubjectTransform()
            {
                _scale = 1f;
                _offset = Vector2.zero;
            }

            public void Line(float x0, float y0, float x1, float y1, float thickness = Stroke)
            {
                Vector2 a = ToPixel(x0, y0);
                Vector2 b = ToPixel(x1, y1);
                float half = thickness * 0.5f * ScaleForThickness();

                Each((px, py) =>
                {
                    float distance = SegmentDistance(px, py, a, b);
                    return Mathf.Clamp01(half + 0.5f - distance);
                });
            }

            /// <summary>이어진 선. <paramref name="close"/>면 마지막 점과 첫 점을 잇는다.</summary>
            public void Poly(bool close, params float[] xy)
            {
                for (int i = 0; i + 3 < xy.Length; i += 2)
                {
                    Line(xy[i], xy[i + 1], xy[i + 2], xy[i + 3]);
                }

                if (close && xy.Length >= 4)
                {
                    Line(xy[^2], xy[^1], xy[0], xy[1]);
                }
            }

            public void Ring(float cx, float cy, float radius)
            {
                Vector2 center = ToPixel(cx, cy);
                float r = radius * Size * _scale;
                float half = Stroke * 0.5f * ScaleForThickness();

                Each((px, py) =>
                {
                    float distance = Mathf.Abs(Vector2.Distance(new Vector2(px, py), center) - r);
                    return Mathf.Clamp01(half + 0.5f - distance);
                });
            }

            /// <summary>부채꼴 호. 각도는 도(°)이며 x축 기준 반시계 방향이다.</summary>
            public void Arc(float cx, float cy, float radius, float fromDegrees, float toDegrees)
            {
                const int steps = 14;
                var points = new List<float>();
                for (int i = 0; i <= steps; i++)
                {
                    float angle = Mathf.Lerp(fromDegrees, toDegrees, i / (float)steps) * Mathf.Deg2Rad;
                    points.Add(cx + Mathf.Cos(angle) * radius);
                    points.Add(cy + Mathf.Sin(angle) * radius);
                }

                Poly(false, points.ToArray());
            }

            public void Disc(float cx, float cy, float radius)
            {
                Vector2 center = ToPixel(cx, cy);
                float r = radius * Size * _scale;

                Each((px, py) =>
                    Mathf.Clamp01(r - Vector2.Distance(new Vector2(px, py), center) + 0.5f));
            }

            public void Triangle(float ax, float ay, float bx, float by, float cx, float cy)
            {
                Vector2 a = ToPixel(ax, ay);
                Vector2 b = ToPixel(bx, by);
                Vector2 c = ToPixel(cx, cy);

                Each((px, py) =>
                {
                    var p = new Vector2(px, py);
                    float d = Mathf.Min(SegmentDistance(px, py, a, b),
                        Mathf.Min(SegmentDistance(px, py, b, c), SegmentDistance(px, py, c, a)));

                    bool inside = Sign(p, a, b) >= 0f && Sign(p, b, c) >= 0f && Sign(p, c, a) >= 0f
                                  || Sign(p, a, b) <= 0f && Sign(p, b, c) <= 0f && Sign(p, c, a) <= 0f;

                    return inside ? Mathf.Clamp01(d + 0.5f) : Mathf.Clamp01(0.5f - d);
                });
            }

            public Sprite ToSprite(string name)
            {
                var pixels = new Color[Size * Size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = new Color(1f, 1f, 1f, _alpha[i]);
                }

                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = name,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                texture.SetPixels(pixels);
                texture.Apply();

                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sprite.name = name;
                sprite.hideFlags = HideFlags.HideAndDontSave;
                return sprite;
            }

            /// <summary>모든 픽셀을 훑어 덮어쓴다. 겹치는 획은 진한 쪽이 남는다.</summary>
            private void Each(System.Func<float, float, float> coverage)
            {
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float value = coverage(x + 0.5f, y + 0.5f);
                        if (value <= 0f) continue;

                        int index = y * Size + x;
                        if (value > _alpha[index]) _alpha[index] = value;
                    }
                }
            }

            private Vector2 ToPixel(float x, float y)
            {
                float sx = (x - 0.5f) * _scale + 0.5f + _offset.x;
                float sy = (y - 0.5f) * _scale + 0.5f + _offset.y;
                return new Vector2(sx * Size, sy * Size);
            }

            /// <summary>본 그림을 줄일 때 선까지 같이 얇아지면 방향 표식만 도드라진다.</summary>
            private float ScaleForThickness() => Mathf.Lerp(1f, _scale, 0.4f);

            private static float SegmentDistance(float px, float py, Vector2 a, Vector2 b)
            {
                Vector2 ab = b - a;
                float lengthSquared = ab.sqrMagnitude;
                var p = new Vector2(px, py);
                if (lengthSquared < 0.0001f) return Vector2.Distance(p, a);

                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSquared);
                return Vector2.Distance(p, a + ab * t);
            }

            private static float Sign(Vector2 p, Vector2 a, Vector2 b)
            {
                return (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            }
        }
    }
}
