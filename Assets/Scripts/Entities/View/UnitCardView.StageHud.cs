using System;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Effects.Vfx;
using Managers;
using Managers.Stage;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Entities.View
{
    public sealed partial class UnitCardView
    {
        private bool _stageHudActive;
        private TextMeshPro _stageShield;
        private Image _stageInnate, _stageActing, _stageManaGlow, _stageManaRest, _stageReserved, _stageFootTip, _stageStrongMark;
        private int _stageStrongValue=-1;
        private int _stageStatusSlots=3;
        private TextMeshPro _stageOverflow;
        private float _stageTagWidth;
        private int _stageOverflowCount=-1;
        public float StagePlateOffset => StageBattleHud.Current?.DisplayOffset(_unit) ?? 0f;
        private Image _manaThreshold;
        private void RefreshManaThreshold()
        {
            bool visible = _unit.ManaMax > _unit.UltimateManaRequired;
            if (_manaThreshold == null && visible)
            {
                _manaThreshold = NewImage(_ultRoot, "UltimateManaThreshold", new Color(1f,.91f,.65f));
                _manaThreshold.raycastTarget = false;
            }
            if (_manaThreshold == null) return;
            _manaThreshold.gameObject.SetActive(visible);
            if (!visible) return;
            float ratio = (float)_unit.UltimateManaRequired / _unit.ManaMax;
            if (IsStage) { Place(_manaThreshold.rectTransform, 148f*ratio-1f, -3f, 2f, 12f); _manaThreshold.color=Color.white; }
            else
            {
                var rt = _manaThreshold.rectTransform;
                rt.anchorMin = new Vector2(.1f,ratio); rt.anchorMax = new Vector2(.9f,ratio);
                rt.pivot = new Vector2(.5f,.5f); rt.offsetMin = new Vector2(0,-.5f); rt.offsetMax = new Vector2(0,.5f);
            }
            _manaThreshold.transform.SetAsLastSibling();
        }
        private readonly List<Image> _stageTicks = new();
        private readonly List<Image> _stageAuraWells = new(), _stageAuraGlows = new();
        private Canvas _stageAura;
        private int _stageBadgeLayoutKey;
        private int _stageBadgePendingKey,_stageBadgePendingFrame;
        private Vector2 _stageBadgeOffset;
        public Vector2 StageBadgeOffset => _stageBadgeOffset;
        private static readonly Dictionary<Texture, Color32[]> BadgeAlpha = new();
        private readonly List<Unit> _badgeUnits = new();
        private readonly List<BaseEnums.UnitElement> _stageElements = new();
        private int _stageShieldValue = int.MinValue;

        internal static bool BadgeHitsSprite(Rect rect, SpriteRenderer renderer, Camera camera)
        {
            if(renderer==null||!renderer.enabled||renderer.sprite==null)return false;
            Bounds b=renderer.bounds;
            Vector2 lo=camera.WorldToScreenPoint(b.min),hi=camera.WorldToScreenPoint(b.max);
            Rect area=Rect.MinMaxRect(Mathf.Max(rect.xMin,lo.x),Mathf.Max(rect.yMin,lo.y),Mathf.Min(rect.xMax,hi.x),Mathf.Min(rect.yMax,hi.y));
            if(area.width<=0||area.height<=0)return false;
            var sprite=renderer.sprite;var texture=sprite.texture;
            if(!BadgeAlpha.TryGetValue(texture,out var pixels))
            {
                var prior=RenderTexture.active;
                var rt=RenderTexture.GetTemporary(texture.width,texture.height,0,RenderTextureFormat.ARGB32);
                var read=new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);
                try {Graphics.Blit(texture,rt);RenderTexture.active=rt;read.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);read.Apply();pixels=read.GetPixels32();BadgeAlpha[texture]=pixels;}
                finally {RenderTexture.active=prior;RenderTexture.ReleaseTemporary(rt);Destroy(read);}
            }
            float depth=camera.WorldToScreenPoint(renderer.transform.position).z;
            for(int y=Mathf.CeilToInt(area.yMin);y<area.yMax;y++)for(int x=Mathf.CeilToInt(area.xMin);x<area.xMax;x++)
            {
                Vector3 local=renderer.transform.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(x+.5f,y+.5f,depth)));
                if(renderer.flipX)local.x=-local.x;if(renderer.flipY)local.y=-local.y;
                int tx=Mathf.FloorToInt(local.x*sprite.pixelsPerUnit+sprite.pivot.x+sprite.rect.x);
                int ty=Mathf.FloorToInt(local.y*sprite.pixelsPerUnit+sprite.pivot.y+sprite.rect.y);
                if(tx>=0&&tx<texture.width&&ty>=0&&ty<texture.height&&pixels[ty*texture.width+tx].a>89)return true;
            }
            return false;
        }

        private void ResolveStageBadgeOffset(Vector2 pixel,int count)
        {
            if(count==0)return;
            var grid=GridManager.Instance;var camera=Camera.main;int key=count+grid.StageSpacingRevision*397;
            if(GameManager.Instance.gameState!=BaseEnums.GameState.RoundInProgress){_stageBadgeOffset=Vector2.zero;_stageBadgeLayoutKey=0;return;}
            var units=_badgeUnits; units.Clear();
            foreach(var u in grid.heroList) if(u!=null&&u.IsOnField&&u.currentCell!=null) units.Add(u);
            foreach(var u in grid.enemyList) if(u!=null&&u.IsOnField&&u.currentCell!=null) units.Add(u);
            unchecked {foreach(var u in units)key=key*31+u.GetEntityId().GetHashCode()+u.currentCell.GetEntityId().GetHashCode();}
            if(key==_stageBadgeLayoutKey)return;
            if(!grid.FieldLayoutSettled)return;
            if(key!=_stageBadgePendingKey){_stageBadgePendingKey=key;_stageBadgePendingFrame=Time.frameCount;return;}
            if(Time.frameCount<=_stageBadgePendingFrame+1)return;
            _stageBadgeLayoutKey=key;_stageBadgeOffset=Vector2.zero;
            ResolveStageBadgePlacement(pixel,count,units,Camera.main);
        }

        private void ResolveStageBadgePlacement(Vector2 pixel,int count,List<Unit> units,Camera camera)
        {
            float scale=Screen.height/1080f,side=_unit.IsEnemy?1:-1;
            var chrome=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(r=>r.name is "HeaderBand" or "ActionQueue" or "StageNavigationGlass" or "PartyTreasury")
                .Where(r=>r.gameObject.activeInHierarchy).Select(r=>{var corners=new Vector3[4];r.GetWorldCorners(corners);return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);}).ToArray();
            bool Clear(Vector2 offset)
            {
                float w=count*42-6;
                Rect r=new((pixel.x-960)*scale+Screen.width*.5f-w*.5f*scale+offset.x*scale,Screen.height-(pixel.y+36+offset.y)*scale,w*scale,36*scale);
                // 실제 렌더의 bilinear 가장자리와 CPU 텍셀 판정 사이 1px 경계도 피한다.
                r=Rect.MinMaxRect(r.xMin-1,r.yMin-1,r.xMax+1,r.yMax+1);
                if(chrome.Any(c=>c.Overlaps(r)))return false;
                foreach(var u in units)
                {
                    var v=u.currentCell.Card;if(v==null)continue;
                    if(r.Overlaps(v.StageHudHitRect(camera)))return false;
                    if(v==this)continue;
                    if(v.StageAttachedElementRects(camera).Any(b=>b.Overlaps(r)))return false;
                    var frames=v.StageProxy?.Frames;
                    if(frames!=null&&BadgeHitsSprite(r,frames.Renderer,camera))return false;
                }
                return true;
            }
            if(Clear(Vector2.zero))return;
            for(int direction=0;direction<2;direction++)for(int x=1;x<=40;x++)
            {Vector2 candidate=new(side*(direction==0?x:-x),0);if(Clear(candidate)){_stageBadgeOffset=candidate;return;}}
            for(int y=1;y<=16;y++){Vector2 candidate=new(0,y);if(Clear(candidate)){_stageBadgeOffset=candidate;return;}}
        }
        public Rect[] StageAttachedElementRects(Camera camera) => _stageAuraWells.Where(w => w.gameObject.activeInHierarchy)
            .Select(w => { var corners = new Vector3[4]; w.rectTransform.GetWorldCorners(corners);
                Vector2 a = camera.WorldToScreenPoint(corners[0]), b = camera.WorldToScreenPoint(corners[2]);
                return Rect.MinMaxRect(a.x,a.y,b.x,b.y); }).ToArray();
        private int _stageHudFrame = -1;
        private bool _stageHudStale;
        private string _stageHpText;
        private bool _stageWideHp;
        private int _stageSummonCount = -1, _stageSiriusCharges;
        private string _stageSummonKind, _stageSummonText;
        private bool _stageSirius;
        private static StageFigureDataList _summonBadgeProfiles;
        private static string SummonBadge(string kind, int count)
        {
            var catalog = _summonBadgeProfiles ??= DataManager.LoadStageFigureDataList();
            string text = catalog.figures.FirstOrDefault(p => p.sprite == kind)?.summon?.badge ?? catalog.swarm.badge ?? "";
            return text.Replace("{n}",count.ToString());
        }
        private readonly List<Action> _restoreStageHud = new();
        private Image _stageBacking, _stagePortrait, _stageBorder, _stageOrbWell, _stageRowPlate, _stageSummonPlate, _stageGlow;
        private static Sprite _stageGlowSprite;
        private TextMeshPro _stageRow, _stageSummons;
        private static readonly Dictionary<Sprite, Sprite> StagePortraits = new();
        private static readonly Dictionary<int, Sprite> StageRings = new();
        public bool StageHudFocused => _stageHudActive && StageUnitFocus.IsFocused(_unit);
        public int StageHudOrder => _canvas != null ? _canvas.sortingOrder : 0;
        public Rect StageHudHitRect(Camera camera)
        {
            if (!_stageHudActive || !StageBattleHud.Visible || camera == null) return default;
            var corners = new Vector3[4]; ((RectTransform)_canvas.transform).GetWorldCorners(corners);
            Vector3 low = camera.WorldToScreenPoint(corners[0]), high = camera.WorldToScreenPoint(corners[2]);
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }
        public Rect StageHudOrbScreenRect(Camera camera)
        {
            if(!_stageHudActive||!StageBattleHud.Visible||camera==null)return default;
            var corners=new Vector3[4];_ultRoot.GetWorldCorners(corners);
            Vector2 low=camera.WorldToScreenPoint(corners[0]),high=camera.WorldToScreenPoint(corners[2]);
            return Rect.MinMaxRect(low.x,low.y,high.x,high.y);
        }

        // Stage를 떠날 때 원래 부모·앵커·서체·스프라이트를 되돌린 뒤 Card 레이아웃을 적용한다.
        private void RememberStageHud()
        {
            var rects = new HashSet<RectTransform>(_canvas.GetComponentsInChildren<RectTransform>(true));
            rects.UnionWith(_orbCanvas.GetComponentsInChildren<RectTransform>(true));
            foreach (TextMeshPro text in new[] { _hpLabel, _resourceBadgeText, _strongShotText }) rects.Add(text.rectTransform);
            foreach (RectTransform rect in rects)
            {
                Transform parent = rect.parent;
                int sibling = rect.GetSiblingIndex();
                Vector2 min = rect.anchorMin, max = rect.anchorMax, pivot = rect.pivot, size = rect.sizeDelta;
                Vector3 pos = rect.localPosition, scale = rect.localScale;
                Quaternion rotation = rect.localRotation;
                bool active = rect.gameObject.activeSelf;
                _restoreStageHud.Add(() =>
                {
                    if (rect == null) return;
                    rect.SetParent(parent, false); rect.SetSiblingIndex(sibling);
                    rect.anchorMin = min; rect.anchorMax = max; rect.pivot = pivot; rect.sizeDelta = size;
                    rect.localPosition = pos; rect.localScale = scale; rect.localRotation = rotation;
                    rect.gameObject.SetActive(active);
                });
            }
            foreach (Image image in _body.GetComponentsInChildren<Image>(true))
            {
                Sprite sprite = image.sprite; Image.Type type = image.type; Color color = image.color;
                bool enabled = image.enabled;
                var method = image.fillMethod; int origin = image.fillOrigin; bool clockwise = image.fillClockwise;
                _restoreStageHud.Add(() =>
                {
                    if (image == null) return;
                    image.sprite = sprite; image.type = type; image.color = color; image.enabled = enabled;
                    image.fillMethod = method; image.fillOrigin = origin; image.fillClockwise = clockwise;
                });
            }
            foreach (TextMeshPro text in new[] { _hpLabel, _resourceBadgeText, _strongShotText })
            {
                bool auto = text.enableAutoSizing, ortho = text.isOrthographic;
                var overflow = text.overflowMode;
                float size = text.fontSize, min = text.fontSizeMin, max = text.fontSizeMax;
                var alignment = text.alignment;
                var style = text.fontStyle; Color textColor = text.color;
                _restoreStageHud.Add(() => { if (text == null) return; text.enableAutoSizing = auto;
                    text.fontSize = size; text.fontSizeMin = min; text.fontSizeMax = max; text.alignment = alignment;
                    text.fontStyle = style; text.color = textColor;
                    text.isOrthographic = ortho; text.overflowMode = overflow; });
            }
        }

        private void RestoreStageHud()
        {
            if (!_stageHudActive) return;
            _stageHudActive = false;
            foreach (Action restore in _restoreStageHud) restore();
            if (_stageShield != null) Destroy(_stageShield.gameObject);
            if (_stageAura != null) Destroy(_stageAura.gameObject);
            if (_stageInnate != null) Destroy(_stageInnate.gameObject);
            if (_stageActing != null) Destroy(_stageActing.gameObject);
            if (_stageManaGlow != null) Destroy(_stageManaGlow.gameObject);
            foreach(var extra in new[]{_stageManaRest,_stageReserved,_stageFootTip,_stageStrongMark}) if(extra!=null)Destroy(extra.gameObject);
            _stageManaRest=_stageReserved=_stageFootTip=_stageStrongMark=null;
            _stageStrongValue=-1;_strongShotText.text="강탄";
            foreach (var tick in _stageTicks) if (tick != null) Destroy(tick.gameObject);
            _stageTicks.Clear(); _stageAuraWells.Clear(); _stageAuraGlows.Clear();
            _stageShield=null;_stageAura=null;_stageInnate=null;_stageActing=null;_stageManaGlow=null;
            _restoreStageHud.Clear();
            foreach (Image image in new[] { _stageBacking, _stagePortrait, _stageBorder, _stageOrbWell, _stageRowPlate, _stageSummonPlate, _stageGlow })
                if (image != null) Destroy(image.gameObject);
            if (_stageRow != null) Destroy(_stageRow.gameObject);
            if (_stageSummons != null) Destroy(_stageSummons.gameObject);
            if (_stageOverflow != null) Destroy(_stageOverflow.gameObject);
            _stageOverflow=null;_stageOverflowCount=-1;_stageStatusSlots=3;
            _stageTagWidth=0;_stageSummonCount=-1;
            _stageBacking = _stagePortrait = _stageBorder = null;
            _stageOrbWell = null;
            _stageRowPlate = null;
            _stageSummonPlate = null;
            _stageGlow = null;
            _stageRow = _stageSummons = null;
            _glassHeightInitialized = _hudLodInitialized = false;
            ApplyHudLod(_compactHud, true);
            ApplyGlassHeight(_dotStatuses.Count > 0);
            ApplySorting();
        }

        private void ConfigureStageHud()
        {
            if (!IsStage || _unit == null || !_combatHud) return;
            if (!_stageHudActive)
            {
                RememberStageHud();
                _stageHudActive = true;
                _canvas.transform.SetParent(transform, false);
                _orbCanvas.gameObject.SetActive(false);
                _ultRoot.SetParent(_canvas.transform, false);
                _resourceBadge.transform.SetParent(_canvas.transform, false);
                foreach (TextMeshPro label in new[] { _hpLabel, _resourceBadgeText, _strongShotText })
                    label.transform.SetParent(_canvas.transform, false);

                _stageBacking = NewImage(_canvas.transform, "StageHudBacking", Color.white);
                _stageBacking.sprite = UIShapes.RoundedRect(12, Color.white);
                _stageBacking.type = Image.Type.Sliced;
                var shadow=_stageBacking.gameObject.AddComponent<Shadow>();
                shadow.effectColor=Color.clear;shadow.effectDistance=new Vector2(0,-2);
                UIBuild.Stretch(_stageBacking.rectTransform);
                _stageBacking.transform.SetAsFirstSibling();
                _stageGlow=NewImage(_canvas.transform,"StageReadyGlow",Color.clear);
                _stageGlow.sprite=StageCardGlow();
                Place(_stageGlow.rectTransform,-8,-8,134,108);
                _stageGlow.transform.SetAsFirstSibling();
                _stageRowPlate = NewImage(_canvas.transform, "StageRowBadgeBack", new Color(14f/255f,22f/255f,40f/255f,.7f));
                _stageRowPlate.sprite = UIShapes.RoundedRect(4, Color.white);
                _stageRowPlate.type = Image.Type.Sliced;
                Place(_stageRowPlate.rectTransform, _unit.IsEnemy ? 6f : 74f, 6f, 38f, 18f);
                _stageRow = NewLabel("StageRowBadge", FontStyles.Bold, TextAlignmentOptions.Center);
                _stageRow.transform.SetParent(_canvas.transform, false);
                _stageRow.outlineWidth = .25f;
                _stageSummons = NewLabel("StageSummonBadge", FontStyles.Bold, TextAlignmentOptions.Center);
                _stageSummons.transform.SetParent(_canvas.transform, false);
                _stageSummonPlate = NewImage(_canvas.transform,"StageSummonBadgeBack",new Color(.004f,.009f,.022f,.97f));
                _stageSummonPlate.sprite = UIShapes.RoundedRect(5,Color.white);
                _stageSummonPlate.type = Image.Type.Sliced;
                Place(_stageSummonPlate.rectTransform,0f,-34f,118f,18f);
                _stageBorder = NewImage(_canvas.transform, "StageHudBorder", Color.clear);
                _stageBorder.sprite = UIShapes.RoundedRect(12, Color.clear, Color.white, 1);
                _stageBorder.type = Image.Type.Sliced;
                UIBuild.Stretch(_stageBorder.rectTransform);

                _bottomHudRoot.localScale = Vector3.one;
                Place(_bottomHudRoot, 0f, 0f, 118f, 92f);
                Place((RectTransform)_bottomGlass.transform, 7f, 0f, 104f, 26f);
                _bottomGlass.GetComponent<Image>().enabled = false;
                _glassTint.enabled = false;
                _bottomGlassShadow.SetActive(false);
                _actingOutline.enabled = false;
                _actionTrack.gameObject.SetActive(false);
                Place(_hpTrack.rectTransform, 0f, 17f, 104f, 6f);
                _hpTrack.sprite = UIShapes.RoundedRect(3, new Color(0f, 0f, 0f, .45f));
                _hpDamageTrail.color = new Color(.96f, .97f, .99f, 1f);
                Place(_toughnessTrack.rectTransform, 0f, 25f, 104f, 2f);
                Place(_ultRoot, 0f, 24f, 42f, 42f);
                _ultRoot.localScale = Vector3.one;
                foreach (Transform child in _ultRoot)
                    if (child.name is not ("Outline" or "Mark" or "ResourceBadge") && !child.name.StartsWith("TreasureBead"))
                        child.gameObject.SetActive(false);
                _ultFill.transform.SetParent(_ultRoot, false);
                _ultFill.gameObject.SetActive(true);
                _ultFill.transform.SetSiblingIndex(_ultOutline.transform.GetSiblingIndex() + 1);
                UIBuild.Stretch(_ultFill.rectTransform);
                _ultFill.type = Image.Type.Filled;
                _ultFill.fillMethod = Image.FillMethod.Radial360;
                _ultFill.fillOrigin = (int)Image.Origin360.Top;
                _ultFill.fillClockwise = true;
                _ultOutline.color = new Color(1f, 1f, 1f, .22f);
                _ultMark.gameObject.SetActive(true);
                Place(_ultMark.rectTransform,14f,14f,14f,14f);
                _ultOutline.gameObject.SetActive(true);
                _stageOrbWell = NewImage(_ultRoot, "StageOrbWell", new Color(.025f,.04f,.075f,.98f));
                _stageOrbWell.sprite = UIShapes.Disc(64, Color.white);
                Place(_stageOrbWell.rectTransform, 6f, 6f, 30f, 30f);
                _stageOrbWell.transform.SetAsFirstSibling();
                Place(_resourceBadge.rectTransform, 0f, 0f, 42f, 14f);
                _visibleDotSlots = 3;
                for (int i = 0; i < MaxDots; i++)
                {
                    _dotBacks[i].transform.SetParent(_canvas.transform, false);
                    Place(_dotBacks[i].rectTransform, 36f + i * 26f, 0f, 20f, 20f);
                    UIBuild.Stretch(_dots[i].rectTransform, 2f, 2f);
                    _dotCountBacks[i].rectTransform.sizeDelta = new Vector2(12f,12f);
                    _dotCountBacks[i].rectTransform.anchoredPosition = new Vector2(5f,-2f);
                    UIBuild.Stretch(_dotCounts[i].rectTransform, 2.25f, 2.25f);
                }
                for(int i=0;i<_elementBadges.Length;i++)
                {
                    _elementBadges[i].gameObject.SetActive(true);
                    Place(_elementBadges[i].rectTransform,7f+i*18f,75f,14f,14f);
                }
            }
            if (_stageShield == null)
            {
                _stageOverflow=NewLabel("StageStatusOverflow",FontStyles.Bold,TextAlignmentOptions.Center);
                _stageOverflow.transform.SetParent(_canvas.transform,false);
                _stageShield=NewLabel("StageShieldValue",FontStyles.Bold,TextAlignmentOptions.MidlineRight);
                _stageShieldValue=int.MinValue;
                _stageShield.transform.SetParent(_canvas.transform,false);
                _stageInnate=NewImage(_canvas.transform,"StageInnate",Color.white);_stageInnate.sprite=UIShapes.RoundedRect(0,Color.white);
                _stageInnate.rectTransform.localRotation=Quaternion.Euler(0,0,45);
                _stageActing=NewImage(_canvas.transform,"StageActingMarker",Color.white);_stageActing.sprite=UIShapes.DownTriangle();
                _stageActing.rectTransform.localRotation=Quaternion.identity;
                _stageManaGlow=NewImage(_ultRoot,"StageManaGlow",Color.clear);_stageManaGlow.sprite=UIShapes.SoftShadow(2,6,.6f);
                _stageManaGlow.type=Image.Type.Sliced;_stageManaGlow.transform.SetAsFirstSibling();
                _stageManaRest=NewImage(_ultRoot,"StageManaRest",Color.clear);
                _stageManaRest.transform.SetSiblingIndex(_ultFill.transform.GetSiblingIndex());
                UIBuild.Stretch(_stageManaRest.rectTransform);
                _stageManaRest.sprite=UIShapes.GradientRect(148,6,3,new Color(228f/255,190f/255,93f/255,.30f),new Color(1,242f/255,194f/255,.38f),horizontal:true);
                _stageReserved=NewImage(_ultRoot,"StageUltimateReserved",Color.white);
                _stageReserved.sprite=UIShapes.RoundedRect(4,Color.clear,Color.white,1);
                Place(_stageReserved.rectTransform,-1,-1,150,8);
                _stageStrongMark=NewImage(_canvas.transform,"StageStrongMark",Color.white);
                _stageStrongMark.sprite=UILineIcons.Get(UIIcon.Burst);
                _stageFootTip=NewImage(_canvas.transform,"StageFootTip",Color.clear);
                _stageFootTip.sprite=UIShapes.DownTriangle();
                _stageFootTip.rectTransform.localRotation=Quaternion.Euler(0,0,180);
                for(int i=1;i<10;i++)_stageTicks.Add(NewImage(_hpTrack.transform,"StageHpTick"+i,new Color(.03f,.07f,.13f,.5f)));
                var aura=new GameObject("StageAttachedElements",typeof(RectTransform),typeof(Canvas));aura.transform.SetParent(transform,false);
                _stageAura=aura.GetComponent<Canvas>();_stageAura.renderMode=RenderMode.WorldSpace;
                _stageAura.sortingLayerID=SortingLayer.NameToID("CombatHud");_stageAura.sortingOrder=29990;
                for(int i=0;i<_elementBadges.Length;i++)
                {
                    var glow=NewImage(aura.transform,"ElementGlow"+i,Color.clear);glow.sprite=UIShapes.SoftShadow(16,10,.55f);_stageAuraGlows.Add(glow);
                    _stageAuraWells.Add(NewImage(aura.transform,"ElementWell"+i,Color.white));
                    _elementBadges[i].transform.SetParent(aura.transform,false);
                }
            }
            UpdateStageHud();
            ApplySorting();
        }

        private void ApplyStageHudSorting(int order)
        {
            _stageFigure?.ApplyDepth(order, _layerId);
            // 발밑 정보판은 SD보다 앞, VFX·피해 숫자·상태 알림·컷인보다 뒤다.
            StageBattleHud.ApplyPlateOrder(_canvas,StageBattleHud.Current.PlateOrder(_unit));
        }

        private void UpdateStageHud(bool force = false)
        {
            if (!_stageHudActive) return;
            if (!force && _stageHudFrame == Time.frameCount) { _stageHudStale=true; return; }
            bool visible=StageBattleHud.Visible;
            _canvas.gameObject.SetActive(visible);
            if (_stageAura != null) _stageAura.gameObject.SetActive(visible);
            if (!visible) return;
            float px=StageLayout.ScreenPixelWorldSize(Camera.main);
            var rect=(RectTransform)_canvas.transform;
            rect.pivot=new Vector2(.5f,1);
            StageBattleHud.Current.Track(_unit,_canvas,0);
            rect.position=StageLayout.PixelToWorld(StageBattleHud.Current.DisplayPosition(_unit),Camera.main);
            rect.rotation=Quaternion.identity;
            Vector3 parent=rect.parent.lossyScale;
            rect.localScale=new Vector3(px/parent.x,px/parent.y,px/parent.z);
            int summonCount = 0;
            Unit firstSummon = null;
            foreach (Unit summon in GridManager.Instance.summonList)
            {
                if (summon == null || !summon.isActive || summon.SummonOwner != _unit) continue;
                if (summonCount == 0) firstSummon = summon;
                summonCount++;
            }
            string summonKind = firstSummon != null
                ? firstSummon.GetComponent<SummonCardView>()?.StageVisual?.Kind ?? firstSummon.SummonKind : null;
            bool sirius = _unit.GetCombatResourceMaximum(Codes.Passive.OrionSirius.ResourceId) > 0;
            int charges = sirius ? _unit.GetCombatResource(Codes.Passive.OrionSirius.ResourceId) : 0;
            if (_stageSummonCount != summonCount || _stageSummonKind != summonKind ||
                _stageSirius != sirius || _stageSiriusCharges != charges)
            {
                _stageSummonCount = summonCount;
                _stageSummonKind = summonKind;
                _stageSirius = sirius;
                _stageSiriusCharges = charges;
                _stageSummonText = summonCount == 0 ? "" : SummonBadge(summonKind, summonCount);
                if (sirius)
                {
                    _stageSummonText = SummonBadge("sirius", 1) + " ";
                    for (int i = 0; i < 5; i++)
                        _stageSummonText += i < charges ? "<color=#FFC836>◆</color>" : "<color=#526078>◆</color>";
                }
                _stageSummons.fontSize=12;
                _stageSummons.isOrthographic=true;
                _stageSummons.enableAutoSizing=false;
                _stageSummons.textWrappingMode=TextWrappingModes.NoWrap;
                _stageTagWidth=string.IsNullOrEmpty(_stageSummonText)?0:_stageSummons.GetPreferredValues(_stageSummonText,float.PositiveInfinity,float.PositiveInfinity).x+8;
                if(sirius&&_stageTagWidth>122)
                {
                    _stageSummonText="시리우스 "+charges+"/5";
                    _stageTagWidth=_stageSummons.GetPreferredValues(_stageSummonText,float.PositiveInfinity,float.PositiveInfinity).x+8;
                }
                _stageTagWidth=Mathf.Min(122,_stageTagWidth);
            }

            _stageSummons.fontSize=12;
            string summonText=_stageSummonText;
            float tagWidth=_stageTagWidth;
            int statusSlots=Mathf.Clamp(Mathf.FloorToInt((148-tagWidth-(tagWidth>0?4:0))/22),1,MaxDots);
            if(_stageStatusSlots!=statusSlots) {_stageStatusSlots=statusSlots;RefreshStatusDots();}
            bool fallen=!_unit.isActive || _unit.HpCurr<=0;
            bool acting=ReferenceEquals(GameManager.Instance?.ActionScheduler?.ActingUnit,_unit) || _unit.isCasting;
            bool resource=!fallen && _resourceBadgeText.enabled;
            bool strong=!fallen && _strongShotText.enabled;
            bool statuses=!fallen && _dotBacks.Any(i=>i.enabled && i.gameObject.activeSelf);
            bool summons=!fallen && (summonCount>0 || sirius);
            bool chips=statuses || summons;
            float height=chips?83:57;
            bool passive=_unit.UltimateResourceType==BaseEnums.UltimateResourceType.Passive;
            bool ready=!passive && _unit.ActiveUltimateCode!=null && _unit.ManaCurr>=_unit.UltimateManaRequired;
            rect.sizeDelta=new Vector2(168,height);
            _bottomHudRoot.localScale=Vector3.one;
            Place(_bottomHudRoot,0,0,168,height);
            Place((RectTransform)_bottomGlass.transform,10,0,148,height);
            Color gold=new(243f/255,217f/255,143f/255);
            Color rim=acting?gold:_unit.IsEnemy?new Color(1,.55f,.596f,.55f):new Color(.494f,.941f,.863f,.45f);
            _stageBacking.sprite=UIShapes.StageGlassRect(168,(int)height,9,
                fallen?new Color(.33f,.37f,.43f,.66f):new Color(34f/255,60f/255,98f/255,.5f),
                fallen?new Color(.25f,.29f,.36f,.66f):new Color(20f/255,38f/255,64f/255,.66f),
                fallen?default:new Color(22f/255,40f/255,68f/255,.6f),rim:rim,rimWidth:acting?1.5f:1);
            _stageBacking.type=Image.Type.Simple; _stageBacking.color=Color.white;
            _stageBacking.material=fallen?null:UIShapes.StageHudGlassMaterial;
            _stageBorder.enabled=false;
            Place(_stageGlow.rectTransform,-8,-8,184,height+16);
            _stageGlow.color=acting?new Color(gold.r,gold.g,gold.b,.5f):ready?new Color(gold.r,gold.g,gold.b,.25f):Color.clear;
            float offset=StagePlateOffset;
            _stageFootTip.enabled=Mathf.Abs(offset)>.01f;
            _stageFootTip.color=_unit.IsEnemy?new Color(1,.55f,.596f,.55f):new Color(.494f,.941f,.863f,.45f);
            Place(_stageFootTip.rectTransform,90-offset,0,12,6);
            _stageActing.enabled=acting&&!fallen;
            _stageActing.color=gold; Place(_stageActing.rectTransform,75,-14,18,10);
            _stageRowPlate.enabled=false; _stageRow.text="";
            // 1px 반사광은 반투명 판의 윗변 안쪽에만 놓는다.
            _stageRowPlate.enabled=true; _stageRowPlate.color=UIShapes.StageGlass(new Color(1,1,1,.22f),UIShapes.StagePanel);
            _stageRowPlate.sprite=UIShapes.RoundedRect(0,Color.white);
            Place(_stageRowPlate.rectTransform,9,0,150,1);
            _stageInnate.enabled=false;
            int strongValue=strong?_unit.GetCombatResource(Codes.Passive.SuryaBeforeSunset.EmpoweredResourceId):0;
            if(_stageStrongValue!=strongValue) {_stageStrongValue=strongValue;_strongShotText.text=strongValue.ToString();}
            float strongWidth=strong?Mathf.Max(16,_strongShotText.preferredWidth):0;
            float strongLeft=158-strongWidth;
            float resourceWidth=resource?Mathf.Max(16,_resourceBadgeText.preferredWidth):0;
            float resourceRight=strong?strongLeft-22:158;
            float resourceLeft=resource?resourceRight-resourceWidth-16:strong?strongLeft-16:158;
            float hpWidth=Mathf.Min(_hpLabel.preferredWidth+2,resourceLeft-10);
            StageLabel(_hpLabel,10,1,fallen?148:hpWidth,30,fallen?15:20,true);
            _hpLabel.fontSizeMin=12; _hpLabel.fontStyle=FontStyles.Bold; _hpLabel.color=Color.white; _hpLabel.outlineWidth=0;
            if(fallen)_hpLabel.text="전투불능";
            StageLabel(_stageShield,16+hpWidth,5,Mathf.Max(0,resourceLeft-20-hpWidth),22,14);
            _stageShield.alignment=TextAlignmentOptions.MidlineLeft;
            _stageShield.color=gold;
            int shieldValue=!fallen&&_unit.ShieldCurr>0?_unit.ShieldCurr:0;
            if(_stageShieldValue!=shieldValue) { _stageShieldValue=shieldValue; _stageShield.text=shieldValue>0?"+"+shieldValue.ToString("N0"):""; }
            Place(_hpTrack.rectTransform,0,30,148,9);
            _hpTrack.sprite=UIShapes.RoundedRect(3,new Color(.03f,.07f,.13f,.45f));
            _hpDamageTrail.color=new Color(1,246f/255,222f/255,.82f);
            float hp=_unit.HpMax>0?(float)_unit.HpCurr/_unit.HpMax:0;
            Color hpLow=_unit.IsEnemy?new Color(224f/255,90f/255,104f/255):hp<.3f?new Color(232f/255,163f/255,61f/255):new Color(40f/255,199f/255,174f/255);
            Color hpHigh=_unit.IsEnemy?new Color(1,154f/255,164f/255):hp<.3f?new Color(247f/255,205f/255,120f/255):new Color(126f/255,240f/255,220f/255);
            _hpFill.sprite=UIShapes.GradientRect(4,9,0,hpHigh,hpLow); _hpFill.type=Image.Type.Simple; _hpFill.color=Color.white;
            for(int i=0;i<_stageTicks.Count;i++)Place(_stageTicks[i].rectTransform,(i+1)*14.8f,0,1,9);
            // 보호막은 HP 오른쪽 끝에 맞춘 3px 띠이며 값은 그대로 읽는다.
            float shield=_unit.HpMax>0?Mathf.Clamp01((float)_unit.ShieldCurr/_unit.HpMax):0;
            _shieldFill.rectTransform.anchorMin=new Vector2(Mathf.Max(0,hp-shield),1);
            _shieldFill.rectTransform.anchorMax=new Vector2(Mathf.Clamp01(hp),1);
            _shieldFill.rectTransform.pivot=Vector2.one;
            _shieldFill.rectTransform.offsetMin=new Vector2(0,-3); _shieldFill.rectTransform.offsetMax=Vector2.zero;
            _shieldFill.color=gold;
            _toughnessTrack.gameObject.SetActive(false);
            Place(_ultRoot,10,44,148,6); _ultRoot.gameObject.SetActive(!fallen);
            _stageOrbWell.enabled=false;
            Place(_stageManaGlow.rectTransform,-6,-6,160,18);_stageManaGlow.color=ready?gold:_unit.IsEnemy?Color.clear:new Color(.49f,.75f,1,.40f);
            _stageManaRest.color=ready?Color.white:Color.clear;
            _stageReserved.enabled=GameManager.Instance?.ActionScheduler?.HasUltimateReserved(_unit)==true;
            // 작은 정사각형을 Simple로 늘리면 안쪽선의 곡면까지 가로로 늘어난다. 실제 트랙 크기로 캐시한다.
            Color track=new(6f/255,14f/255,28f/255,.62f);
            _ultOutline.sprite=UIShapes.GradientRect(148,6,3,track,track,rim:new Color(1,1,1,.12f),rimWidth:1);
            _ultOutline.color=Color.white;
            UIBuild.Stretch(_ultFill.rectTransform);
            _ultFill.type=Image.Type.Filled; _ultFill.fillMethod=Image.FillMethod.Horizontal; _ultFill.fillOrigin=0;
            _ultFill.fillAmount=_unit.UltimateResourceType==BaseEnums.UltimateResourceType.Passive?1:_ultFillAmount;
            Color manaLow=ready?new Color(228f/255,190f/255,93f/255):_unit.IsEnemy?new Color(176f/255,80f/255,106f/255):new Color(74f/255,155f/255,234f/255);
            Color manaHigh=ready?new Color(1,242f/255,194f/255):_unit.IsEnemy?new Color(240f/255,138f/255,160f/255):new Color(158f/255,211f/255,1);
            _ultFill.sprite=UIShapes.GradientRect(148,6,3,manaLow,manaHigh,horizontal:true);
            RefreshManaThreshold();
            _ultFill.color=Color.white;
            _ultMark.transform.SetParent(_canvas.transform,false);
            _ultMark.gameObject.SetActive(resource);
            _ultMark.sprite=UltimateGlyph(_unit,ElementPalette.Parse(_unit.Element));
            _ultMark.color=ElementPalette.ColorFor(_unit.Element);
            Place(_ultMark.rectTransform,resourceLeft,9,13,13);
            StageLabel(_resourceBadgeText,resourceLeft+16,5,resourceWidth,22,16);
            _resourceBadgeText.color=Color.white; _resourceBadgeText.fontStyle=FontStyles.Bold; _resourceBadgeText.outlineWidth=0;
            _resourceBadge.enabled=false;
            _suryaResourcePlate.enabled=false;
            _stageStrongMark.enabled=strong;_stageStrongMark.color=gold;
            Place(_stageStrongMark.rectTransform,strongLeft-16,9,13,13);
            StageLabel(_strongShotText,strongLeft,5,strongWidth,22,16); _strongShotText.fontStyle=FontStyles.Bold; _strongShotText.color=Color.white; _strongShotText.enabled=strong;
            if(!summons)tagWidth=0;
            float start=10;
            int si=0;
            bool overflow=_dotStatuses.Count>_stageStatusSlots;
            _stageOverflow.enabled=false;
            for(int i=0;i<MaxDots;i++)
            {
                bool show=!fallen&&_dotBacks[i].enabled&&_dotBacks[i].gameObject.activeSelf;
                if(show) { Place(_dotBacks[i].rectTransform,start+si++*22,58,18,18); }
                Place(_dots[i].rectTransform,-.1f,0,16.1f,16.1f);
                _dotBacks[i].color=UIShapes.StageGlass(new Color(.03f,.07f,.13f,.38f),UIShapes.StagePanel);
                _dotCountBacks[i].sprite=UIShapes.RoundedRect(6,Color.white);
                _dotCountBacks[i].type=Image.Type.Simple;
                _dotCountBacks[i].color=Color.white;
                _dotCountBacks[i].fillCenter=true;
                // 상태 획득 맥동은 칩에 남기되 알약·숫자의 픽셀 크기는 고정한다.
                Vector3 chipScale=_dotBacks[i].rectTransform.localScale;
                _dotCountBacks[i].rectTransform.localScale=new Vector3(1/chipScale.x,1/chipScale.y,1);
                _dotCountBacks[i].rectTransform.sizeDelta=new Vector2(12,12);
                _dotCountBacks[i].rectTransform.anchoredPosition=new Vector2(4/chipScale.x,-4/chipScale.y);
                _dotCounts[i].color=StageBattleHud.Ink;
                var digit=_dotCounts[i].rectTransform;
                digit.anchorMin=digit.anchorMax=new Vector2(1,0);digit.pivot=new Vector2(1,0);
                digit.sizeDelta=new Vector2(5.4f,9);digit.anchoredPosition=new Vector2(-.5f,1);
                if(show&&overflow&&i==_stageStatusSlots-1)
                {
                    _dots[i].enabled=false;
                    StageLabel(_stageOverflow,start+(si-1)*22,58,18,18,9);
                    _stageOverflow.alignment=TextAlignmentOptions.Center;
                    int more=_dotStatuses.Count-(_stageStatusSlots-1);
                    if(_stageOverflowCount!=more){_stageOverflowCount=more;_stageOverflow.text="+"+more;}
                    _stageOverflow.color=Color.white;_stageOverflow.enabled=true;
                }
            }
            StageLabel(_stageSummons,158-tagWidth,58,tagWidth,18,12);
            if(_stageSummons.text!=(summons?summonText:""))_stageSummons.text=summons?summonText:"";
            _stageSummons.overflowMode=TextOverflowModes.Ellipsis;
            _stageSummons.color=new Color(.918f,.945f,.973f); _stageSummons.outlineWidth=0;
            _stageSummons.alignment=TextAlignmentOptions.MidlineRight;
            Place(_stageSummonPlate.rectTransform,158-tagWidth,54,tagWidth,18);
            _stageSummonPlate.color=UIShapes.StageGlass(new Color(1,1,1,.12f),UIShapes.StagePanel); _stageSummonPlate.enabled=summons;
            UpdateStageElements(fallen,px);
            _group.alpha=_dragPicked?0f:1f; _stageHudFrame=Time.frameCount; _stageHudStale=false;
        }

        private void UpdateStageElements(bool fallen,float px)
        {
            if(_stageAura==null)return;
            var elements=_stageElements; elements.Clear();
            foreach(var element in _unit.AttachedElements)
            {
                if(element==BaseEnums.UnitElement.Void)continue;
                if(elements.Count>=_elementBadges.Length)break;
                elements.Add(element);
            }
            var root=(RectTransform)_stageAura.transform;
            root.pivot=new Vector2(.5f,1); root.sizeDelta=new Vector2(120,36);
            Vector3 crown=_stageFigure?.Frames?.Ready==true?_stageFigure.Frames.CrownWorld:transform.position;
            Vector3 screen=Camera.main.WorldToScreenPoint(crown);
            Vector2 pixel=new(960+(screen.x-Screen.width*.5f)/(Screen.height/1080f),(Screen.height-screen.y)/(Screen.height/1080f)-46);
            ResolveStageBadgeOffset(pixel,elements.Count);
            pixel+=_stageBadgeOffset;
            root.position=StageLayout.PixelToWorld(pixel,Camera.main); root.rotation=Quaternion.identity;
            Vector3 parent=root.parent.lossyScale; root.localScale=new Vector3(px/parent.x,px/parent.y,px/parent.z);
            for(int i=0;i<_elementBadges.Length;i++)
            {
                bool show=!fallen&&i<elements.Count;
                _elementBadges[i].enabled=show;
                _stageAuraWells[i].gameObject.SetActive(show); _stageAuraGlows[i].gameObject.SetActive(show);
                if(!show)continue;
                Color color=ElementPalette.ColorFor(elements[i].ToString());
                float x=60-(elements.Count*42-6)*.5f+i*42;
                Place(_stageAuraWells[i].rectTransform,x,0,36,36);
                _stageAuraWells[i].sprite=UIShapes.StageGlassRect(36,36,18,new Color(34f/255,60f/255,98f/255,.8f),new Color(16f/255,30f/255,52f/255,.86f),rim:Color.Lerp(color,Color.white,.25f),rimWidth:1.5f);
                Place(_stageAuraGlows[i].rectTransform,x-10,-10,56,56); _stageAuraGlows[i].color=color;
                Place(_elementBadges[i].rectTransform,x+6,6,24,24);
                _elementBadges[i].sprite=UltimateGlyph(null,elements[i]); _elementBadges[i].color=color;
            }
        }

        private static void StageLabel(TextMeshPro label, float x, float y, float width, float height, float font, bool autoSize = false)
        {
            Place(label.rectTransform, x, y, width, height);
            Vector3 position = label.rectTransform.localPosition; position.z = -.02f;
            label.rectTransform.localPosition = position;
            label.isOrthographic = true;
            label.overflowMode = TextOverflowModes.Overflow;
            if (label.enableAutoSizing != autoSize) label.enableAutoSizing = autoSize;
            if (label.fontSizeMin != font - 2f) label.fontSizeMin = font - 2f;
            label.fontSizeMax = font;
            if (!autoSize) label.fontSize = font;
            label.alignment = TextAlignmentOptions.MidlineLeft;
        }

        private static Sprite StagePortrait(Sprite source)
        {
            if (source == null) return null;
            if (StagePortraits.TryGetValue(source, out var cached)) return cached;
            var rt = RenderTexture.GetTemporary(source.texture.width, source.texture.height, 0);
            var active = RenderTexture.active;
            Graphics.Blit(source.texture, rt); RenderTexture.active = rt;
            var read = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); read.Apply();
            RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            var texture = new Texture2D(118, 112, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            Rect area = source.textureRect;
            float scale = Mathf.Max(118f / area.width, 112f / area.height);
            float cropX = (area.width - 118f / scale) * .5f, cropY = (area.height - 112f / scale) * .14f;
            for (int y = 0; y < 112; y++) for (int x = 0; x < 118; x++)
            {
                Color color = read.GetPixelBilinear((area.x + cropX + x / scale) / read.width,
                    (area.yMax - cropY - (111f - y) / scale) / read.height);
                color.a *= Mathf.Clamp01(y / (112f * .3f));
                if (y > 100 && (x < 12 || x > 105))
                    color.a *= Mathf.Clamp01(12.5f - Vector2.Distance(new Vector2(x, y), new Vector2(x < 12 ? 12 : 105, 100)));
                texture.SetPixel(x, y, color);
            }
            Destroy(read); texture.Apply();
            return StagePortraits[source] = Sprite.Create(texture, new Rect(0, 0, 118, 112), new Vector2(.5f, .5f), 100f);
        }

        private static Sprite StageRing(int count, bool dotted)
        {
            int key = count * 2 + (dotted ? 1 : 0);
            if (StageRings.TryGetValue(key, out Sprite sprite) && sprite != null) return sprite;
            var texture = new Texture2D(128, 128, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            {
                Vector2 p = new(x - 63.5f, y - 63.5f);
                float angle = Mathf.Repeat(Mathf.Atan2(p.x, p.y) / (2f * Mathf.PI), 1f);
                float r = p.magnitude;
                // SVG 42px의 r18·선3(상시는1.8)과 둘레상의 간격3px/점선2:3.5.
                float alpha = Mathf.Clamp01((dotted ? 1.8f : 3f) * 128f / 84f + .5f - Mathf.Abs(r - 18f * 128f / 42f));
                float on = dotted ? 2f / 5.5f : 1f - 3f * count / (2f * Mathf.PI * 18f);
                if (count > 1 && Mathf.Repeat(angle * count, 1f) > Mathf.Clamp01(on)) alpha = 0f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            texture.Apply();
            sprite = Sprite.Create(texture, new Rect(0f, 0f, 128f, 128f), new Vector2(.5f, .5f), 128f);
            StageRings[key] = sprite;
            return sprite;
        }

        private static Sprite StageCardGlow()
        {
            if(_stageGlowSprite!=null)return _stageGlowSprite;
            var texture=new Texture2D(154,186,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
            for(int y=0;y<186;y++)for(int x=0;x<154;x++)
            {
                Vector2 q=new(Mathf.Abs(x-76.5f)-47f,Mathf.Abs(y-92.5f)-63f);
                float distance=new Vector2(Mathf.Max(q.x,0),Mathf.Max(q.y,0)).magnitude+Mathf.Min(Mathf.Max(q.x,q.y),0)-12f;
                float alpha=distance>0?Mathf.Exp(-distance*distance/50f)*.5f:0;
                texture.SetPixel(x,y,new Color(1,1,1,alpha));
            }
            texture.Apply();return _stageGlowSprite=Sprite.Create(texture,new Rect(0,0,154,186),new Vector2(.5f,.5f),100);
        }
    }
}
