using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Entities;
using Entities.Status;
using Managers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;

namespace Effects
{
    /// <summary>성공한 부여만 머리 위에 알린다. 동일 이름은 합치고 한 유닛에 세 줄만 표시한다.</summary>
    [DefaultExecutionOrder(5000)]
    public sealed class StatusPopup : MonoBehaviour
    {
        private sealed class Notice
        {
            public Unit Target; public string Name; public Sprite Icon; public Color Accent;
            public string StateKey;
            public bool Refresh; public float QueuedAt;
        }
        private static StatusPopup _instance;
        private Material _labelMaterial;
        private Material _stageLabelMaterial;
        private TextMeshProUGUI _stageMeasure;
        private static bool IsStage => Managers.Stage.VisualModeState.Current == Managers.Stage.VisualMode.Stage;
        private readonly List<Notice> _pending = new();
        private readonly List<Entry> _live = new();
        private sealed class Entry
        {
            public Notice Notice; public RectTransform Rect; public CanvasGroup Group;
            public TextMeshProUGUI Label; public UnityEngine.UI.Image Backing; public float Age; public int Slot; public Vector2 Anchor;
            /// <summary>대상이 움직여 이웃 알림과 겹치게 됐을 때만 늘어나는 추가 상승. 줄지 않으므로 흔들리지 않는다.</summary>
            public float Lift, LiftTarget;
            public float Side;
            public float Width => Rect.sizeDelta.x;
        }
        private const float Life=1.35f, RowStep=34f, BaseRise=12f, RisePerSecond=0f, BoxHeight=44f;
        /// <summary>글자 높이(22)에 위아래 여유를 더한 실제 점유 높이. 44px 상자의 빈 여백끼리는 겹쳐도 된다.</summary>
        private const float ClearHeight=34f;
        private const float MaxLift=RowStep;
        /// <summary>생성·갱신·충돌 검사가 모두 쓰는 한 가지 좌표 규약. 상단 경계 클램프까지 적용한 실제 자리다.</summary>
        private static Vector2 Place(Vector2 anchor,int slot,float age,float lift,float width)
            => CombatFeedbackSurface.Clamp(anchor+new Vector2(0,(IsStage ? 0f : BaseRise)+slot*RowStep+lift+RisePerSecond*age),new Vector2(width*.5f+2,BoxHeight*.5f));
        private static Vector2 Place(Entry e,float age) => Place(e.Anchor,e.Slot,age,e.Lift,e.Width);
        private static bool Overlaps(Vector2 a,float aWidth,Vector2 b,float bWidth)
            => Mathf.Abs(a.x-b.x)<(aWidth+bWidth)*.5f && Mathf.Abs(a.y-b.y)<ClearHeight;
        public static void Show(Unit target, UnitStatus status, bool refresh)
        {
            if (status == null || status.IsBattleRule) return;
            if (Codes.Restored.OdysseyEnemyTrait.DisplayCount(status) == 0) return;
            if (target?.ID == 13090 && status.Key == "odyssey_trait" && refresh) return;
            // 맹독 글자는 일반 알림 큐 대신 실제 거품 시작과 함께 띄운다.
            if (Vfx.StatusAffectedVfx.PairsPoisonNotice(status)) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 검증 fixture는 전투 판정에만 쓰며 출시 화면의 상태 알림으로 노출하지 않는다.
            if(status.Key?.StartsWith("verify_",System.StringComparison.Ordinal)==true) return;
#endif
            Color accent = StatusIcons.FrameKind(status) switch
            {
                StatusFrameKind.Beneficial => new Color(.17f,.51f,.47f),
                StatusFrameKind.Control => new Color(.52f,.35f,.65f),
                StatusFrameKind.Harmful => new Color(.71f,.31f,.40f),
                _ => UITheme.AccentDim
            };
            if (StatusIcons.OdysseyCharge(status)) accent = StatusIcons.ChargeWarning;
            Enqueue(target,status.StatusName,StatusIcons.For(status),accent, Codes.Restored.OdysseyEnemyTrait.DisplayCount(status) >= 0 ? false : refresh,
                Codes.Restored.OdysseyEnemyTrait.DisplayCount(status) >= 0 || StatusIcons.OdysseyCharge(status) ? status.Key : null);
        }
        internal static void ShowPoison(Unit target, bool refresh)
        {
            if (target==null || !target.isActive || !target.IsOnField ||
                GameManager.Instance?.gameState!=BaseEnums.GameState.RoundInProgress) return;
            var view=Vfx.CardMotion.ViewOf(target);
            if(view==null || !view.gameObject.activeInHierarchy || view.PortraitRenderer==null || view.PortraitRenderer.sprite==null)return;
            DamagePopup.ShowPoison(target,refresh);
        }
        public static void ShowElement(Unit target, BaseEnums.UnitElement element, bool refresh)
            => Enqueue(target, UnitInfoText.ElementName(element.ToString()) + " 원소 부여",
                StatusIcons.Element(element), Color.Lerp(Effects.Vfx.ElementPalette.ColorFor(element.ToString()),UITheme.TextPrimary,.42f), refresh);
        /// <summary>상태를 만들지 않고 실제 경호 개입의 주체만 알린다. 다른 상태 알림과 동일한 충돌 회피를 쓴다.</summary>
        public static void ShowHitWard(Unit target, int remaining)
            => Enqueue(target, $"타수 방호 {remaining}", StatusIcons.Get(StatusGlyph.Defense), UITheme.TextPrimary, false);
        public static void ShowBattleEnrage(Unit target)
            => Enqueue(target, "적이 격앙했다", StatusIcons.Get(StatusGlyph.Mark), UITheme.AccentDim, false);
        public static void ShowGuard(Unit protector)
            => Enqueue(protector,"경호",UILineIcons.Get(UIIcon.Shield),UITheme.AccentDim,false);
        public static void ShowToughnessBreak(Unit target)
        {
            // 스킬라의 머리 소실은 격파 원인과 수 변화를 한 줄로 알린다.
            if (target?.ID == 13090 && target.ActivePassiveCodes.OfType<Codes.Restored.OdysseyEnemyTrait>().Any(t => t.Heads > 1)) return;
            Enqueue(target, "강인도 격파", StatusIcons.Get(StatusGlyph.Defense), UITheme.AccentDim, false);
        }
        public static void ShowScyllaHeadLost(Unit target, int previous, int remaining)
            => Enqueue(target, $"머리가 떨어졌다 · {previous}→{remaining}", StatusIcons.Get(StatusGlyph.Mark), UITheme.AccentDim, false, "odyssey_trait");
        public static void ShowOdysseyRebirth(Unit target)
            => Enqueue(target, $"부활 · 남은 목숨 {target.LivesRemaining}", StatusIcons.Get(StatusGlyph.Heal),
                UITheme.AccentDim, false, Codes.Restored.OdysseyEnemyTrait.LivesKey);
        public static void ShowLegionCollapse(Unit target)
            => Enqueue(target, "군단 붕괴", StatusIcons.Get(StatusGlyph.Defense), UITheme.AccentDim, false);
        public static void ShowOdysseyChargeInterrupted(Unit target)
            => Enqueue(target, target.ID == 11145 ? "노래 중단" : "압살 중단", StatusIcons.Get(StatusGlyph.Focus), StatusIcons.ChargeWarning, false, "restored_charge");
        private static void Enqueue(Unit target, string name, Sprite icon, Color accent, bool refresh, string stateKey = null)
        {
            // 독립 카드가 없는 피격 불가 소환수의 같은 오라는 주인 주변에서 한 번만 알린다.
            // 상태 적용·효과 귀속은 소환수에 그대로 두고 표시 대상만 공유한다.
            if (target != null && target.isActive && target.IsSummon && target.IsUntargetable && target.SummonOwner != null)
                target = target.SummonOwner;
            if(target==null || !target.isActive || !target.IsOnField || string.IsNullOrWhiteSpace(name) ||
                GameManager.Instance == null || GameManager.Instance.gameState!=BaseEnums.GameState.RoundInProgress) return;
            if (_instance == null) _instance=CombatFeedbackSurface.Root.gameObject.AddComponent<StatusPopup>();
            // 오디세이의 가변 수치만 같은 표식의 줄을 갱신해 이전 수치를 남기지 않는다.
            var same=_instance._live.FirstOrDefault(e=>e.Notice.Target==target &&
                (stateKey != null ? e.Notice.StateKey == stateKey : e.Notice.Name==name));
            if(same!=null && stateKey!=null && same.Notice.Name!=name)
            { same.Notice.Name=name; same.Notice.QueuedAt=Vfx.VfxTiming.ReadableTime; same.Age=0; }
            if(same!=null) { same.Notice.Refresh |= refresh; FitLabel(same); return; }
            var queued=_instance._pending.FirstOrDefault(e=>e.Target==target &&
                (stateKey != null ? e.StateKey == stateKey : e.Name==name));
            if(queued!=null)
            {
                if(stateKey!=null) {queued.Name=name;queued.QueuedAt=Vfx.VfxTiming.ReadableTime;}
                queued.Refresh |= refresh;return;
            }
            if(_instance._pending.Count>=48) _instance._pending.RemoveAt(0);
            _instance._pending.Add(new Notice{Target=target,Name=name,StateKey=stateKey,Icon=icon,Accent=accent,Refresh=refresh,QueuedAt=Vfx.VfxTiming.ReadableTime});
        }
        private static bool OdysseyNotice(Notice n) => n.StateKey == "odyssey_trait" || n.StateKey == Codes.Restored.OdysseyEnemyTrait.LivesKey ||
            n.StateKey == "restored_charge" || n.Name == "노래 준비 · 다음 차례 광역" || n.Name == "압살 준비 · 다음 차례 광역";
        // 한 대상의 혼합 스택은 공용 알림의 중심을 공유한다. 단독 알림의 옆자리 회피는 유지한다.
        private bool CenteredStageStack(Unit target) => IsStage &&
            _live.Count(e=>e.Notice.Target==target)+_pending.Count(n=>n.Target==target)>1 &&
            (_live.Any(e=>e.Notice.Target==target && OdysseyNotice(e.Notice)) ||
             _pending.Any(n=>n.Target==target && OdysseyNotice(n)));
        // 밀집 정찰병만 실루엣 근처에서 회피한다. 다른 테마·아군·Card 경로는 유지한다.
        private static bool LocalScout(Unit target) => IsStage && target?.ID == 11143 &&
            Vfx.CardMotion.ViewOf(target)?.StageProxy != null;
        private Vector2 ScoutAnchor(Unit target, float width, int rows, out bool portraitOverlap, Rect? content = null)
        {
            portraitOverlap=false;
            Rect footprint=content ?? new Rect(-width*.5f,-12f,width,24f);
            Vector2 origin=CombatFeedbackSurface.Position(target,true);
            var bounds=Vfx.CardMotion.ViewOf(target).StageProxy.VisibleHeadWorldBounds;
            Vector2 a=Camera.main.WorldToScreenPoint(bounds.min), b=Camera.main.WorldToScreenPoint(bounds.max);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CombatFeedbackSurface.Root,a,null,out Vector2 min);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CombatFeedbackSurface.Root,b,null,out Vector2 max);
            var silhouette=Vfx.CardMotion.ViewOf(target).StageProxy.Frames.Renderer.bounds;
            Vector2 leftScreen=Camera.main.WorldToScreenPoint(silhouette.min), rightScreen=Camera.main.WorldToScreenPoint(silhouette.max);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CombatFeedbackSurface.Root,leftScreen,null,out Vector2 silhouetteMin);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CombatFeedbackSurface.Root,rightScreen,null,out Vector2 silhouetteMax);
            min.x=silhouetteMin.x; max.x=silhouetteMax.x;
            // -70 쪽은 갓 왼쪽에 오른쪽 끝을 맞춘다. 스택의 모든 줄은 중심을 공유한다.
            var column=GridManager.Instance.enemyList.Where(u=>u!=null && u.isActive && u.IsOnField &&
                u.currentCell.xPos==target.currentCell.xPos).OrderBy(u=>u.currentCell.yPos).ToList();
            bool left=column.Count>=3 && column.IndexOf(target)%2==1;
            // 프레임 사각형의 투명 여백을 걷어 갓 왼쪽 윤곽에 붙인다(1920 기준).
            float leftX=min.x-width*.5f+75f, rightX=max.x+width*.5f+6f;
            float[] localXs=new[]{origin.x,origin.x+12f,origin.x-12f,origin.x+24f,origin.x-24f,origin.x+36f,origin.x-36f};
            float[] xs=left ? new[]{leftX}.Concat(localXs).Concat(new[]{rightX}).ToArray() : localXs.Concat(new[]{rightX,leftX}).ToArray();
            foreach(float x in xs) foreach(float dyOffset in new[]{0f,-8f,-12f,-16f,8f,16f,RowStep})
            {
                Vector2 candidate=new(x,origin.y+(x==leftX ? -2f*RowStep : 0f)+dyOffset);
                bool room=true;
                for(int slot=0;slot<rows;slot++)
                {
                    Vector2 placed=Place(candidate,slot,0,0,width);
                    float dx=Mathf.Max(min.x-(placed.x+width*.5f),0,placed.x-width*.5f-max.x);
                    float dy=Mathf.Max(min.y-(placed.y+ClearHeight*.5f),0,placed.y-ClearHeight*.5f-max.y);
                    if(dx*dx+dy*dy>60f*60f ||
                        !CombatFeedbackSurface.ScoutNoticeBelongsTo(target,placed+footprint.center,footprint.size*.5f) ||
                        !CombatFeedbackSurface.NoticeHasRoom(placed,new Vector2(width*.5f,ClearHeight*.5f),allowPortraitOverlap:true) ||
                        _live.Any(e=>e.Notice.Target!=target &&
                            Mathf.Abs(e.Rect.anchoredPosition.x-placed.x)<(e.Width+width)*.5f+20f &&
                            Mathf.Abs(e.Rect.anchoredPosition.y-placed.y)<ClearHeight+20f)) {room=false;break;}
                }
                if(room)return candidate;
            }
            // 빈 후보가 없으면 불투명 갓 꼭대기 아래 20~40px에서 받침판까지 함께 검사한다.
            portraitOverlap=true;
            float top=CombatFeedbackSurface.NoticeSilhouetteTop(Vfx.CardMotion.ViewOf(target).StageProxy.Frames.Renderer);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CombatFeedbackSurface.Root,new Vector2(0,top),null,out Vector2 headTop);
            Vector2 fallback=new((min.x+max.x)*.5f-footprint.center.x,headTop.y-30f-(rows-1)*RowStep-footprint.center.y);
            foreach(float depth in new[]{30f,20f,40f})
            foreach(float shift in new[]{0f,-12f,12f,-24f,24f,-36f,36f,-48f,48f,-60f,60f,-72f,72f,-84f,84f,-96f,96f})
            {
                Vector2 candidate=new(fallback.x+shift,headTop.y-depth-(rows-1)*RowStep-footprint.center.y);
                bool room=true;
                for(int slot=0;slot<rows;slot++)
                    if(!CombatFeedbackSurface.ScoutNoticeBelongsTo(target,Place(candidate,slot,0,0,width)+footprint.center,
                        footprint.size*.5f+new Vector2(10f,4f),allowOwnOverlap:true)) {room=false;break;}
                if(room)return candidate;
            }
            // 꼭대기 띠가 타 원화에 막히면 기존 Fix4 머리 위치를 보존한다.
            return new Vector2((min.x+max.x)*.5f,(min.y+max.y)*.5f-(rows-1)*RowStep*.5f);
        }
        private static Rect ScoutContentBounds(Entry e)
        {
            e.Label.ForceMeshUpdate();
            Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity),max=new(float.NegativeInfinity,float.NegativeInfinity);
            foreach(var glyph in e.Label.textInfo.characterInfo.Take(e.Label.textInfo.characterCount).Where(c=>c.isVisible))
            {
                min=Vector2.Min(min,e.Rect.InverseTransformPoint(e.Label.transform.TransformPoint(glyph.bottomLeft)));
                max=Vector2.Max(max,e.Rect.InverseTransformPoint(e.Label.transform.TransformPoint(glyph.topRight)));
            }
            var icon=(RectTransform)e.Rect.Find("StatusGlyph");
            var corners=new Vector3[4];icon.GetWorldCorners(corners);
            foreach(var corner in corners)
            { Vector2 point=e.Rect.InverseTransformPoint(corner);min=Vector2.Min(min,point);max=Vector2.Max(max,point); }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        private static void UpdateScoutBacking(Entry e,bool visible)
        {
            if(e.Backing==null)
            {
                e.Backing=UIBuild.Solid("ScoutNoticeBacking",e.Rect,new Color(1f,1f,1f,.85f));
                e.Backing.sprite=UIShapes.RoundedRect(16,Color.white);
                e.Backing.type=UnityEngine.UI.Image.Type.Sliced;
                e.Backing.raycastTarget=false;
                e.Backing.transform.SetAsFirstSibling();
            }
            e.Backing.gameObject.SetActive(visible);
            if(!visible)return;
            Rect content=ScoutContentBounds(e);
            Vector2 min=content.min,max=content.max;
            e.Backing.rectTransform.anchorMin=e.Backing.rectTransform.anchorMax=new Vector2(.5f,.5f);
            e.Backing.rectTransform.pivot=new Vector2(.5f,.5f);
            e.Backing.rectTransform.anchoredPosition=(min+max)*.5f;
            e.Backing.rectTransform.sizeDelta=max-min+new Vector2(20f,8f);
        }
        private static float NoticeWidth(Notice n) => OdysseyNotice(n) ? 420f : 236f;
        private static string Label(Notice n) => n.Name + (n.Refresh ? " · 갱신" : "");
        private void LateUpdate()
        {
            if(GameManager.Instance==null || GameManager.Instance.gameState!=BaseEnums.GameState.RoundInProgress)
            { Clear(); return; }
            if(Time.timeScale<=0) {foreach(var pending in _pending)pending.QueuedAt+=Vfx.VfxTiming.ReadableDeltaTime; return;}
            for(int i=_live.Count-1;i>=0;i--)
            {
                Entry e=_live[i]; e.Age+=Vfx.VfxTiming.ReadableDeltaTime;
                if(e.Age>=Life || e.Notice.Target==null || !e.Notice.Target.isActive)
                {Destroy(e.Rect.gameObject);_live.RemoveAt(i);continue;}
            }
            // 생성 순서대로 자리를 잡는다. 대상 카드가 돌진·재배치로 움직여 앞선 알림과 겹치게 되면
            // 뒤 알림만 한 줄 높이까지 부드럽게 더 올린다. 생성 시 검사는 정지한 대상만 보장하기 때문이다.
            for(int i=0;i<_live.Count;i++)
            {
                Entry e=_live[i];
                bool centeredStack=CenteredStageStack(e.Notice.Target);
                bool localScout=LocalScout(e.Notice.Target);
                if(centeredStack || localScout)e.Side=0f;
                e.Anchor=CombatFeedbackSurface.Position(e.Notice.Target,true)+Vector2.right*e.Side;
                if(localScout)
                {
                    var stack=_live.Where(other=>other.Notice.Target==e.Notice.Target).ToList();
                    Rect footprint=ScoutContentBounds(stack[0]);
                    foreach(var other in stack.Skip(1))
                    { Rect box=ScoutContentBounds(other);footprint=Rect.MinMaxRect(Mathf.Min(footprint.xMin,box.xMin),Mathf.Min(footprint.yMin,box.yMin),Mathf.Max(footprint.xMax,box.xMax),Mathf.Max(footprint.yMax,box.yMax)); }
                    e.Anchor=ScoutAnchor(e.Notice.Target,stack.Max(other=>other.Width),stack.Max(other=>other.Slot)+1,out bool portraitOverlap,footprint);
                    e.Label.color=UITheme.TextPrimary;
                    UpdateScoutBacking(e,portraitOverlap);
                    e.Lift=e.LiftTarget=0f;
                }
                if(IsStage && !localScout && !centeredStack && e.Notice.Target.ID != 13090 && OdysseyNotice(e.Notice) &&
                    !CombatFeedbackSurface.NoticeHasRoom(Place(e,e.Age),new Vector2(e.Width*.5f,ClearHeight*.5f)))
                {
                    Vector2 origin=CombatFeedbackSurface.Position(e.Notice.Target,true);
                    for(int step=0;step<=20;step++)
                    {
                        float shift=step==0 ? 0f : ((step+1)/2)*48f*(step%2==1 ? 1f : -1f);
                        Vector2 candidate=origin+Vector2.right*shift;
                        Vector2 placed=Place(candidate,e.Slot,e.Age,e.Lift,e.Width);
                        if(!CombatFeedbackSurface.NoticeHasRoom(placed,new Vector2(e.Width*.5f,ClearHeight*.5f)) ||
                            _live.Any(other=>other!=e && Overlaps(other.Rect.anchoredPosition,other.Width,placed,e.Width))) continue;
                        e.Side=shift;e.Anchor=candidate;break;
                    }
                }
                Vector2 desired=Place(e.Anchor,e.Slot,e.Age,e.LiftTarget,e.Width);
                for(int j=0;!localScout && j<i;j++)
                {
                    Entry other=_live[j];
                    Vector2 placed=other.Rect.anchoredPosition;
                    if(!Overlaps(placed,other.Width,desired,e.Width) || desired.y<placed.y) continue;
                    e.LiftTarget=Mathf.Min(MaxLift,e.LiftTarget+placed.y+ClearHeight-desired.y);
                    desired=Place(e.Anchor,e.Slot,e.Age,e.LiftTarget,e.Width);
                }
                e.Lift=Mathf.MoveTowards(e.Lift,e.LiftTarget,RowStep*6*Vfx.VfxTiming.ReadableDeltaTime);
                e.Rect.anchoredPosition=Place(e,e.Age);
                if(IsStage && !localScout)
                {
                    Vector2 half = new(e.Width*.5f+4,ClearHeight*.5f+4);
                    bool Room(Vector2 p) => CombatFeedbackSurface.StageLabelHasRoom(p,half) &&
                        !_live.Any(other=>other!=e && other.Group.alpha>.01f && Overlaps(other.Rect.anchoredPosition,other.Width,p,e.Width));
                    if(!Room(e.Rect.anchoredPosition))
                    {
                        Vector2 origin=CombatFeedbackSurface.Position(e.Notice.Target,true);
                        bool found=false;
                        for(int row=0;row<9 && !found;row++)
                        for(int column=0;column<25;column++)
                        {
                            float dx=column==0?0:((column+1)/2)*32f*(column%2==1?1:-1);
                            float dy=row==0?0:((row+1)/2)*40f*(row%2==1?1:-1);
                            Vector2 candidate=CombatFeedbackSurface.Clamp(origin+new Vector2(dx,dy),half);
                            if(!Room(candidate)) continue;
                            e.Rect.anchoredPosition=candidate;
                            e.Side=candidate.x-origin.x;e.Lift=e.LiftTarget=candidate.y-origin.y-e.Slot*RowStep;
                            found=true;break;
                        }
                    }
                }
                // 뒤늦은 추가타 숫자가 들어오면 알림 시간을 보존하고 빈 줄에서 다시 읽히게 한다.
                if (!localScout && !(OdysseyNotice(e.Notice) ? CombatFeedbackSurface.NoticeHasRoom(e.Rect.anchoredPosition,new Vector2(e.Width*.5f,ClearHeight*.5f)) :
                    DamagePopup.HasRoom(e.Rect.anchoredPosition,new Vector2(e.Width*.5f,ClearHeight*.5f))) &&
                    Vfx.VfxTiming.ReadableTime-e.Notice.QueuedAt<8f) e.Age-=Vfx.VfxTiming.ReadableDeltaTime;
                e.Group.alpha=(localScout || CombatFeedbackSurface.NoticeHasRoom(e.Rect.anchoredPosition, new Vector2(e.Width * .5f, ClearHeight * .5f))) ? Mathf.Min(Mathf.Clamp01(e.Age/.10f),Mathf.Clamp01((Life-e.Age)/.30f)) : 0;
                if(IsStage && !localScout && !CombatFeedbackSurface.StageLabelHasRoom(e.Rect.anchoredPosition,new Vector2(e.Width*.5f+4,ClearHeight*.5f+4))) e.Group.alpha=0;
                e.Rect.localScale=Vector3.one * (1 + .05f*(1-Mathf.Clamp01(e.Age/.12f)));
            }
            for(int i=0;i<_pending.Count;)
            {
                Notice n=_pending[i];
                if(n.Target==null || !n.Target.isActive || Vfx.VfxTiming.ReadableTime-n.QueuedAt>8) {_pending.RemoveAt(i);continue;}
                var slots=_live.Where(e=>e.Notice.Target==n.Target).Select(e=>e.Slot).ToList();
                if(slots.Count>=3 || _live.Count>=24){i++;continue;}
                // 대각 진형에서는 이웃 카드의 알림 줄이 같은 높이에 와 글자가 겹쳤다(960 실화면).
                // 한 유닛 세 줄 제한은 그대로 두고, 이미 떠 있는 알림과 겹치는 자리만 위로 건너뛴다.
                // 상단 경계·이웃 얼굴·정보판 때문에 빈 자리가 없으면 옆으로 보내지 않고 큐에서 차례를 기다린다.
                Vector2 anchor=CombatFeedbackSurface.Position(n.Target,true);
                float width=EstimateWidth(n);
                int slot=0;
                if(LocalScout(n.Target))
                {
                    while(slots.Contains(slot))slot++;
                    float stackWidth=Mathf.Max(width,_live.Where(e=>e.Notice.Target==n.Target).Select(e=>e.Width).DefaultIfEmpty(0f).Max());
                    Spawn(n,slot,ScoutAnchor(n.Target,stackWidth,slot+1,out _));_pending.RemoveAt(i);continue;
                }
                // 스킬라 상태도 공용 줄과 같은 중심 기준으로 머리 → 부활 순서. 숫자가 지나갈 때까지 보존한다.
                if (IsStage && n.Target.ID == 13090 && OdysseyNotice(n))
                {
                    slot=n.StateKey == "odyssey_trait" ? 1 : 0;
                    if(slots.Contains(slot) || CollidesWithLive(anchor,slot,width)) { i++; continue; }
                    Spawn(n,slot,anchor); _pending.RemoveAt(i); continue;
                }
                while(slot<MaxSlot && (slots.Contains(slot) || CollidesWithLive(anchor,slot,width))) slot++;
                float side=0f;
                if (IsStage && !CenteredStageStack(n.Target) && slot>=MaxSlot)
                {
                    // SD의 이웃 머리 때문에 세 줄이 모두 막히면 같은 높이의 가까운 옆 여백을 쓴다.
                    foreach (float shift in new[] { 24f, -24f, 48f, -48f, 72f, -72f, 96f, -96f, 144f, -144f, 192f, -192f, 240f, -240f, 288f, -288f, 336f, -336f, 384f, -384f, 432f, -432f, 480f, -480f })
                    {
                        Vector2 candidate=anchor+Vector2.right*shift;
                        slot=0;
                        while(slot<MaxSlot && (slots.Contains(slot) || CollidesWithLive(candidate,slot,width))) slot++;
                        if(slot>=MaxSlot)continue;
                        side=shift;anchor=candidate;break;
                    }
                }
                if(slot>=MaxSlot){i++;continue;}
                Spawn(n,slot,anchor,side);_pending.RemoveAt(i);
            }
        }
        /// <summary>대상 머리 위 세 줄 범위만 쓴다. 위 행의 다른 캐릭터까지 올라가지 않는다.</summary>
        private const int MaxSlot=3;
        // 자동 맞춤된 기존 글자의 크기로 새 알림 폭을 추측하지 않는다. 최대 폭을 미리 확보한다.
        private float EstimateWidth(Notice n)
        {
            if (!IsStage && !OdysseyNotice(n)) return 236f;
            if (_stageMeasure == null)
            {
                _stageMeasure=UIBuild.Text("StatusMeasure",transform,"",22,UITheme.TextPrimary);
                _stageMeasure.fontStyle=FontStyles.Bold;_stageMeasure.enabled=false;
            }
            return Mathf.Clamp(_stageMeasure.GetPreferredValues(Label(n)).x+62f,128f,NoticeWidth(n));
        }
        /// <summary>
        /// 새 알림이 떠 있는 동안의 실제 궤적을 기존 알림의 남은 궤적과 비교한다. 둘 다 같은 속도로 오르지만
        /// 위쪽이 상단 경계에 막히면 아래 알림이 따라붙으므로 시작·중간·끝 세 시점을 클램프한 자리로 본다.
        /// 같은 유닛의 알림도 상단에서 접힐 수 있어 대상을 가리지 않는다.
        /// </summary>
        private bool CollidesWithLive(Vector2 anchor,int slot,float width)
        {
            for (int k = 0; k < 3; k++)
                if (!CombatFeedbackSurface.NoticeHasRoom(Place(anchor, slot, Life * k * .5f, 0, width), new Vector2(width * .5f + 2, ClearHeight * .5f))) return true;
            foreach(Entry e in _live)
            {
                if(e.Rect==null) continue;
                float remaining=Mathf.Max(0,Life-e.Age);
                for(int k=0;k<3;k++)
                {
                    float t=remaining*k*.5f;
                    if(Overlaps(Place(e,e.Age+t),e.Width,Place(anchor,slot,t,0,width),width)) return true;
                }
            }
            return false;
        }
        private void Spawn(Notice notice,int slot,Vector2 anchor,float side=0f)
        {
            var rect=UIBuild.Container("StatusNotice",transform);
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(236,BoxHeight);
            if (IsStage && (notice.Name == "노래 준비 · 다음 차례 광역" || notice.Name == "압살 준비 · 다음 차례 광역"))
            {
                var warning = UIBuild.Solid("OdysseyWarningBacking", rect, new Color(.95f,.97f,1f,.92f));
                warning.sprite = UIShapes.RoundedRect(10, Color.white);
                warning.type = UnityEngine.UI.Image.Type.Sliced;
                warning.raycastTarget = false;
                UIBuild.Stretch(warning.rectTransform);
            }
            var icon=UIBuild.Solid("StatusGlyph",rect,notice.Accent);icon.sprite=notice.Icon;icon.raycastTarget=false;
            UIBuild.Pin(icon.rectTransform,new Vector2(0,.5f),new Vector2(24,24),new Vector2(10,0));
            icon.rectTransform.pivot=new Vector2(0,.5f);
            var text=UIBuild.Text("StatusName",rect,Label(notice),22,UITheme.TextPrimary);
            if (notice.Name == "노래 준비 · 다음 차례 광역" || notice.Name == "압살 준비 · 다음 차례 광역")
                text.color = StatusIcons.ChargeWarning;
            text.fontStyle=FontStyles.Bold;
            // 면·테두리 없이 글자에만 얇은 흰 여유를 주어 밝은 배경에서도 구분한다.
            var material=_labelMaterial;
            if(material==null) _labelMaterial=material=new Material(text.fontSharedMaterial);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth,.10f);
            material.SetColor(ShaderUtilities.ID_OutlineColor,new Color(1,1,1,.95f));
            text.fontSharedMaterial=material;
            if(IsStage)
            {
                if(_stageLabelMaterial==null)
                {
                    _stageLabelMaterial=new Material(material);
                    _stageLabelMaterial.SetColor(ShaderUtilities.ID_OutlineColor,new Color(10f/255f,16f/255f,32f/255f,.95f));
                    _stageLabelMaterial.EnableKeyword("UNDERLAY_ON");
                    _stageLabelMaterial.SetColor("_UnderlayColor",new Color(10f/255f,16f/255f,32f/255f,.7f));
                    _stageLabelMaterial.SetFloat("_UnderlaySoftness",.2f);
                }
                text.fontSharedMaterial=LocalScout(notice.Target) ? material : _stageLabelMaterial;text.color=notice.Accent;
            }
            text.overflowMode=OdysseyNotice(notice) ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            UIBuild.Stretch(text.rectTransform,44,0);text.rectTransform.offsetMax=new Vector2(-9,0);
            var group=rect.gameObject.AddComponent<CanvasGroup>();group.blocksRaycasts=false;group.alpha=0;
            var entry=new Entry{Notice=notice,Rect=rect,Group=group,Label=text,Slot=slot,Anchor=anchor,Side=side};
            FitLabel(entry);
            // 같은 프레임의 다음 알림이 (0,0)이 아닌 실제 자리와 비교하도록 생성 즉시 배치한다.
            rect.anchoredPosition=Place(entry,0);
            _live.Add(entry);
        }
        private static void FitLabel(Entry entry)
        {
            entry.Label.text=Label(entry.Notice);
            entry.Rect.sizeDelta=new Vector2(Mathf.Clamp(entry.Label.GetPreferredValues(entry.Label.text).x+62,128,NoticeWidth(entry.Notice)),BoxHeight);
        }
        private void Clear()
        {foreach(Entry e in _live)if(e.Rect!=null)Destroy(e.Rect.gameObject);_live.Clear();_pending.Clear();}
        private void OnDestroy(){Clear();if(_labelMaterial!=null)Destroy(_labelMaterial);if(_stageLabelMaterial!=null)Destroy(_stageLabelMaterial);if(_instance==this)_instance=null;}
    }
}
