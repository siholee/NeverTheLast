using System.Collections.Generic;
using Entities.View;
using Effects.Vfx;
using Entities;
using Managers.UI.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Effects
{
    /// <summary>전투 숫자와 상태 알림의 비입력 화면 표면. 원화 크기와 카메라 배율에 관계없이 읽힌다.</summary>
    internal static class CombatFeedbackSurface
    {
        private static int _cardFrame = -1;
        private static UnitCardView[] _cards = System.Array.Empty<UnitCardView>();
        private static readonly IComparer<UnitCardView> CardOrder = Comparer<UnitCardView>.Create(
            (left, right) => left.GetEntityId().CompareTo(right.GetEntityId()));
        private static UnitCardView[] Cards()
        {
            if (_cardFrame != Time.frameCount)
            {
                _cardFrame = Time.frameCount;
                var activeCards = UnitCardView.ActiveCards;
                if (_cards.Length != activeCards.Count) _cards = new UnitCardView[activeCards.Count];
                activeCards.CopyTo(_cards);
                System.Array.Sort(_cards, CardOrder);
            }
            return _cards;
        }
        private static RectTransform _root;
        public static RectTransform Root
        {
            get
            {
                if (_root != null) return _root;
                Canvas canvas = UIBuild.Canvas("CombatFeedbackCanvas", 30);
                canvas.GetComponent<GraphicRaycaster>().enabled = false;
                _root = (RectTransform)canvas.transform;
                CanvasGroup group = canvas.gameObject.AddComponent<CanvasGroup>();
                group.interactable = false; group.blocksRaycasts = false;
                return _root;
            }
        }
        public static Vector2 Position(Unit unit, bool above)
        {
            RectTransform root = Root;
            Camera camera = Camera.main;
            if (camera == null || unit == null) return Vector2.zero;
            var stageView = CardMotion.ViewOf(unit);
            if (stageView?.StageProxy != null)
            {
                Vector3 anchor = camera.WorldToScreenPoint(stageView.CenterWorld);
                anchor.y = above ? camera.WorldToScreenPoint(stageView.StageProxy.VisibleHeadWorldBounds.max).y + 26f : anchor.y + 60f;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, anchor, null, out Vector2 stageLocal);
                return stageLocal;
            }
            Vector3 world = VfxSpace.WorldPoint(unit);
            world.y += Cell.CardSize * (above ? .53f : .14f);
            Vector3 screen = camera.WorldToScreenPoint(world);
            if (above)
            {
                var view=CardMotion.ViewOf(unit);
                Rect portrait=view!=null ? view.PortraitFocusScreenRect(camera) : default;
                if (unit.ID == 12071 && view != null) screen.y = view.CardNoticeTopScreenY(camera) + 30f;
                else if(portrait.height>0)screen.y=portrait.yMax+8f;
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local);
            return local;
        }
        /// <summary>앞선 행의 정보판이 머리 위에 있으면 숫자를 해당 표적 원화 안쪽 두 행에 둔다.</summary>
        internal static bool DamageHasHudAbove(Unit target)
        {
            var view=CardMotion.ViewOf(target);Camera camera=Camera.main;
            if(view==null||camera==null)return false;
            Rect portrait=view.PortraitFocusScreenRect(camera);
            foreach(var card in Cards())
            {
                if (card == null) continue;
                if(card==view)continue;
                Rect hud=card.HudScreenRect(camera);
                if(hud.height<=0||hud.yMin<portrait.yMax||hud.yMin-portrait.yMax>=132f)continue;
                if(hud.xMax>portrait.xMin-60f&&hud.xMin<portrait.xMax+60f)return true;
            }
            return false;
        }

        private static int _obstacleFrame = -1;
        private static readonly List<Rect> HudObstacles = new();
        private static readonly List<Rect> UiOnlyObstacles = new();
        private static bool _portraitObstacle;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly List<string> HudObstacleSources = new();
        private static string _obstacleSource;
#endif
        private static RectTransform _actionQueue;
        private static RectTransform _featureBanner;
        private static RectTransform _stageDamageMeter;
        private static int _actionQueueSearchFrame = -30;
        private static int _featureBannerSearchFrame = -30;
        private static int _stageDamageMeterSearchFrame = -30;
        // 국소 진형 보정 뒤에는 같은 프레임의 옛 몸/HUD 장애물을 재사용하지 않는다.
        internal static void InvalidateStageLayout()
        {
            _obstacleFrame=-1;_labelSummonFrame=-1;
            _actionQueueSearchFrame=_featureBannerSearchFrame=_stageDamageMeterSearchFrame=-30;
        }
        private static readonly List<RectTransform> QueueRects = new();
        private static readonly Vector3[] Corners = new Vector3[4];
        /// <summary>정보판과 원화의 얼굴을 피할 공간이 없으면 알림을 큐에 남긴다.</summary>
        public static bool NoticeHasRoom(Vector2 position, Vector2 halfSize,DamagePopup ignore=null, bool allowPortraitOverlap=false)
        {
            if (_obstacleFrame != Time.frameCount)
            {
                _obstacleFrame = Time.frameCount; HudObstacles.Clear(); UiOnlyObstacles.Clear();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                HudObstacleSources.Clear();
#endif
                foreach (var card in Cards())
                {
                    if (card == null) continue;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    var renderer = card.PortraitRenderer;
                    _obstacleSource = $"unit={card.BoundUnit?.ID}; card={card.name}; renderer={renderer?.name}/{(renderer is null ? (ulong?)null : EntityId.ToULong(renderer.GetEntityId()))}; sprite={renderer?.sprite?.name}";
#endif
                    AddObstacle(card.HudScreenRect(Camera.main));
                    AddObstacle(card.StageHudOrbScreenRect(Camera.main));
                    AddObstacle(card.ResourceBadgeScreenRect(Camera.main));
                    _portraitObstacle=true;
                    Rect face = card.PortraitFocusScreenRect(Camera.main);
                    if (card.StageProxy == null) face.yMin = Mathf.Lerp(face.yMin, face.yMax, .55f);
                    AddObstacle(face);
                    // 가면처럼 얼굴이 낮게 놓인 원화는 상단 비율 추정만으로 턱·광대를 피할 수 없다.
                    AddObstacle(AuthoredFaceScreenRect(card.BoundUnit));
                    _portraitObstacle=false;
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _obstacleSource = "UI";
#endif
                // 확장된 행동 공지는 좁은 레일 밖으로 나온다. 알림이 그 글자 위에 겹치지 않게
                // 현재 표시 면만 피하며 행동서열의 유지 시간과 배치는 건드리지 않는다.
                if (_actionQueue == null && unchecked((uint)(Time.frameCount - _actionQueueSearchFrame)) >= 30u)
                {
                    _actionQueueSearchFrame = Time.frameCount;
                    _actionQueue = GameObject.Find("ActionQueue")?.GetComponent<RectTransform>();
                }
                if (_actionQueue != null && _actionQueue.gameObject.activeInHierarchy)
                {
                    AddUiObstacle(_actionQueue);
                    _actionQueue.GetComponentsInChildren(false, QueueRects);
                    foreach (var rect in QueueRects)
                        if (rect.name == "InsertedAction" &&
                            (rect.GetComponent<CanvasGroup>() == null || rect.GetComponent<CanvasGroup>().alpha > .02f))
                            AddUiObstacle(rect);
                }
                if (_featureBanner == null && unchecked((uint)(Time.frameCount - _featureBannerSearchFrame)) >= 30u)
                {
                    _featureBannerSearchFrame = Time.frameCount;
                    _featureBanner = GameObject.Find("FeatureEnemyBanner")?.GetComponent<RectTransform>();
                }
                if(_featureBanner!=null&&_featureBanner.gameObject.activeInHierarchy)AddUiObstacle(_featureBanner);
                if(Managers.Stage.StageBattleHud.Visible)
                {
                    if (_stageDamageMeter == null && unchecked((uint)(Time.frameCount - _stageDamageMeterSearchFrame)) >= 30u)
                    {
                        _stageDamageMeterSearchFrame = Time.frameCount;
                        _stageDamageMeter = GameObject.Find("DamageMeter")?.GetComponent<RectTransform>();
                    }
                    if(_stageDamageMeter!=null&&_stageDamageMeter.gameObject.activeInHierarchy)AddUiObstacle(_stageDamageMeter);
                }
            }
            Rect box = new(position - halfSize, halfSize * 2);
            foreach (Rect obstacle in allowPortraitOverlap ? UiOnlyObstacles : HudObstacles) if (box.Overlaps(obstacle)) return false;
            return DamagePopup.HasRoom(position, halfSize,ignore);
        }
        private static int _labelSummonFrame=-1;
        private static StageSummonVisual[] _labelSummons=System.Array.Empty<StageSummonVisual>();
        internal static bool StageLabelHasRoom(Vector2 position, Vector2 halfSize)
        {
            if (!NoticeHasRoom(position, halfSize)) return false;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(null,Root.TransformPoint(position-halfSize));
            Vector2 b = RectTransformUtility.WorldToScreenPoint(null,Root.TransformPoint(position+halfSize));
            Rect box = Rect.MinMaxRect(a.x,a.y,b.x,b.y);
            // 정보 라벨은 몸 전체의 외곽을 보수적으로 피한다. 전투 판정·소환 위치에는 관여하지 않는다.
            foreach(var card in Cards())
            {
                var renderer = card?.StageProxy?.Frames.Renderer;
                if(renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                Vector2 lo = Camera.main.WorldToScreenPoint(renderer.bounds.min);
                Vector2 hi = Camera.main.WorldToScreenPoint(renderer.bounds.max);
                if(box.Overlaps(Rect.MinMaxRect(lo.x-4,lo.y-4,hi.x+4,hi.y+4))) return false;
            }
            if(_labelSummonFrame!=Time.frameCount)
            {_labelSummonFrame=Time.frameCount;_labelSummons=Object.FindObjectsByType<StageSummonVisual>(FindObjectsSortMode.None);}
            foreach(var visual in _labelSummons)
            {
                if(visual==null)continue;
                var renderer=visual.Renderer;
                if(renderer==null || !renderer.enabled) continue;
                Vector2 lo=Camera.main.WorldToScreenPoint(renderer.bounds.min),hi=Camera.main.WorldToScreenPoint(renderer.bounds.max);
                if(box.Overlaps(Rect.MinMaxRect(lo.x-4,lo.y-4,hi.x+4,hi.y+4))) return false;
            }
            return true;
        }

        // 정찰병 후보 전용. 텍스처는 한 번 읽고 화면 픽셀 중심을 역투영하여 alpha129 윤곽과 잰다.
        private static readonly Dictionary<Texture2D, Color32[]> NoticeAlpha = new();
        internal static float NoticeSilhouetteDistance(SpriteRenderer renderer, Rect box, float radius)
        {
            var sprite=renderer.sprite; var texture=sprite.texture;
            if(!NoticeAlpha.TryGetValue(texture,out var pixels))
            {
                var previous=RenderTexture.active;
                var rt=RenderTexture.GetTemporary(texture.width,texture.height,0,RenderTextureFormat.ARGB32);
                var read=new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);
                try
                {
                    Graphics.Blit(texture,rt);RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);read.Apply();
                    NoticeAlpha[texture]=pixels=read.GetPixels32();
                }
                finally {RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);Object.Destroy(read);}
            }
            var camera=Camera.main;
            Vector2 origin=camera.WorldToScreenPoint(renderer.transform.TransformPoint(Vector3.zero));
            Vector2 ax=(Vector2)camera.WorldToScreenPoint(renderer.transform.TransformPoint(Vector3.right))-origin;
            Vector2 ay=(Vector2)camera.WorldToScreenPoint(renderer.transform.TransformPoint(Vector3.up))-origin;
            float det=ax.x*ay.y-ax.y*ay.x;
            if(Mathf.Abs(det)<.0001f)return float.PositiveInfinity;
            Rect rect=sprite.rect,tr=sprite.textureRect;
            Vector2 lo=camera.WorldToScreenPoint(renderer.bounds.min),hi=camera.WorldToScreenPoint(renderer.bounds.max);
            float nearest=radius*radius;
            bool found=false;
            for(int y=Mathf.Max(0,Mathf.FloorToInt(Mathf.Max(lo.y,box.yMin-radius)));y<Mathf.Min(Screen.height,Mathf.CeilToInt(Mathf.Min(hi.y,box.yMax+radius)));y++)
            for(int x=Mathf.Max(0,Mathf.FloorToInt(Mathf.Max(lo.x,box.xMin-radius)));x<Mathf.Min(Screen.width,Mathf.CeilToInt(Mathf.Min(hi.x,box.xMax+radius)));x++)
            {
                float dx=Mathf.Max(box.xMin-x-.5f,0,x+.5f-box.xMax),dy=Mathf.Max(box.yMin-y-.5f,0,y+.5f-box.yMax);
                float distance=dx*dx+dy*dy;if(distance>nearest)continue;
                Vector2 d=new Vector2(x+.5f,y+.5f)-origin;
                float lx=(d.x*ay.y-d.y*ay.x)/det,ly=(ax.x*d.y-ax.y*d.x)/det;
                if(renderer.flipX)lx=-lx;if(renderer.flipY)ly=-ly;
                int tx=Mathf.FloorToInt(rect.x+lx*sprite.pixelsPerUnit+sprite.pivot.x);
                int ty=Mathf.FloorToInt(rect.y+ly*sprite.pixelsPerUnit+sprite.pivot.y);
                if(tx<tr.xMin||tx>=tr.xMax||ty<tr.yMin||ty>=tr.yMax)continue;
                if(pixels[ty*texture.width+tx].a<129)continue;
                found=true;nearest=distance;if(nearest==0)return 0;
            }
            return found ? Mathf.Sqrt(nearest) : float.PositiveInfinity;
        }
        internal static float NoticeSilhouetteTop(SpriteRenderer renderer)
        {
            var sprite=renderer.sprite;
            NoticeSilhouetteDistance(renderer,new Rect(0,0,Screen.width,Screen.height),1f);
            var pixels=NoticeAlpha[sprite.texture];
            Rect tr=sprite.textureRect;
            for(int y=(int)tr.yMax-1;y>=(int)tr.yMin;y--)
                for(int x=(int)tr.xMin;x<(int)tr.xMax;x++)
                    if(pixels[y*sprite.texture.width+x].a>=129)
                    {
                        float localY=(y+.5f-sprite.rect.y-sprite.pivot.y)/sprite.pixelsPerUnit;
                        return Camera.main.WorldToScreenPoint(renderer.transform.TransformPoint(new Vector3(0,localY))).y;
                    }
            return Camera.main.WorldToScreenPoint(renderer.bounds.max).y;
        }
        internal static bool ScoutNoticeBelongsTo(Unit target, Vector2 position, Vector2 halfSize, bool allowOwnOverlap = false)
        {
            Vector2 a=RectTransformUtility.WorldToScreenPoint(null,Root.TransformPoint(position-halfSize));
            Vector2 b=RectTransformUtility.WorldToScreenPoint(null,Root.TransformPoint(position+halfSize));
            Rect box=Rect.MinMaxRect(a.x,a.y,b.x,b.y);
            if(target.IsEnemy ? box.xMin<Screen.width*.5f+16f : box.xMax>Screen.width*.5f-16f)return false;
            var own=CardMotion.ViewOf(target)?.StageProxy?.Frames.Renderer;
            if(own==null)return false;
            float distance=NoticeSilhouetteDistance(own,box,60f);
            if(float.IsPositiveInfinity(distance) || (!allowOwnOverlap && distance==0f))return false;
            foreach(var card in Cards())
            {
                if(card?.BoundUnit==null||card.BoundUnit==target||!card.BoundUnit.isActive||!card.BoundUnit.IsOnField)continue;
                var renderer=card.StageProxy?.Frames.Renderer;if(renderer==null)continue;
                float other=NoticeSilhouetteDistance(renderer,box,Mathf.Max(8f,distance)+1f);
                if(other<8f||other<=distance)return false;
            }
            return true;
        }
        private static int _recipientFrame=-1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 실패한 검사 표본만 진단한다. 회피 판정·배치에는 관여하지 않는다.
        internal static string DescribeNoticeCollision(Rect box, DamagePopup ignore)
        {
            var details = new List<string>();
            for (int i = 0; i < HudObstacles.Count; i++)
                if (box.Overlaps(HudObstacles[i])) details.Add($"cachedObstacle[{i}]={HudObstacles[i]}; source={HudObstacleSources[i]}");
            void ScreenObstacle(string name, Rect screen)
            {
                if (screen.width <= 0 || screen.height <= 0) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(Root, screen.min, null, out Vector2 a);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(Root, screen.max, null, out Vector2 b);
                Rect local = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
                if (box.Overlaps(local)) details.Add($"{name}: local={local}; screen={screen}");
            }
            foreach (var card in Cards())
            {
                if (card == null) continue;
                var renderer = card.PortraitRenderer;
                string key = $"unit={card.BoundUnit?.ID}; card={card.name}; renderer={renderer?.name}/{(renderer is null ? (ulong?)null : EntityId.ToULong(renderer.GetEntityId()))}; sprite={renderer?.sprite?.name}";
                for (int i = 0; i < HudObstacles.Count; i++)
                    if (box.Overlaps(HudObstacles[i]) && HudObstacleSources[i].StartsWith(key))
                        details.Add($"current {key}: focusScreen={card.PortraitFocusScreenRect(Camera.main)}; authoredScreen={AuthoredFaceScreenRect(card.BoundUnit)}");
                ScreenObstacle(key + "/hud", card.HudScreenRect(Camera.main));
                ScreenObstacle(key + "/orb", card.StageHudOrbScreenRect(Camera.main));
                ScreenObstacle(key + "/resource", card.ResourceBadgeScreenRect(Camera.main));
                Rect face = card.PortraitFocusScreenRect(Camera.main);
                if (card.StageProxy == null) face.yMin = Mathf.Lerp(face.yMin, face.yMax, .55f);
                ScreenObstacle(key + "/focusFace", face);
                ScreenObstacle(key + "/authoredFace", AuthoredFaceScreenRect(card.BoundUnit));
            }
            void UiObstacle(RectTransform rect)
            {
                if (rect == null || !rect.gameObject.activeInHierarchy) return;
                rect.GetWorldCorners(Corners);
                Vector2 a = RectTransformUtility.WorldToScreenPoint(null, Corners[0]);
                Vector2 b = RectTransformUtility.WorldToScreenPoint(null, Corners[2]);
                ScreenObstacle("ui=" + rect.name, Rect.MinMaxRect(a.x, a.y, b.x, b.y));
            }
            UiObstacle(_actionQueue); UiObstacle(_featureBanner); UiObstacle(_stageDamageMeter);
            foreach (var rect in QueueRects)
                if (rect != null && rect.name == "InsertedAction" &&
                    (rect.GetComponent<CanvasGroup>() == null || rect.GetComponent<CanvasGroup>().alpha > .02f)) UiObstacle(rect);
            foreach (var visual in Object.FindObjectsByType<StageSummonVisual>(FindObjectsSortMode.None))
            {
                var renderer = visual.Renderer;
                if (!visual.IsSwarm || renderer == null || !renderer.enabled || renderer.color.a <= .1f) continue;
                Bounds bounds = renderer.bounds;
                Vector2 a = Camera.main.WorldToScreenPoint(bounds.min), b = Camera.main.WorldToScreenPoint(bounds.max);
                ScreenObstacle($"swarm owner={visual.Owner.ID}; renderer={renderer.name}/{EntityId.ToULong(renderer.GetEntityId())}; sprite={renderer.sprite?.name}; pose={visual.Pose}",
                    Rect.MinMaxRect(a.x, a.y, b.x, b.y));
            }
            details.Add(DamagePopup.DescribeRoomCollision(box, ignore));
            return string.Join("\n", details);
        }
#endif
        private static Rect AuthoredFaceScreenRect(Unit target)
        {
            Camera camera=Camera.main;
            if(target==null||camera==null)return default;
            Vector4 face=VfxSpace.PortraitFaceWorldRect(target);
            if(face.z<=face.x||face.w<=face.y)return default;
            Vector3 a=camera.WorldToScreenPoint(new Vector3(face.x,face.y,0f));
            Vector3 b=camera.WorldToScreenPoint(new Vector3(face.z,face.w,0f));
            return Rect.MinMaxRect(Mathf.Min(a.x,b.x)-8f,Mathf.Min(a.y,b.y)-8f,
                Mathf.Max(a.x,b.x)+8f,Mathf.Max(a.y,b.y)+8f);
        }
        internal static bool OverlapsAuthoredFace(Unit target,Rect box)
        {
            Rect screen=AuthoredFaceScreenRect(target);
            if(screen.width<=0f)return false;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Root,screen.min,null,out Vector2 min);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Root,screen.max,null,out Vector2 max);
            return box.Overlaps(Rect.MinMaxRect(min.x,min.y,max.x,max.y));
        }
        private static readonly List<(Unit unit,Rect body)> RecipientBodies=new();
        /// <summary>수신자 몸통보다 이웃 몸통에 가까운 빈 공간에는 숫자를 보내지 않는다.</summary>
        internal static bool BelongsTo(Unit target,Vector2 position)
        {
            if(_recipientFrame!=Time.frameCount)
            {
                _recipientFrame=Time.frameCount;RecipientBodies.Clear();
                foreach(var card in Cards())
                {
                    Unit unit=card?.BoundUnit;
                    if(unit==null||!unit.isActive||!unit.IsOnField)continue;
                    Rect portrait=card.PortraitFocusScreenRect(Camera.main),hud=card.HudScreenRect(Camera.main);
                    Vector2 minScreen=new(portrait.xMin,hud.yMax);
                    Vector2 maxScreen=new(portrait.xMax,Mathf.Max(hud.yMax,Mathf.Lerp(portrait.yMin,portrait.yMax,.55f)));
                    if (card.StageProxy != null)
                    {
                        Bounds lower = card.StageProxy.LowerWorldBounds;
                        minScreen = Camera.main.WorldToScreenPoint(lower.min);
                        maxScreen = Camera.main.WorldToScreenPoint(lower.max);
                    }
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(Root,minScreen,null,out Vector2 min);
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(Root,maxScreen,null,out Vector2 max);
                    RecipientBodies.Add((unit,Rect.MinMaxRect(min.x,min.y,max.x,max.y)));
                }
            }
            float own=float.PositiveInfinity,nearest=float.PositiveInfinity;
            foreach(var recipient in RecipientBodies)
            {
                if(recipient.unit.IsEnemy!=target.IsEnemy)continue;
                Rect body=recipient.body;
                float dx=Mathf.Max(body.xMin-position.x,0f,position.x-body.xMax);
                float dy=Mathf.Max(body.yMin-position.y,0f,position.y-body.yMax);
                float distance=dx*dx+dy*dy+(body.center-position).sqrMagnitude*.001f;
                if(recipient.unit==target)own=distance;
                nearest=Mathf.Min(nearest,distance);
            }
            return float.IsPositiveInfinity(own)||own<=nearest+.01f;
        }
        private static void AddObstacle(Rect screen)
        {
            if (screen.width <= 0 || screen.height <= 0) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Root, screen.min, null, out Vector2 min);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Root, screen.max, null, out Vector2 max);
            HudObstacles.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
            if(!_portraitObstacle) UiOnlyObstacles.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HudObstacleSources.Add(_obstacleSource + "; screen=" + screen);
#endif
        }
        private static void AddUiObstacle(RectTransform rect)
        {
            rect.GetWorldCorners(Corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(null, Corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(null, Corners[2]);
            AddObstacle(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
        }

        public static Vector2 Clamp(Vector2 position, Vector2 halfSize)
        {
            Rect r = Root.rect;
            // 행동 순서·피해 기록·하단 명령 리본을 피하는 전장 영역.
            position.x = Mathf.Clamp(position.x, r.xMin + 150 + halfSize.x, r.xMax - 236 - halfSize.x);
            position.y = Mathf.Clamp(position.y, r.yMin + 154 + halfSize.y, r.yMax - 108 - halfSize.y);
            return position;
        }
    }
}
