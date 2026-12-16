using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Theme
{
    /// <summary>
    /// 아트 에셋 없이 UI 도형을 런타임에 생성한다.
    /// 만들어진 스프라이트는 9-슬라이스라 어떤 크기로 늘려도 모서리가 뭉개지지 않는다
    /// (반드시 Image.type = Sliced 로 쓸 것. <see cref="UIBuild"/>가 알아서 설정한다).
    ///
    /// 화면용 기본 면은 둥근 모서리와 절제된 림을 쓴다. CutCorner는 기존 전장/에셋 호출과의 호환을 유지한다.
    /// 같은 파라미터 조합은 캐시해 재사용한다.
    /// </summary>
    public static class UIShapes
    {
        private static readonly Dictionary<string, Sprite> Cache = new();
        private static readonly Dictionary<(int,int,float,Vector4,Vector4,Vector4,float,Vector4,float,bool),Sprite> Gradients = new();
        private static readonly Dictionary<(int,Vector4,Vector4,int),Sprite> Rounded = new();
        private static Vector4 ColorKey(Color c) => new((int)(c.r*255),(int)(c.g*255),(int)(c.b*255),(int)(c.a*255));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearGeneratedShapes()
        {
            foreach (var sprite in Cache.Values) GeneratedSpriteLifetime.Destroy(sprite);
            Cache.Clear(); Gradients.Clear(); Rounded.Clear(); StageSurfaces.Clear();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            StageCssSprites.Clear(); StageCssColors.Clear();
#endif
            if (_stageHudGlassMaterial != null)
            {
                if (Application.isPlaying) Object.Destroy(_stageHudGlassMaterial);
                else Object.DestroyImmediate(_stageHudGlassMaterial);
                _stageHudGlassMaterial = null;
            }
        }
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterLifetime() => GeneratedSpriteLifetime.Register(ClearGeneratedShapes);
#endif
        private static readonly Dictionary<Image,(Material material,bool adaptive)> StageSurfaces = new();
        private static Material _stageHudGlassMaterial;

        // RGBA32에 구운 청색을 한 단계 올리면 어두운 SD 뒤에서 과보정된다.
        // 기존 UI 셰이더의 색 배율로 작은 잔차만 보정하며 텍스처·판 알파는 유지한다.
        public static Material StageHudGlassMaterial
        {
            get
            {
                if (_stageHudGlassMaterial == null)
                {
                    _stageHudGlassMaterial = new Material(Shader.Find("UI/Default"))
                    {
                        name = "StageHudGlassColor",
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    _stageHudGlassMaterial.SetColor("_Color", new Color(1f, 1f, 1.016f, 1f));
                }
                return _stageHudGlassMaterial;
            }
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly Dictionary<Sprite,Sprite> StageCssSprites = new();
        private static readonly Dictionary<Color,Color> StageCssColors = new();
        public static Sprite StageGlassCssSprite(Sprite sprite)=>StageCssSprites.TryGetValue(sprite,out var css)?css:sprite;
        public static Color StageGlassCssColor(Color color)=>StageCssColors.TryGetValue(color,out var css)?css:color;
#endif

        // 기존 Chrome의 GrabPass·배경 적응은 Stage CSS 알파와 중복되지 않게 분리하고 Card 복귀 시 복원한다.
        public static void StageGlassMode(Image image,bool stage)
        {
            var adaptive=image.GetComponent<BackdropAdaptiveSurface>();
            if(stage)
            {
                if(!StageSurfaces.ContainsKey(image))StageSurfaces[image]=(image.material,adaptive!=null&&adaptive.enabled);
                image.material=null;if(adaptive!=null)adaptive.enabled=false;
            }
            else if(StageSurfaces.TryGetValue(image,out var prior))
            {
                image.material=prior.material;if(adaptive!=null)adaptive.enabled=prior.adaptive;StageSurfaces.Remove(image);
            }
        }

        /// <summary>Stage 유리의 CSS 알파를 밝은 바닥 기준 Linear 혼합 알파로 보정한다.</summary>
        public static Color StageGlass(Color css,Color reference=default)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear || css.a <= 0 || css.a >= 1) return css;
            Color original=css;
            Color floor = reference==default?new Color(217f/255f,232f/255f,1f):reference;
            Color target = Color.Lerp(floor, css, css.a).linear;
            Color bg = floor.linear, fg = css.linear;
            float a = 0, weight = 0;
            for (int i=0;i<3;i++)
            {
                float delta=bg[i]-fg[i];
                a += delta*(bg[i]-target[i]); weight += delta*delta;
            }
            css.a = Mathf.Clamp01(a/Mathf.Max(.000001f,weight));
            // 밝은 바닥/검은 SD 동시 실측의 잔차 보정. 판 위·아래 모두 채널 ±10을 맞춘다.
            // 상단/중간 청색 간격과 공유 재질의 미세 배율을 함께 맞춰 어두운 배경의 양자화 초과를 막는다.
            if(reference==default&&original.r<.2f&&original.g<.3f&&original.b<.4f&&original.a>=.49f&&original.a<=.60f)
            {css.a=Mathf.Clamp01(css.a+.010f);css.b=Mathf.Max(0,css.b-.009f+(original.a<.55f?-.01f:.0036f));}
            if(reference==default&&original.r<.1f&&original.a>.60f&&original.a<=.67f)css.b=Mathf.Min(1,css.b+.004f);
            if(reference==default&&original.a>=.79f&&original.a<=.87f)css.a=Mathf.Clamp01(css.a+.010f);
            if(reference==StageSky){css.a=Mathf.Clamp01(css.a+.002f);css.b=Mathf.Min(1,css.b+.011f);}
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            StageCssColors[css]=original;
#endif
            return css;
        }

        public static Sprite StageGlassRect(int width,int height,float radius,Color top,Color bottom,
            Color middle=default,float middleAt=.34f,Color rim=default,float rimWidth=0,Color reference=default)
        {
            var sprite=GradientRect(width,height,radius,StageGlass(top,reference),StageGlass(bottom,reference),
                middle==default?default:StageGlass(middle,reference),middleAt,StageGlass(rim,StagePanel),rimWidth);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            StageCssSprites[sprite]=GradientRect(width,height,radius,top,bottom,middle,middleAt,rim,rimWidth);
#endif
            return sprite;
        }

        public static Color StageSky => new(135f/255f,177f/255f,218f/255f);
        public static Color StagePanel => new(90f/255f,107f/255f,130f/255f);
        public static Color StageNavigation => new(50f/255f,75f/255f,110f/255f);

        public static Sprite DownTriangle()
        {
            const string key="stage_actor_triangle";
            if(Cache.TryGetValue(key,out var cached)&&cached!=null)return cached;
            var pixels=new Color[18*10];
            for(int y=0;y<10;y++)for(int x=0;x<18;x++)
                pixels[y*18+x]=new Color(1,1,1,Mathf.Clamp01(y+.5f-Mathf.Abs(x-8.5f)));
            return Build(key,pixels,18,10,Vector4.zero);
        }

        // 고정 픽셀 HUD의 유리·막대. GrabPass 없이 색/알파만 보간하며 생성 결과를 공유한다.
        public static Sprite GradientRect(int width, int height, float radius, Color top, Color bottom,
            Color middle = default, float middleAt = .34f, Color rim = default, float rimWidth = 0f, bool horizontal = false)
        {
            var parameters = (width,height,radius,ColorKey(top),ColorKey(bottom),ColorKey(middle),middleAt,ColorKey(rim),rimWidth,horizontal);
            if (Gradients.TryGetValue(parameters,out var found) && found != null) return found;
            string key = $"gradient_{width}_{height}_{radius}_{Key(top)}_{Key(bottom)}_{Key(middle)}_{middleAt}_{Key(rim)}_{rimWidth}_{horizontal}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return Gradients[parameters] = cached;
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                float t = horizontal ? (x + .5f) / width : 1f - (y + .5f) / height;
                Color color = middle == default ? Color.Lerp(top, bottom, t)
                    : t < middleAt ? Color.Lerp(top, middle, t / middleAt)
                    : Color.Lerp(middle, bottom, (t - middleAt) / (1f - middleAt));
                Vector2 q = new(Mathf.Abs(x + .5f - width * .5f) - width * .5f + radius,
                    Mathf.Abs(y + .5f - height * .5f) - height * .5f + radius);
                float d = new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude
                    + Mathf.Min(Mathf.Max(q.x, q.y), 0) - radius;
                if (rimWidth > 0 && rim.a > 0) color = Color.Lerp(color, rim, Mathf.Clamp01(d + rimWidth + .5f));
                color.a *= Mathf.Clamp01(.5f - d);
                pixels[y * width + x] = color;
            }
            return Gradients[parameters] = Build(key, pixels, width, height, Vector4.zero);
        }

        /// <summary>모서리를 대각선으로 잘라낸 사각형. 어느 모서리를 자를지 선택할 수 있다.</summary>
        public enum Corner
        {
            None = 0,
            TopLeft = 1,
            TopRight = 2,
            BottomRight = 4,
            BottomLeft = 8,
            All = TopLeft | TopRight | BottomRight | BottomLeft,
            /// <summary>명일방주에서 가장 흔한 조합: 좌상/우하만 잘라 흐름을 만든다.</summary>
            Diagonal = TopLeft | BottomRight,
        }

        /// <summary>
        /// 이 UI의 기본 면. 지정한 모서리만 사선으로 자르고 얇은 테두리를 그린다.
        /// </summary>
        /// <param name="cut">모서리를 잘라낼 크기(px).</param>
        /// <param name="corners">사선으로 자를 모서리. <see cref="Corner.None"/>이면 사각형이다.</param>
        /// <param name="borderWidth">0보다 크면 테두리를 그린다.</param>
        public static Sprite CutCorner(int cut, Color fill, Corner corners = Corner.Diagonal,
            Color border = default, int borderWidth = 0)
        {
            int radius = corners == Corner.None ? 0 : Mathf.Clamp(cut, 2, 12);
            int size = Mathf.Max(Mathf.Max(radius * 2 + 4, borderWidth * 2 + 4), 6); // 9-슬라이스 중앙부 최소 2px 확보
            string key = $"tactical_{size}_{radius}_{corners}_{Key(fill)}_{Key(border)}_{borderWidth}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = radius > 0
                        ? CutCornerDistance(x + 0.5f, y + 0.5f, size, radius, corners)
                        : Mathf.Max(Mathf.Max(-x, x + 1f - size), Mathf.Max(-y, y + 1f - size));
                    Color color = Shade(distance, fill, border, borderWidth);

                    pixels[y * size + x] = color;
                }
            }

            int slice = Mathf.Max(radius, borderWidth) + 1;
            return Build(key, pixels, size, size, new Vector4(slice, slice, slice, slice));
        }

        /// <summary>
        /// 부드러운 그림자. 면 뒤에 깔아 한 층 떠 있게 만든다.
        /// 도형 가장자리에서 <paramref name="blur"/>px에 걸쳐 알파가 부드럽게 사그라든다.
        /// 9-슬라이스라 어떤 크기의 면 뒤에도 깔린다(UIBuild.Elevate).
        /// </summary>
        public static Sprite SoftShadow(int radius, int blur, float alpha, Color? ink = null)
        {
            radius = Mathf.Clamp(radius, 1, 16);
            blur = Mathf.Clamp(blur, 2, 48);
            int inner = radius * 2 + 4;
            int size = inner + blur * 2;
            Color shadowInk = ink ?? new Color(.12f,.21f,.32f);
            string key = $"sh_{size}_{radius}_{blur}_{alpha:F2}_{Key(shadowInk)}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = RoundedRectDistance(x + 0.5f - blur, y + 0.5f - blur, inner, radius);
                    // 도형 안쪽부터 바깥 blur까지 부드럽게 — 가우시안 대신 smoothstep.
                    float t = Mathf.InverseLerp(blur, -blur * 0.35f, distance);
                    float a = alpha * t * t * (3f - 2f * t);
                    pixels[y * size + x] = new Color(shadowInk.r, shadowInk.g, shadowInk.b, a);
                }
            }

            int slice = blur + radius + 1;
            return Build(key, pixels, size, size, new Vector4(slice, slice, slice, slice));
        }

        /// <summary>
        /// 둥근 빛 번짐. Radiant의 흐린 그라데이션 덩어리처럼 면 한쪽 구석에 옅게 깐다.
        /// 늘리면 타원이 되므로 9-슬라이스 없이 쓴다.
        /// </summary>
        public static Sprite Glow(int size, Color color)
        {
            size = Mathf.Clamp(size, 16, 256);
            string key = $"gl_{size}_{Key(color)}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float t = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    Color c = color;
                    c.a *= t * t;
                    pixels[y * size + x] = c;
                }
            }

            return Build(key, pixels, size, size, Vector4.zero);
        }

        /// <summary>둥근 모서리 사각형. 초상화 프레임처럼 부드러움이 필요한 곳에만 쓴다.</summary>
        public static Sprite RoundedRect(int radius, Color fill, Color border = default, int borderWidth = 0)
        {
            radius = Mathf.Clamp(radius, 1, 24);
            radius = Mathf.Max(radius, 1);
            int size = Mathf.Max(radius * 2 + 4, 8);
            var parameters = (radius,ColorKey(fill),ColorKey(border),borderWidth);
            if (Rounded.TryGetValue(parameters,out var found) && found != null) return found;
            string key = $"rr_{size}_{radius}_{Key(fill)}_{Key(border)}_{borderWidth}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return Rounded[parameters] = cached;

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = RoundedRectDistance(x + 0.5f, y + 0.5f, size, radius);
                    pixels[y * size + x] = Shade(distance, fill, border, borderWidth);
                }
            }

            return Rounded[parameters] = Build(key, pixels, size, size, new Vector4(radius + 1, radius + 1, radius + 1, radius + 1));
        }

        /// <summary>테두리만 있는 컷코너 사각형(속이 빈 프레임).</summary>
        public static Sprite CutCornerOutline(int cut, Color border, int borderWidth = 2,
            Corner corners = Corner.Diagonal)
        {
            return CutCorner(cut, new Color(border.r, border.g, border.b, 0f), corners, border, borderWidth);
        }

        /// <summary>
        /// 기울어진 평행사변형. 라운드 표시나 태그 배지처럼 속도감을 주고 싶은 곳에 쓴다.
        /// 좌우 경사면을 9-슬라이스 가장자리에 두어 가로로 늘려도 기울기가 유지된다.
        /// </summary>
        public static Sprite Parallelogram(int height, int slant, Color fill,
            Color border = default, int borderWidth = 0)
        {
            height = Mathf.Max(height, 4);
            slant = Mathf.Clamp(slant, 0, height);
            int width = slant * 2 + 6;
            string key = $"pg_{width}_{height}_{slant}_{Key(fill)}_{Key(border)}_{borderWidth}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float t = height <= 1 ? 0f : y / (float)(height - 1);
                float leftEdge = t * slant;
                float rightEdge = width - slant + t * slant;

                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f;
                    float distance = Mathf.Max(
                        Mathf.Max(leftEdge - px, px - rightEdge),
                        Mathf.Max(0.5f - (y + 0.5f), (y + 0.5f) - (height - 0.5f)));
                    pixels[y * width + x] = Shade(distance, fill, border, borderWidth);
                }
            }

            return Build(key, pixels, width, height, new Vector4(slant + 2, 0f, slant + 2, 0f));
        }

        /// <summary>
        /// 원판. Image.type = Filled + fillMethod = Radial360 과 조합해 원형 프로그레스로 쓴다.
        /// </summary>
        public static Sprite Disc(int diameter, Color fill, float innerRatio = 0f)
        {
            diameter = Mathf.Max(diameter, 8);
            string key = $"dc_{diameter}_{Key(fill)}_{innerRatio:F2}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            float outer = diameter * 0.5f;
            float inner = outer * Mathf.Clamp01(innerRatio);
            var pixels = new Color[diameter * diameter];
            for (int y = 0; y < diameter; y++)
            {
                for (int x = 0; x < diameter; x++)
                {
                    float dx = x + 0.5f - outer;
                    float dy = y + 0.5f - outer;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // 바깥 경계와 안쪽 구멍 경계 모두에서 1px 안티에일리어싱
                    float alpha = Mathf.Clamp01(outer - r) * (inner > 0f ? Mathf.Clamp01(r - inner) : 1f);
                    Color color = fill;
                    color.a *= alpha;
                    pixels[y * diameter + x] = color;
                }
            }

            // 원은 늘리면 찌그러지므로 9-슬라이스를 쓰지 않는다.
            return Build(key, pixels, diameter, diameter, Vector4.zero);
        }

        /// <summary>세로 그라데이션(위 → 아래). 스크림이나 패널 페이드에 쓴다.</summary>
        public static Sprite VerticalGradient(int height, Color top, Color bottom)
        {
            height = Mathf.Max(height, 2);
            string key = $"vg_{height}_{Key(top)}_{Key(bottom)}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var pixels = new Color[height];
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)(height - 1);
                pixels[y] = Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, t));
            }

            return Build(key, pixels, 1, height, Vector4.zero);
        }

        /// <summary>
        /// 사선 빗금 타일. 명일방주가 "비활성/공사중/위험" 영역에 즐겨 쓰는 패턴.
        /// Image.type = Tiled 로 쓴다.
        /// </summary>
        public static Sprite DiagonalStripes(int period, Color stripe, Color gap, float thickness = 0.5f)
        {
            period = Mathf.Max(period, 4);
            string key = $"ds_{period}_{Key(stripe)}_{Key(gap)}_{thickness:F2}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var pixels = new Color[period * period];
            for (int y = 0; y < period; y++)
            {
                for (int x = 0; x < period; x++)
                {
                    // (x + y) % period 로 45도 줄무늬를 만든다. 타일 경계가 이어지도록 period로 나눈다.
                    float phase = ((x + y) % period) / (float)period;
                    pixels[y * period + x] = phase < thickness ? stripe : gap;
                }
            }

            return Build(key, pixels, period, period, Vector4.zero);
        }

        /// <summary>
        /// 위를 가리키는 겹친 갈매기표(⌃⌃). 궁극기 게이지가 <b>게이지임을</b> 알리는 표식이다.
        ///
        /// 원소색 원반 하나만 있으면 "원소 표시"인지 "충전량"인지 색만으로는 갈리지 않는다.
        /// 안에 방향을 가진 표식이 들어가면 그 자리가 무언가 차오르는 곳임이 먼저 읽힌다.
        /// </summary>
        /// <param name="size">한 변(px).</param>
        /// <param name="strokes">겹쳐 그릴 갈매기표 수.</param>
        public static Sprite Chevron(int size, Color fill, int strokes = 2)
        {
            size = Mathf.Max(size, 8);
            strokes = Mathf.Clamp(strokes, 1, 3);
            string key = $"cv_{size}_{Key(fill)}_{strokes}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            var pixels = new Color[size * size];
            float stroke = size * 0.11f;
            float span = size * 0.30f;                 // 갈매기표 하나가 차지하는 높이
            float pitch = size * 0.34f;                // 겹쳐 쌓는 간격
            float top = size * (strokes == 1 ? 0.62f : 0.80f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - size * 0.5f);
                    // 가로로 너무 벌어지면 갈매기표가 아니라 지붕처럼 보인다.
                    float alpha = 0f;
                    if (dx <= size * 0.34f)
                    {
                        for (int i = 0; i < strokes; i++)
                        {
                            float apex = top - i * pitch;
                            float line = apex - dx * (span / (size * 0.34f));
                            alpha = Mathf.Max(alpha, Mathf.Clamp01(stroke - Mathf.Abs(y + 0.5f - line)));
                        }
                    }

                    Color color = fill;
                    color.a *= alpha;
                    pixels[y * size + x] = color;
                }
            }

            return Build(key, pixels, size, size, Vector4.zero);
        }

        /// <summary>3×5 격자 숫자꼴. 한 칸을 <see cref="DigitBlock"/>px 사각형으로 찍는다.</summary>
        private const int DigitBlock = 5;

        /// <summary>0~9의 3×5 비트맵. 위에서 아래로 한 줄씩, 왼쪽 비트가 왼쪽 칸이다.</summary>
        private static readonly byte[][] DigitGlyphs =
        {
            new byte[] { 0b111, 0b101, 0b101, 0b101, 0b111 }, // 0
            new byte[] { 0b010, 0b110, 0b010, 0b010, 0b111 }, // 1
            new byte[] { 0b111, 0b001, 0b111, 0b100, 0b111 }, // 2
            new byte[] { 0b111, 0b001, 0b111, 0b001, 0b111 }, // 3
            new byte[] { 0b101, 0b101, 0b111, 0b001, 0b001 }, // 4
            new byte[] { 0b111, 0b100, 0b111, 0b001, 0b111 }, // 5
            new byte[] { 0b111, 0b100, 0b111, 0b101, 0b111 }, // 6
            new byte[] { 0b111, 0b001, 0b001, 0b001, 0b001 }, // 7
            new byte[] { 0b111, 0b101, 0b111, 0b101, 0b111 }, // 8
            new byte[] { 0b111, 0b101, 0b111, 0b001, 0b111 }, // 9
        };

        /// <summary>
        /// 중첩 수를 적는 작은 숫자. 카드 위 상태 아이콘 구석에 붙는다.
        ///
        /// TextMeshPro를 쓰지 않는 이유는 이 캔버스가 월드 스페이스라서다 —
        /// TextMeshProUGUI는 여기서 아예 그려지지 않고(카드 이름표가 겪은 문제),
        /// 카드마다 월드 텍스트를 몇 개씩 세우는 것은 두 자리 숫자 하나에 과하다.
        /// 3×5 격자를 블록으로 찍으면 6px에서도 뭉개지지 않는다.
        /// </summary>
        /// <param name="value">1~99. 벗어나면 끝값으로 자른다.</param>
        public static Sprite Digit(int value, Color fill)
        {
            value = Mathf.Clamp(value, 0, 99);
            string key = $"dg_{value}_{Key(fill)}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            int[] digits = value < 10 ? new[] { value } : new[] { value / 10, value % 10 };
            const int glyphWidth = 3;
            const int gap = 1;
            int cells = digits.Length * glyphWidth + (digits.Length - 1) * gap;
            int width = cells * DigitBlock;
            int height = 5 * DigitBlock;

            var pixels = new Color[width * height];
            for (int i = 0; i < digits.Length; i++)
            {
                byte[] glyph = DigitGlyphs[digits[i]];
                int originCell = i * (glyphWidth + gap);

                for (int row = 0; row < 5; row++)
                {
                    for (int column = 0; column < glyphWidth; column++)
                    {
                        if ((glyph[row] & (1 << (glyphWidth - 1 - column))) == 0) continue;

                        // 비트맵은 위에서 아래로 적혀 있고 텍스처는 아래에서 위로 찬다.
                        int cellX = originCell + column;
                        int cellY = 4 - row;
                        Fill(pixels, width, cellX, cellY, fill);
                    }
                }
            }

            return Build(key, pixels, width, height, Vector4.zero);
        }

        private static void Fill(Color[] pixels, int width, int cellX, int cellY, Color fill)
        {
            for (int y = 0; y < DigitBlock; y++)
            {
                for (int x = 0; x < DigitBlock; x++)
                {
                    pixels[(cellY * DigitBlock + y) * width + cellX * DigitBlock + x] = fill;
                }
            }
        }

        /// <summary>1x1 단색. 배경·구분선처럼 도형이 필요 없을 때.</summary>
        public static Sprite Solid(Color fill)
        {
            string key = $"sl_{Key(fill)}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
            return Build(key, new[] { fill }, 1, 1, Vector4.zero);
        }

        /// <summary>화면용 표면. 면과 여백으로 층을 구분하며 테두리는 헤어라인으로 제한한다.</summary>
        public static Sprite Surface(int radius, Color fill, Corner corners = Corner.All,
            Color border = default, int borderWidth = 0)
        {
            border.a *= 0.25f;
            return RoundedRect(Mathf.Clamp(radius, 4, 10), fill, border, Mathf.Min(borderWidth, 1));
        }

        /// <summary>탐색·조작 층의 서리 유리. 상단 반사광과 청색 림은 본문과 경쟁하지 않는다.</summary>
        public static Sprite GlassPlate(int radius, Color fill)
        {
            radius = Mathf.Clamp(radius, 8, 24);
            int size = radius * 2 + 8;
            string key = $"glass_{radius}_{Key(fill)}";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float t = y / (float)(size - 1);
                Color body = Color.Lerp(fill, Color.white, t * 0.12f);
                body.a = fill.a;
                Color rim = Color.Lerp(new Color(0.66f, 0.81f, 0.92f, 0.10f),
                    new Color(1f, 1f, 1f, 0.38f), t);
                pixels[y * size + x] = Shade(RoundedRectDistance(x + 0.5f, y + 0.5f, size, radius), body, rim, 1);
            }
            int slice = radius + 2;
            return Build(key, pixels, size, size, new Vector4(slice, slice, slice, slice));
        }

        // ── 내부 구현 ────────────────────────────────────────────────

        /// <summary>부호 있는 거리 → 픽셀 색. 경계 1px에서 알파를 감쇠해 안티에일리어싱한다.</summary>
        private static Color Shade(float distance, Color fill, Color border, int borderWidth)
        {
            float outerAlpha = Mathf.Clamp01(0.5f - distance);
            Color color;
            if (borderWidth > 0)
            {
                // 바깥에서 borderWidth 안쪽까지는 테두리, 그보다 안쪽은 채움
                float fillBlend = Mathf.Clamp01(0.5f - (distance + borderWidth));
                color = Color.Lerp(border, fill, fillBlend);
                color.a = Mathf.Lerp(border.a, fill.a, fillBlend) * outerAlpha;
            }
            else
            {
                color = fill;
                color.a *= outerAlpha;
            }

            return color;
        }

        /// <summary>컷코너 사각형의 부호 있는 거리(양수 = 도형 바깥).</summary>
        private static float CutCornerDistance(float x, float y, int size, int cut, Corner corners)
        {
            // 사각형 네 변까지의 거리
            float distance = Mathf.Max(
                Mathf.Max(0.5f - x, x - (size - 0.5f)),
                Mathf.Max(0.5f - y, y - (size - 0.5f)));

            // 잘라낸 모서리는 45도 반평면으로 깎아낸다.
            // 텍스처 좌표는 y가 위로 증가한다(y=0이 아래).
            if (Has(corners, Corner.BottomLeft)) distance = Mathf.Max(distance, cut - x - y);
            if (Has(corners, Corner.BottomRight)) distance = Mathf.Max(distance, cut - (size - x) - y);
            if (Has(corners, Corner.TopLeft)) distance = Mathf.Max(distance, cut - x - (size - y));
            if (Has(corners, Corner.TopRight)) distance = Mathf.Max(distance, cut - (size - x) - (size - y));

            return distance;
        }

        private static bool Has(Corner value, Corner flag) => (value & flag) == flag;

        /// <summary>둥근 모서리 사각형의 부호 있는 거리(양수 = 도형 바깥).</summary>
        private static float RoundedRectDistance(float x, float y, int size, int radius)
        {
            float half = size * 0.5f;
            float dx = Mathf.Abs(x - half);
            float dy = Mathf.Abs(y - half);
            float outX = dx - (half - radius);
            float outY = dy - (half - radius);

            if (outX <= 0f && outY <= 0f)
            {
                return Mathf.Max(dx - half, dy - half);
            }

            outX = Mathf.Max(outX, 0f);
            outY = Mathf.Max(outY, 0f);
            return Mathf.Sqrt(outX * outX + outY * outY) - radius;
        }

        private static Sprite Build(string key, Color[] pixels, int width, int height, Vector4 slice)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = key,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixels(pixels);
            texture.Apply();

            Sprite sprite = Sprite.Create(
                texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, slice);
            sprite.name = key;
            sprite.hideFlags = HideFlags.HideAndDontSave;

            Cache[key] = sprite;
            return sprite;
        }

        private static string Key(Color c) =>
            $"{(int)(c.r * 255)}-{(int)(c.g * 255)}-{(int)(c.b * 255)}-{(int)(c.a * 255)}";
    }
}
