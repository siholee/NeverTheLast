using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Entities;
using Entities.View;
using Managers.UI.HUD;
using Managers.UI.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.Stage
{
    /// <summary>유닛 발밑의 고정 크기 정보판. 사망 사본은 마지막 발 위치에서 잠시 표시한 뒤 숨긴다.</summary>
    [DefaultExecutionOrder(10000)]
    public sealed class StageBattleHud : MonoBehaviour
    {
        // Stage 크롬과 월드 카드 모두 높이 1080 기준의 같은 픽셀 배율을 사용한다.
        public static float UiScale(RectTransform rect) => Screen.height / 1080f / rect.GetComponentInParent<Canvas>().scaleFactor;
        public static Color Glass => Managers.UI.Theme.UIShapes.StageGlass(new Color(34f / 255f, 60f / 255f, 98f / 255f, .66f),Managers.UI.Theme.UIShapes.StageSky);
        public static Color Ink => new(18f / 255f, 33f / 255f, 51f / 255f);
        public static Color Muted => new(58f / 255f, 77f / 255f, 102f / 255f);
        public static void TextSize(TMP_Text text,float size)
        {text.enableAutoSizing=false;text.fontSize=size;}
        private sealed class Slot
        {
            public Unit Unit;
            public bool Enemy;
            public int Column, Index, Row;
            public Canvas Frozen;
            public Canvas Live;
            public float Rise;
            public Vector2 LastPixel;
            public float DisplayOffset;
            public float FallenAge;
            public bool FallenFinished;
        }
        private readonly List<Slot> _slots = new();
        private readonly List<Object> _frozenArt = new();
        private bool _started;
        private Slot FindSlot(Unit unit)
        {
            foreach(var slot in _slots) if(ReferenceEquals(slot.Unit,unit))return slot;
            return null;
        }
        private int _syncFrame = -1, _syncCount;
        public static bool Visible => VisualModeState.Current == VisualMode.Stage &&
            GameManager.Instance != null && GameManager.Instance.gameState is
                BaseEnums.GameState.RoundInProgress or BaseEnums.GameState.Preparation;
        public static StageBattleHud Current
        {
            get
            {
                var grid = GridManager.Instance;
                if (grid == null) return null;
                return grid.GetComponent<StageBattleHud>() ?? grid.gameObject.AddComponent<StageBattleHud>();
            }
        }
        private void Sync()
        {
            if (!Visible) return;
            var grid = GridManager.Instance;
            int countNow=grid.heroList.Count+grid.enemyList.Count;
            if(_syncFrame==Time.frameCount&&_syncCount==countNow)return;
            _syncFrame=Time.frameCount;_syncCount=countNow;
            for(int i=_slots.Count-1;i>=0;i--)
            {
                var stale=_slots[i];
                if(stale.Unit!=null&&(grid.heroList.Contains(stale.Unit)||grid.enemyList.Contains(stale.Unit)))continue;
                if (stale.Frozen != null) Destroy(stale.Frozen.gameObject);
                _slots.RemoveAt(i);
            }
            foreach (var slot in _slots)
                if(slot.Frozen != null && slot.Unit != null && slot.Unit.isActive && slot.Unit.HpCurr > 0)
                { Destroy(slot.Frozen.gameObject); slot.Frozen = null; slot.FallenAge = 0f; slot.FallenFinished = false; }
            bool newcomersPresent=false;
            foreach(var unit in grid.heroList) if(unit!=null&&unit.IsOnField&&!unit.IsSummon&&FindSlot(unit)==null) {newcomersPresent=true;break;}
            if(!newcomersPresent)foreach(var unit in grid.enemyList) if(unit!=null&&unit.IsOnField&&!unit.IsSummon&&FindSlot(unit)==null) {newcomersPresent=true;break;}
            if(newcomersPresent) AddNewSlots(grid);
            _started = true;
            if (GameManager.Instance.gameState == BaseEnums.GameState.Preparation)
                AddFallenSlots(grid);
        }
        private void AddNewSlots(GridManager grid)
        {
            var units = grid.heroList.Concat(grid.enemyList).Where(u => u != null && u.IsOnField && !u.IsSummon);
            bool initial = !_started;
            foreach (bool enemy in new[] { false, true })
            {
                var newcomers = units.Where(u => u.IsEnemy == enemy && !_slots.Any(s => ReferenceEquals(s.Unit, u)))
                    .OrderBy(u => enemy ? Mathf.Abs(u.currentCell.xPos) : -Mathf.Abs(u.currentCell.xPos))
                    .ThenBy(u => u.currentCell.yPos).ToArray();
                int count = _slots.Count(s => s.Enemy == enemy);
                foreach (var unit in newcomers)
                {
                    int index = !enemy || initial ? count++ : _slots.Count(s => s.Enemy == enemy && s.Row > 0);
                    _slots.Add(new Slot { Unit = unit, Enemy = enemy, Column = Mathf.Abs(unit.currentCell.xPos)-1,
                        Index = enemy ? index % 5 : index, Row = enemy ? (initial ? index / 5 : 1 + index / 5) : 0 });
                }
            }
        }
        private void AddFallenSlots(GridManager grid)
        {
                // 저장 복원으로 처음부터 전투불능인 아군은 라이브 카드가 없으므로 작은 사본을 만든다.
                foreach (var unit in grid.heroList.Where(u=>u!=null&&!u.isActive&&u.currentCell!=null&&u.currentCell.yPos>0))
                {
                    if (_slots.Any(s=>ReferenceEquals(s.Unit,unit))) continue;
                    var root = new GameObject("StageFallenCard",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup));
                    root.transform.SetParent(transform,false);
                    var canvas = root.GetComponent<Canvas>();
                    canvas.renderMode=RenderMode.WorldSpace;
                    canvas.sortingLayerID=SortingLayer.NameToID("CombatHud");canvas.sortingOrder=30000;
                    var rect=(RectTransform)root.transform;rect.pivot=new Vector2(.5f,1);rect.sizeDelta=new Vector2(168,57);
                    var back=UIBuild.Solid("StageHudBacking",root.transform,Managers.UI.Theme.UIShapes.StageGlass(new Color(.33f,.37f,.43f,.66f)));
                    back.sprite=Managers.UI.Theme.UIShapes.RoundedRect(8,Color.white);
                    UIBuild.Stretch(back.rectTransform);
                    var border=UIBuild.Solid("StageHudBorder",root.transform,new Color(.18f,.22f,.28f,.4f));
                    border.sprite=Managers.UI.Theme.UIShapes.RoundedRect(8,Color.clear,Color.white,1);
                    UIBuild.Stretch(border.rectTransform);
                    var text=UIBuild.Text("HpValue",root.transform,"전투불능",13,Ink,TextAlignmentOptions.Center);
                    UIBuild.Stretch(text.rectTransform);
                    text.fontStyle=FontStyles.Bold;
                    root.GetComponent<CanvasGroup>().alpha=1f;
                    _slots.Add(new Slot{Unit=unit,Frozen=canvas,FallenFinished=true});
                }
        }
        public Vector2 Position(Unit unit)
        {
            Sync();
            var slot = FindSlot(unit);
            if (slot == null || Camera.main == null) return default;
            if (slot.Frozen != null) return slot.LastPixel;
            // 몸체의 접촉 이동·피격 변형 대신 배치 칸의 접지점을 따른다.
            if (unit != null && unit.currentCell != null)
            {
                Vector3 screen = Camera.main.WorldToScreenPoint(unit.currentCell.transform.position);
                float scale = Screen.height / 1080f;
                slot.LastPixel = new Vector2(960f + (screen.x - Screen.width * .5f) / scale,
                    (Screen.height - screen.y) / scale - 22f);
            }
            return slot.LastPixel;
        }
        private int _avoidFrame=-1;
        private void ResolvePlateOffsets()
        {
            Sync();
            if(_avoidFrame==Time.frameCount)return;
            _avoidFrame=Time.frameCount;
            foreach(var slot in _slots) { if(slot.Frozen==null)Position(slot.Unit); slot.DisplayOffset=0; }
            for(int pass=0;pass<16;pass++)
            {
                bool moved=false;
                for(int i=0;i<_slots.Count;i++)for(int j=i+1;j<_slots.Count;j++)
                {
                    var a=_slots[i];var b=_slots[j];
                    if(a.Frozen!=null||b.Frozen!=null||a.Unit==null||b.Unit==null||!a.Unit.IsOnField||!b.Unit.IsOnField)continue;
                    float ah=a.Live!=null?((RectTransform)a.Live.transform).rect.height:57;
                    float bh=b.Live!=null?((RectTransform)b.Live.transform).rect.height:57;
                    if(a.LastPixel.y>=b.LastPixel.y+bh||b.LastPixel.y>=a.LastPixel.y+ah)continue;
                    float ax=a.LastPixel.x+a.DisplayOffset,bx=b.LastPixel.x+b.DisplayOffset;
                    float gap=Mathf.Abs(bx-ax)-168;
                    if(gap>=0)continue;
                    float push=(8-gap)*.5f;
                    float direction=bx>=ax?1:-1;
                    a.DisplayOffset-=direction*push;b.DisplayOffset+=direction*push;moved=true;
                }
                if(!moved)break;
            }
        }
        public float DisplayOffset(Unit unit) { ResolvePlateOffsets();return FindSlot(unit)?.DisplayOffset??0; }
        public Vector2 DisplayPosition(Unit unit) { Vector2 p=Position(unit);p.x+=DisplayOffset(unit);return p; }
        public float CenterOffset
        {
            get
            {
                // 발밑 판은 하단 가로 줄을 차지하지 않으므로 편성 수로 재보를 밀지 않는다.
                return 0f;
            }
        }
        // 화면 아래 판을 앞으로 보내고 사망 사본은 모든 살아 있는 판보다 뒤에 둔다.
        public int PlateOrder(Unit unit)
        {
            Sync();
            var own=FindSlot(unit);if(own==null)return 30000;
            int rank=0;bool dead=own.Frozen!=null||!unit.isActive||unit.HpCurr<=0;
            float y=Position(unit).y;
            foreach(var other in _slots)
            {
                if(other==own||other.Unit==null)continue;
                bool otherDead=other.Frozen!=null||!other.Unit.isActive||other.Unit.HpCurr<=0;
                if(otherDead!=dead) {if(otherDead)rank++;continue;}
                float otherY=Position(other.Unit).y;
                if(otherY<y||Mathf.Approximately(otherY,y)&&_slots.IndexOf(other)<_slots.IndexOf(own))rank++;
            }
            return 30000+4*rank;
        }
        private static readonly List<Renderer> PlateRenderers=new();
        private static readonly List<Canvas> PlateCanvases=new();
        public static void ApplyPlateOrder(Canvas canvas,int order)
        {
            int layer=SortingLayer.NameToID("CombatHud");
            canvas.sortingLayerID=layer;canvas.sortingOrder=order;
            canvas.GetComponentsInChildren(true,PlateRenderers);
            foreach(var renderer in PlateRenderers) {renderer.sortingLayerID=layer;renderer.sortingOrder=order+1;}
            canvas.GetComponentsInChildren(true,PlateCanvases);
            foreach(var child in PlateCanvases)if(child!=canvas&&child.overrideSorting)
            {child.sortingLayerID=layer;child.sortingOrder=order+2;}
        }
        public int Column(Unit unit) { Sync(); return FindSlot(unit)?.Column ?? 0; }
        public float HeightScale(Unit unit) => 1f;
        public void Track(Unit unit, Canvas canvas, float rise)
        {
            var slot=FindSlot(unit);
            if(slot==null)return;
            slot.Live=canvas;slot.Rise=rise;
        }
        public void Freeze(Unit unit, Canvas source)
        {
            if (!Visible || unit == null || unit.isActive && unit.HpCurr > 0) return;
            Sync();
            var slot = FindSlot(unit);
            if (slot == null || slot.Frozen != null) return;
            slot.LastPixel = DisplayPosition(unit);
            slot.FallenAge = 0f; slot.FallenFinished = false;
            slot.Frozen = Instantiate(source, transform);
            slot.Frozen.name = "StageFallenCard";
            slot.Frozen.transform.localScale = Vector3.one / 30f;
            slot.Frozen.gameObject.SetActive(true);
            slot.Frozen.GetComponent<CanvasGroup>().alpha = 1f;
            foreach (var image in slot.Frozen.GetComponentsInChildren<Image>(true))
            {
                float gray = image.color.grayscale;
                image.color = new Color(gray, gray, gray, image.color.a);
                if (image.name is "HpFill" or "HpDamageTrail" or "ShieldFill" or "StageHudBorder" or "StageSummonBadgeBack" or "StageReadyGlow") image.enabled = false;
                if (image.name == "StagePortrait" && image.sprite != null)
                {
                    var texture=Instantiate(image.sprite.texture);
                    var pixels=texture.GetPixels();
                    for(int i=0;i<pixels.Length;i++) { float g=pixels[i].grayscale; pixels[i]=new Color(g,g,g,pixels[i].a); }
                    texture.SetPixels(pixels);texture.Apply();
                    var sprite=Sprite.Create(texture,image.sprite.rect,new Vector2(.5f,.5f),image.sprite.pixelsPerUnit);
                    image.sprite=sprite;_frozenArt.Add(texture);_frozenArt.Add(sprite);
                }
            }
            foreach (var label in slot.Frozen.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label.name == "HpValue") label.text = "전투불능";
                if (label.name == "StageSummonBadge") label.text = "";
            }
        }
        internal Vector2 FallenOrigin(Canvas canvas)
        {
            var slot=_slots.First(s=>s.Frozen==canvas);
            Vector2 p=slot.LastPixel;float scale=Screen.height/1080f;
            return new Vector2(Screen.width*.5f+(p.x-960)*scale,Screen.height-p.y*scale);
        }
        // 표시 상태만 유지한다. HP·사망·부활·셀/서열 판정에는 관여하지 않는다.
        internal float FallenAge(Unit unit) => FindSlot(unit)?.FallenAge ?? 0f;
        internal bool FallenTransient(Canvas canvas) => _slots.Any(s=>s.Frozen==canvas&&!s.FallenFinished);
        public static float FallenOpacity(Unit unit)
        {
            if(unit==null||unit.isActive&&unit.HpCurr>0)return 1f;
            var hud=GridManager.Instance?.GetComponent<StageBattleHud>();
            var slot=hud?.FindSlot(unit);
            if(slot==null)return 0f;
            return slot.FallenFinished?0f:Mathf.Clamp01(1f-(slot.FallenAge-1.2f)/.4f);
        }
        private void LateUpdate()
        {
            if (!Visible)
            {
                if (VisualModeState.Current == VisualMode.Stage && GameManager.Instance != null &&
                    GameManager.Instance.gameState is BaseEnums.GameState.RoundEnd or BaseEnums.GameState.RewardSelection or BaseEnums.GameState.EventStage)
                {
                    foreach (var slot in _slots) if (slot.Frozen != null) slot.Frozen.gameObject.SetActive(false);
                    return;
                }
                foreach (var slot in _slots) if (slot.Frozen != null) Destroy(slot.Frozen.gameObject);
                foreach (var art in _frozenArt) if (art != null) Destroy(art);
                _frozenArt.Clear();
                _slots.Clear(); _started = false; _syncFrame = -1;
                return;
            }
            Sync();
            // 카메라 흔들림의 LateUpdate까지 끝난 뒤 화면 좌표를 확정한다. 전장 모션은 HUD로 전파하지 않는다.
            foreach (var slot in _slots)
            {
                Canvas canvas=slot.Frozen!=null?slot.Frozen:slot.Live;
                if(canvas!=null)ApplyPlateOrder(canvas,PlateOrder(slot.Unit));
                if (slot.Frozen != null)
                {
                    ((RectTransform)canvas.transform).sizeDelta=new Vector2(168f,57f);
                    if(canvas.transform.Find("FallenHpTrack")==null)
                    {
                        foreach(var image in canvas.GetComponentsInChildren<Image>(true))
                            image.enabled=image.name is "StageHudBacking" or "StageHudBorder";
                        foreach(var spec in new[]{("FallenHpTrack",30f,9f),("FallenMpTrack",44f,6f)})
                        {
                            var bar=UIBuild.Solid(spec.Item1,canvas.transform,new Color(.3f,.3f,.3f,.7f));
                            bar.sprite=Managers.UI.Theme.UIShapes.RoundedRect(2,Color.white);
                            bar.rectTransform.anchorMin=bar.rectTransform.anchorMax=new Vector2(0,1);
                            bar.rectTransform.pivot=new Vector2(0,1);
                            bar.rectTransform.anchoredPosition=new Vector2(10,-spec.Item2);
                            bar.rectTransform.sizeDelta=new Vector2(148,spec.Item3);
                        }
                    }
                    foreach(var image in canvas.GetComponentsInChildren<Image>(true))
                        if(image.name.StartsWith("Status") || image.name is "Mark" or "ResourceBadge" or "StageSummonBadgeBack" or "StageReadyGlow" or "StageInnate" or "StageActingMarker") image.enabled=false;
                    bool preparation = GameManager.Instance.gameState == BaseEnums.GameState.Preparation;
                    if(preparation)slot.FallenFinished=true;
                    else if(!slot.FallenFinished)
                    {
                        slot.FallenAge+=Time.deltaTime;
                        if(slot.FallenAge>=1.6f)slot.FallenFinished=true;
                    }
                    canvas.GetComponent<CanvasGroup>().alpha=FallenOpacity(slot.Unit);
                    canvas.gameObject.SetActive(!preparation&&!slot.FallenFinished);
                    foreach (var label in canvas.GetComponentsInChildren<TMP_Text>(true))
                        if (label.name == "HpValue")
                        {
                            label.text = "전투불능";
                            label.fontStyle = FontStyles.Bold;
                            TextSize(label, 15);
                            label.color = Color.white;
                        }
                        else label.enabled=false;
                    foreach (var image in canvas.GetComponentsInChildren<Image>(true))
                    {
                        if (image.name == "StageHudBacking")
                        {
                            image.color=Color.white;
                            image.sprite=Managers.UI.Theme.UIShapes.StageGlassRect(168,Mathf.RoundToInt(image.rectTransform.rect.height),9,
                                new Color(.33f,.37f,.43f,.66f),new Color(.25f,.29f,.36f,.66f));
                        }
                        if (image.name == "StageHudBorder")
                        {image.enabled=true;image.color=new Color(.18f,.22f,.28f,.4f);}
                    }
                }
                if(canvas==null||!canvas.gameObject.activeInHierarchy)continue;
                if(slot.Frozen==null&&DragAndDropManager.Instance?.DraggedUnit==slot.Unit)canvas.GetComponent<CanvasGroup>().alpha=0;
                Vector2 pixel=slot.Frozen!=null?slot.LastPixel:DisplayPosition(slot.Unit);pixel.y-=slot.Rise;
                canvas.transform.position=StageLayout.PixelToWorld(pixel,Camera.main);
                canvas.transform.rotation=Quaternion.identity;
                Vector3 scale=canvas.transform.parent.lossyScale;
                float px=StageLayout.ScreenPixelWorldSize(Camera.main);
                canvas.transform.localScale=new Vector3(px/scale.x,HeightScale(slot.Unit)*px/scale.y,px/scale.z);
            }
        }
        private void OnDestroy()
        {
            foreach (var art in _frozenArt) if (art != null) Destroy(art);
        }
    }
}
