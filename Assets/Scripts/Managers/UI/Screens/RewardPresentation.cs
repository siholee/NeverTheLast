using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Codes.Base;
using Entities;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    /// <summary>보상 화면에만 적용하는 면·색·치수. 상점과 공용 보급의 스타일은 건드리지 않는다.</summary>
    internal static class RewardPresentation
    {
        internal static readonly Color Navy = Hex("1D2A4E"), Blue = Hex("21365C"), Gold = Hex("D9B76A"),
            Paper = Hex("F7F9FC"), Ink = Hex("1B2433"), Muted = Hex("5B6577");
        internal static Color Hex(string value) { ColorUtility.TryParseHtmlString("#" + value, out var c); return c; }
        // Linear 프로젝트에서도 웹 시안의 sRGB 합성 농도를 유지한다. 새 재질·렌더 패스는 만들지 않는다.
        internal static Color Scrim(float alpha) => UIShapes.StageGlass(new Color(10/255f,16/255f,34/255f,alpha),new Color(.7f,.75f,.82f));
        internal static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        }
        internal static TextMeshProUGUI Text(string name, Transform parent, string text, float size,
            Color color, float x, float y, float w, float h, bool bold = false)
        {
            var label = UIBuild.Text(name, parent, text, size, color, TextAlignmentOptions.MidlineLeft, true);
            Place(label.rectTransform, x, y, w, h);
            if (bold) label.fontStyle = FontStyles.Bold;
            if (color.r > .65f && color.g > .6f) GameTermLinks.Attach(label, linkColor:color);
            return label;
        }
        internal static Image Surface(string name, Transform parent, float x, float y, float w, float h,
            Color fill, int radius = 12)
        {
            var image = UIBuild.Solid(name, parent, Color.white);
            image.sprite = UIShapes.RoundedRect(radius, fill); image.raycastTarget = false;
            Place(image.rectTransform, x, y, w, h); return image;
        }
        internal static Button Button(string name, Transform parent, string text, Action click,
            float x, float y, float width, bool primary = false)
        {
            var button = UIBuild.Button(name, parent, text, click, primary, 24);
            Place(button.image.rectTransform, x, y, width, 76);
            button.image.sprite = UIShapes.RoundedRect(14, primary ? Blue : new Color(.957f,.969f,.984f,.1f),
                new Color(1,1,1,primary ? .55f : .4f), primary ? 2 : 1);
            var label = button.GetComponentInChildren<TextMeshProUGUI>(); label.color = Color.white;
            var style = button.GetComponent<UIButtonStyle>();
            style.LightFeedback = true;
            style.DisabledSurfaceOverride = UIShapes.RoundedRect(14, primary ? Hex("53617B") : new Color(1,1,1,.06f), new Color(1,1,1,.2f), 1);
            style.DisabledInkOverride = new Color(1,1,1,.55f);
            if (primary) UIBuild.Elevate(button.image, 12, .4f, 6);
            // 첫 프레임부터 비활성이어도 재활성화 때 이 화면의 면으로 돌아와야 한다.
            UIButtonStyle.Attach(button);
            return button;
        }
    }

    /// <summary>470×640 기준 카드. 긴 효과만 내부 스크롤하고 메타·추천은 항상 남긴다.</summary>
    internal sealed class RewardChoiceCard
    {
        private readonly Image _root, _head, _seal, _art, _tier, _selected, _outline, _glow, _upper, _divider;
        private readonly Image[] _pips = new Image[5];
        private readonly TextMeshProUGUI _name, _meta, _summary, _tags, _tierLabel, _upperLabel, _recommendLabel;
        private readonly ScrollRect _description;
        private readonly RectTransform _recommend;
        private readonly List<GameObject> _recommendEntries = new();
        private readonly List<GameObject> _tagEntries = new();
        private float _x;
        private RewardDef _reward;
        private bool _chosen, _claimed;
        private readonly bool _mini;
        internal RectTransform Rect => _root.rectTransform;
        internal RewardChoiceCard(Transform parent, int index, Action<int> pick, bool mini = false)
        {
            _mini = mini;
            _root = UIBuild.Solid(mini ? "ReceiveCode" : $"Reward{index}", parent, Color.white);
            _root.sprite = UIShapes.RoundedRect(18, RewardPresentation.Paper);
            if (pick != null) { UIBuild.OnClick(_root.gameObject, () => pick(index)); UICardReveal.Attach(_root.gameObject, index); }
            _root.raycastTarget = pick != null;
            _glow = RewardPresentation.Surface("SelectionGlow", _root.transform, -9,-9,488,658, new Color(.85f,.718f,.416f,.16f), 24);
            _glow.transform.SetAsFirstSibling();
            // 배경 머리의 윗모서리만 카드 반경과 맞추고 아래는 종이 면과 곧게 이어진다.
            _head = RewardPresentation.Surface("Header", _root.transform, 0,0,470,232, Color.white,18);
            _head.sprite = UIShapes.GradientRect(470,232,18,RewardPresentation.Hex("2B3C68"),RewardPresentation.Hex("151F3C"));
            _head.type = Image.Type.Simple;
            RewardPresentation.Surface("HeaderBase",_head.transform,0,214,470,18,RewardPresentation.Hex("151F3C"),0);
            _tier = RewardPresentation.Surface("Tier",_root.transform,20,18,54,30,Color.white,7);
            _tierLabel = RewardPresentation.Text("TierLabel",_tier.transform,"",16,RewardPresentation.Ink,0,0,54,30,true);
            _tierLabel.alignment = TextAlignmentOptions.Center;
            _meta = RewardPresentation.Text("Meta",_root.transform,"",14,Color.white,340,18,110,30,true);
            _meta.alignment = TextAlignmentOptions.Center; GameTermLinks.Attach(_meta, preferParentClick:true, hideUnderline:true);
            var metaPlate=RewardPresentation.Surface("MetaChip",_root.transform,340,18,110,30,Color.clear,7);
            metaPlate.sprite=UIShapes.RoundedRect(7,Color.clear,new Color(1,1,1,.35f),1);metaPlate.transform.SetSiblingIndex(_meta.transform.GetSiblingIndex());
            _seal = RewardPresentation.Surface("ArtTile",_root.transform,176,38,118,118,RewardPresentation.Hex("25365F"),26);
            _seal.rectTransform.pivot = new Vector2(.5f,.5f); _seal.rectTransform.anchoredPosition = new Vector2(235,-97);
            _seal.rectTransform.localEulerAngles = new Vector3(0,0,45);
            _art = UIBuild.Solid("Art",_root.transform,Color.white); _art.preserveAspect=true; _art.type=Image.Type.Simple;_art.raycastTarget=false;
            RewardPresentation.Place(_art.rectTransform,203,65,64,64);
            for(int i=0;i<5;i++)
            {
                _pips[i]=RewardPresentation.Surface("TierPip"+i,_root.transform,195+i*18,200,10,10,Color.white,0);
                _pips[i].rectTransform.localEulerAngles=new Vector3(0,0,45);
            }
            _name=RewardPresentation.Text("Name",_root.transform,"",30,RewardPresentation.Ink,30,250,410,48,true);
            GameTermLinks.Attach(_name,preferParentClick:true);
            _tags=RewardPresentation.Text("Tags",_root.transform,"",15,RewardPresentation.Navy,30,304,410,28,true);
            GameTermLinks.Attach(_tags,preferParentClick:true);
            RectTransform content=UIBuild.ScrollArea("RewardDescription",_root.transform,out _description);
            RewardPresentation.Place((RectTransform)_description.transform,30,348,410,142);
            _summary=UIBuild.Text("Summary",content,"",21,RewardPresentation.Ink,TextAlignmentOptions.TopLeft,true);
            _summary.overflowMode=TextOverflowModes.Overflow;_summary.richText=true;
            GameTermLinks.Attach(_summary,preferParentClick:true);
            UIBuild.Anchor(_summary.rectTransform,new Vector2(0,1),Vector2.one);
            _summary.rectTransform.pivot=new Vector2(.5f,1);
            _upper=RewardPresentation.Surface("UpperCode",_root.transform,30,492,410,40,RewardPresentation.Hex("E8EDF5"),8);
            _upperLabel=RewardPresentation.Text("UpperLabel",_upper.transform,"",17,RewardPresentation.Navy,12,0,386,40,true);
            var upperArrow=UIBuild.Icon("UpperArrow",_upper.transform,UIIcon.Arrow,RewardPresentation.Navy);RewardPresentation.Place(upperArrow.rectTransform,90,14,12,12);
            GameTermLinks.Attach(_upperLabel,preferParentClick:true);
            _divider=RewardPresentation.Surface("RecommendationRule",_root.transform,30,548,410,1,RewardPresentation.Hex("E1E6EF"),0);
            _recommendLabel=RewardPresentation.Text("RecommendationTitle",_root.transform,"추천 아군",14,RewardPresentation.Muted,30,558,410,24,true);
            _recommend=UIBuild.Container("Recommendations",_root.transform);RewardPresentation.Place(_recommend,30,590,410,40);
            _selected=RewardPresentation.Surface("Selected",_root.transform,360,246,94,34,RewardPresentation.Gold,17);
            var check=UIBuild.Icon("Check",_selected.transform,UIIcon.Check,RewardPresentation.Navy);RewardPresentation.Place(check.rectTransform,8,8,18,18);
            RewardPresentation.Text("SelectedLabel",_selected.transform,"선택",15,RewardPresentation.Navy,34,0,52,34,true);
            _outline=RewardPresentation.Surface("SelectionBorder",_root.transform,0,0,470,640,Color.clear,18);
            _outline.sprite=UIShapes.RoundedRect(18,Color.clear,RewardPresentation.Gold,4);
            SetSelected(false);
        }
        internal void Layout(int column,int row,int columns,int rows)
        {
            _x=(columns<=3?(1530-(columns*510-40))*.5f:20)+column*510; RewardPresentation.Place(Rect,_x,18,470,640);
        }
        internal void SetSelected(bool selected, bool dim = false)
        {
            _chosen=selected;
            _selected.gameObject.SetActive(selected);_outline.gameObject.SetActive(selected);_glow.gameObject.SetActive(selected);
            if(!_mini)Rect.anchoredPosition=new Vector2(_x,selected ? -4 : -18);
            // 알파로 흐리지 않고 중성의 얇은 막으로만 밝기·채도를 낮춘다.
            _root.color=_claimed ? new Color(.78f,.82f,.88f,1) : Color.white;
            if(_dim==null) { _dim=RewardPresentation.Surface("UnselectedShade",_root.transform,0,0,470,640,new Color(.12f,.15f,.22f,.1f),18); }
            _dim.gameObject.SetActive(dim&&!selected);
        }
        private Image _dim;
        internal void SetPurchaseState(bool claimed,int price)
        {
            _claimed=claimed;
            _root.color=claimed ? new Color(.78f,.82f,.88f,1) : Color.white;
            if(claimed)_meta.text="획득 완료";
            else if(_reward!=null)_meta.text=_reward.IsCodeReward ? "보상 코드" : "보상";
        }
        internal void Bind(RewardDef reward)
        {
            _reward=reward;_root.gameObject.SetActive(reward!=null);if(reward==null)return;
            _claimed=false;_root.GetComponent<UICardReveal>()?.Replay();
            _name.text=reward.displayName;_meta.text=reward.IsCodeReward?"보상 코드":"보상";
            Color tier=reward.tier>=4 ? RewardPresentation.Gold : RewardPresentation.Hex("F4F7FB");
            _tier.sprite=UIShapes.RoundedRect(7,tier);_tierLabel.text=$"T{reward.tier}";_tier.gameObject.SetActive(reward.IsCodeReward);
            _seal.sprite=UIShapes.RoundedRect(26,RewardPresentation.Hex("25365F"),tier,3);
            for(int i=0;i<5;i++) { _pips[i].gameObject.SetActive(reward.IsCodeReward);_pips[i].color=i<reward.tier?tier:new Color(1,1,1,.2f); }
            _tags.text="";
            foreach(var entry in _tagEntries)UnityEngine.Object.Destroy(entry);_tagEntries.Clear();
            if(reward.IsCodeReward)
            {
                float x=30;
                foreach(var tag in UnitTagCatalog.Resolve(RewardCodeCatalog.TagsOf(reward.codeId)))
                {
                    float width=Mathf.Clamp(tag.Name.Length*16+22,54,180);
                    var chip=RewardPresentation.Surface("TagChip",_root.transform,x,304,width,28,RewardPresentation.Hex("E6ECF5"),7);_tagEntries.Add(chip.gameObject);
                    var label=RewardPresentation.Text("TagLabel",chip.transform,tag.Name,15,RewardPresentation.Navy,10,0,width-20,28,true);
                    GameTermLinks.Attach(label,preferParentClick:true);x+=width+8;
                }
            }
            // 기존 링크 마크업을 건드리지 않고 표시 문자열의 숫자만 강조한다.
            string description=reward.description??"";
            _summary.text=Regex.Replace(description,@"(<[^>]+>)|([+−\-]?\d+(?:\.\d+)?(?:%p|%|배|회|턴|개|칸)?)",m=>m.Groups[1].Success?m.Value:$"<b><color=#1D2A4E>{m.Value}</color></b>");
            int upper=reward.IsCodeReward?RewardCodeCatalog.UpperOf(reward.codeId):0;
            _upper.gameObject.SetActive(upper>0);_upperLabel.text=upper>0?"상위 코드    "+RewardCodeFlow.NameOf(upper):"";
            RewardPresentation.Place((RectTransform)_description.transform,30,348,410,upper>0?132:184);
            Canvas.ForceUpdateCanvases();float height=Mathf.Max(1,_summary.GetPreferredValues(_summary.text,390,0).y);
            _summary.rectTransform.sizeDelta=new Vector2(-20,height);_summary.rectTransform.anchoredPosition=Vector2.zero;
            _description.content.sizeDelta=new Vector2(0,Mathf.Max(_description.viewport.rect.height,height+8));_description.verticalNormalizedPosition=1;
            _art.sprite=reward.IsCodeReward?UILineIcons.Get(UIArtDirection.CodeIcon(reward.codeId)):reward.item!=null?ItemTooltip.LoadArt(reward.item):
                string.IsNullOrWhiteSpace(reward.artPath)?null:Resources.Load<Sprite>(reward.artPath);
            bool line=reward.IsCodeReward;
            if(_art.sprite==null) { _art.sprite=UILineIcons.Get(reward.item?.IsTonic==true||reward.item?.IsNectar==true?UIIcon.Flask:reward.IsHealingReward||reward.IsRevivalReward?UIIcon.Heart:UIIcon.Supply);line=true; }
            _art.color=Color.white;
            RewardPresentation.Place(_art.rectTransform,line?203:183,line?65:45,line?64:104,line?64:104);
            foreach(var entry in _recommendEntries)UnityEngine.Object.Destroy(entry);_recommendEntries.Clear();
            _recommendLabel.gameObject.SetActive(reward.IsCodeReward);
            _divider.gameObject.SetActive(reward.IsCodeReward);
            if(!reward.IsCodeReward) return;
            var matches=RewardCodeFlow.Party().Where(u=>CodeGuideCatalog.TryMatch(u.ID>0?u.ID:u.LastActiveId,reward.codeId,out _,out _))
                .OrderByDescending(u=>{CodeGuideCatalog.TryMatch(u.ID>0?u.ID:u.LastActiveId,reward.codeId,out var p,out _);return p==CodeGuideCatalog.PhaseOfStage(GameManager.Instance?.RoundManager?.Stage??1);}).ToList();
            if(matches.Count==0)
            {
                var empty=RewardPresentation.Text("NoRecommendation",_recommend,"이번 파티에 맞춤 추천이 없습니다.",16,RewardPresentation.Muted,0,0,410,36);_recommendEntries.Add(empty.gameObject);
            }
            float recommendationX=0;
            for(int i=0;i<Mathf.Min(2,matches.Count);i++)
            {
                var unit=matches[i];CodeGuideCatalog.TryMatch(unit.ID>0?unit.ID:unit.LastActiveId,reward.codeId,out var phase,out bool ladder);
                var entry=UIBuild.Container("RecommendedAlly",_recommend);RewardPresentation.Place(entry,recommendationX,0,200,36);_recommendEntries.Add(entry.gameObject);
                var portrait=RewardPresentation.Surface("Portrait",entry,0,0,36,36,Color.white,18);
                portrait.sprite=UIShapes.RoundedRect(18,Color.white);portrait.gameObject.AddComponent<Mask>().showMaskGraphic=false;
                var art=UIBuild.Solid("PortraitArt",portrait.transform,Color.white);UIBuild.Stretch(art.rectTransform);art.sprite=UIPortraitCrop.Face(SpriteResource.LoadPortrait(unit.PortraitPath));art.raycastTarget=false;
                var name=RewardPresentation.Text("Name",entry,unit.UnitName,17,RewardPresentation.Ink,44,0,90,36,true);
                float nameWidth=name.GetPreferredValues(unit.UnitName).x;name.rectTransform.sizeDelta=new Vector2(nameWidth,36);
                string phaseText=CodeGuideCatalog.PhaseName(phase)+(ladder?"부터":"");
                float phaseWidth=phaseText.Length*13+14;
                var chip=RewardPresentation.Surface("Phase",entry,44+nameWidth+6,6,phaseWidth,24,RewardPresentation.Hex("E6ECF5"),5);
                var phaseLabel=RewardPresentation.Text("PhaseLabel",chip.transform,phaseText,13,RewardPresentation.Navy,0,0,phaseWidth,24,true);phaseLabel.alignment=TextAlignmentOptions.Center;
                recommendationX+=44+nameWidth+6+phaseWidth+22;
            }
            if(matches.Count>2) _recommendLabel.text=$"추천 아군 · 외 {matches.Count-2}명";else _recommendLabel.text="추천 아군";
        }
    }

    /// <summary>보상 전용 수신 화면. 선택은 미리보기, 지급은 장착 확정에서만 수행한다.</summary>
    internal sealed class RewardReceiveView
    {
        private readonly RectTransform _root;
        private readonly List<TargetCard> _cards=new();
        private readonly RewardChoiceCard _code;
        private readonly Button _confirm;
        private readonly TextMeshProUGUI _note;
        private readonly Action<Unit> _pick;
        private Unit _selected;
        internal bool IsActive=>_root.gameObject.activeSelf;
        internal void SetActive(bool active)=>_root.gameObject.SetActive(active);
        internal RewardReceiveView(Transform parent,Action<Unit> pick,Action back)
        {
            _pick=pick;_root=UIBuild.Container("RewardReceive",parent);UIBuild.Stretch(_root);
            var backButton=RewardPresentation.Button("Back",_root,"‹",back,120,82,56);
            backButton.image.rectTransform.sizeDelta=new Vector2(56,56);
            var caption=RewardPresentation.Text("ReceiveCaption",_root,"보상 코드 · 받을 아군",17,RewardPresentation.Hex("E6C77E"),204,56,900,30,true);
            GameTermLinks.Attach(caption, hideUnderline:true);
            RewardPresentation.Text("ReceiveTitle",_root,"누구에게 장착할까요?",44,Color.white,204,92,1100,64,true);
            RewardPresentation.Text("ReceiveCodeLabel",_root,"받을 코드",15,new Color(1,1,1,.75f),120,202,380,28,true);
            _code=new RewardChoiceCard(_root,0,null,true);RewardPresentation.Place(_code.Rect,120,242,470,640);_code.Rect.localScale=Vector3.one*(380f/470f);
            RewardPresentation.Text("SlotGuide",_root,"코드 칸은 아군마다 7칸입니다.\n가득 찼다면 개인 보관함으로 받습니다.",18,new Color(1,1,1,.8f),120,784,380,70);
            RewardPresentation.Text("PartyLabel",_root,"받을 아군",15,new Color(1,1,1,.75f),560,202,1240,28,true);
            for(int i=0;i<5;i++)_cards.Add(new TargetCard(_root,i,Select));
            RewardPresentation.Button("RewardList",_root,"보상 목록",back,1180,930,260);
            _confirm=RewardPresentation.Button("ConfirmTarget",_root,"장착 확정",()=>{if(_selected!=null)_pick(_selected);},1460,930,340,true);
            _note=RewardPresentation.Text("PurchaseNote",_root,"",18,Color.white,1000,888,800,30);_note.alignment=TextAlignmentOptions.Right;
            var navigation=_root.gameObject.AddComponent<RewardNavigation>();
            navigation.Move=direction=>
            {
                int current=_cards.FindIndex(c=>c.Unit==_selected);
                int count=_cards.Count(c=>c.Unit!=null);
                if(count>0)Select(_cards[(current+(direction.x<0?-1:1)+count)%count].Unit);
            };
            navigation.Submit=()=>{if(_confirm.interactable)_confirm.onClick.Invoke();};navigation.Cancel=back;
            SetActive(false);
        }
        internal bool Show(IReadOnlyList<Unit> units,int codeId,string note)
        {
            if(units==null||units.Count==0)return false;
            _selected=null;_confirm.interactable=false;_note.text=note??"";
            _code.Bind(RewardManager.BuildCodeReward(RewardCodeCatalog.Find(codeId)));
            for(int i=0;i<_cards.Count;i++)_cards[i].Bind(i<units.Count?units[i]:null,codeId);
            SetActive(true);return true;
        }
        private void Select(Unit unit)
        {
            _selected=unit;_confirm.interactable=unit!=null;
            foreach(var card in _cards)card.Select(unit);
        }
        private sealed class TargetCard
        {
            private readonly Image _root,_portrait,_check,_border,_result,_recommendChip,_elementChip;
            private readonly Image[] _slots=new Image[7];
            private readonly TextMeshProUGUI _name,_count,_preview,_recommend,_element;
            private Unit _unit;private int _codeId;
            internal Unit Unit=>_unit;
            internal TargetCard(Transform parent,int index,Action<Unit> select)
            {
                _root=RewardPresentation.Surface("Target",parent,560+index*252,242,232,520,RewardPresentation.Paper,16);_root.raycastTarget=true;
                UIBuild.OnClick(_root.gameObject,()=>select(_unit));
                var well=RewardPresentation.Surface("PortraitWell",_root.transform,0,0,232,300,RewardPresentation.Hex("E6ECF5"),16);
                well.gameObject.AddComponent<Mask>().showMaskGraphic=true;
                _portrait=UIBuild.Solid("Portrait",well.transform,Color.white);UIBuild.Stretch(_portrait.rectTransform);_portrait.raycastTarget=false;_portrait.type=Image.Type.Simple;
                _elementChip=RewardPresentation.Surface("Element",_root.transform,12,14,76,28,RewardPresentation.Navy,7);
                _element=RewardPresentation.Text("ElementLabel",_elementChip.transform,"",14,Color.white,0,0,76,28,true);_element.alignment=TextAlignmentOptions.Center;
                _recommendChip=RewardPresentation.Surface("RecommendationChip",_root.transform,12,260,110,30,RewardPresentation.Hex("F4F7FB"),7);
                _recommend=RewardPresentation.Text("Recommended",_recommendChip.transform,"",14,RewardPresentation.Navy,0,0,110,30,true);_recommend.alignment=TextAlignmentOptions.Center;
                _name=RewardPresentation.Text("Name",_root.transform,"",26,RewardPresentation.Ink,18,316,196,40,true);
                _count=RewardPresentation.Text("SlotCount",_root.transform,"",17,RewardPresentation.Muted,18,366,196,30);
                for(int i=0;i<7;i++)_slots[i]=RewardPresentation.Surface("Slot"+i,_root.transform,18+i*28,408,22,12,RewardPresentation.Hex("DCE3EE"),4);
                _result=RewardPresentation.Surface("Result",_root.transform,16,442,200,62,RewardPresentation.Hex("E2F4EF"),8);
                _preview=RewardPresentation.Text("Preview",_result.transform,"",17,RewardPresentation.Hex("137A68"),10,4,180,54,true);
                _preview.enableAutoSizing=true;_preview.fontSizeMin=14;_preview.fontSizeMax=17;
                _check=RewardPresentation.Surface("Selected",_root.transform,180,14,36,36,RewardPresentation.Gold,18);
                var check=UIBuild.Icon("Check",_check.transform,UIIcon.Check,RewardPresentation.Navy);UIBuild.Stretch(check.rectTransform,8,8);
                _border=RewardPresentation.Surface("SelectionBorder",_root.transform,0,0,232,520,Color.clear,16);_border.sprite=UIShapes.RoundedRect(16,Color.clear,RewardPresentation.Gold,4);
            }
            internal void Bind(Unit unit,int codeId)
            {
                _unit=unit;_codeId=codeId;_root.gameObject.SetActive(unit!=null);if(unit==null)return;
                _name.text=unit.UnitName;_count.text=$"코드 칸 {unit.RewardCodeIds.Count} / 7";
                _portrait.sprite=ScreenKit.PortraitWindow(SpriteResource.LoadPortrait(unit.PortraitPath),232f/300);
                _element.text=CompanionUI.Element(unit.Element);_element.color=Color.white;
                _elementChip.sprite=UIShapes.RoundedRect(7,CompanionUI.ElementInk(unit.Element));
                bool recommended=CodeGuideCatalog.TryMatch(unit.ID>0?unit.ID:unit.LastActiveId,codeId,out var phase,out bool ladder);
                _recommend.text=recommended?CodeGuideCatalog.PhaseName(phase)+(ladder?"부터":"")+" 추천":"";
                _recommendChip.gameObject.SetActive(recommended);
                unit.CanReceiveRewardCode(codeId,out int replaces,out _,out _);
                bool stored=replaces==0&&unit.FreeRewardCodeSlots==0;
                _preview.text=replaces>0?RewardCodeFlow.ReceivePreview(codeId,unit):stored?"보관함으로 받기":"빈 칸에 장착";
                // 판정 문구는 유지하고 활성화/기존 코드 보관을 의미 단위로 나눈다.
                if(replaces>0)_preview.text=_preview.text.Replace(" · "," ·\n");
                _preview.color=stored?RewardPresentation.Muted:RewardPresentation.Hex("137A68");
                _result.sprite=UIShapes.RoundedRect(8,RewardPresentation.Hex(stored?"E9EDF2":"E2F4EF"));Select(null);
            }
            internal void Select(Unit unit)
            {
                if(_unit==null)return;bool selected=_unit==unit;_check.gameObject.SetActive(selected);_border.gameObject.SetActive(selected);
                _root.rectTransform.anchoredPosition=new Vector2(_root.rectTransform.anchoredPosition.x,selected?-232:-242);
                _unit.CanReceiveRewardCode(_codeId,out int replaces,out _,out _);
                int next=replaces>0?_unit.RewardCodeSlots.ToList().IndexOf(replaces):_unit.RewardCodeSlots.ToList().IndexOf(0);
                for(int i=0;i<7;i++)_slots[i].sprite=UIShapes.RoundedRect(4,selected&&i==next?RewardPresentation.Gold:_unit.RewardCodeSlots[i]>0?RewardPresentation.Navy:RewardPresentation.Hex("DCE3EE"));
            }
        }
    }

    /// <summary>표시 중인 보상 판에서만 메뉴 입력을 읽는다. 값 비교 외 프레임 할당은 하지 않는다.</summary>
    internal sealed class RewardNavigation : MonoBehaviour
    {
        private readonly UINavInput _input=new();
        internal Action<Vector2Int> Move;
        internal Action Submit,Cancel,Info;
        internal Func<bool> Available;
        private void OnEnable()=>_input.Reset();
        private void Update()
        {
            if(GameManager.Instance?.uiManager?.IsOverlayOpen==true||Available?.Invoke()==false)return;
            _input.Poll();
            if(_input.Move!=Vector2Int.zero)Move?.Invoke(_input.Move);
            if(_input.Submit)Submit?.Invoke();
            if(_input.Cancel)Cancel?.Invoke();
            if(_input.Info)Info?.Invoke();
        }
    }
}
