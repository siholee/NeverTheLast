using System;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Entities;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    /// <summary>가로 보상 카드에서 효과를 비교하고, 선택 후 하단 확정 버튼으로 받는다.</summary>
    public class RewardScreen : ModalScreen
    {
        /// <summary>선택 카드와 대상 지정에 같은 전면 공간을 사용한다.</summary>
        private const float PickerHeight = 994f;

        protected override bool FullScreenPresentation => true;
        protected override string CanvasName => "RewardCanvas";
        protected override int SortingOrder => 70;
        protected override bool AlignToScreenFrame => false;
        protected override string Title => "보상 선택";
        protected override string Caption => "REWARD";
        protected override Vector2 AnchorMin => new(0.03f, 0.04f);
        protected override Vector2 AnchorMax => new(0.97f, 0.96f);

        private readonly List<RewardChoiceCard> _cards = new();
        private List<RewardDef> _rewards = new();
        private RectTransform _cardsRoot;
        private ScrollRect _cardsScroll;
        private UnitTargetPicker _targetPicker;
        private RewardCodeFlow _codeFlow;
        private Button _reroll;
        private TextMeshProUGUI _rerollLabel;
        private RewardDef _pendingTargetReward;
        private RectTransform _footer;
        private Button _confirm;
        private Button _continue;
        private TextMeshProUGUI _selectionHint;
        private int _selectedIndex=-1;

        private RectTransform _heading;
        private TextMeshProUGUI _ticketBadge, _pageLabel;
        private Button _previousPage, _nextPage;
        private int _firstVisible=-1;
        protected override void Build()
        {
            _heading=UIBuild.Container("RewardHeading",Body);UIBuild.Stretch(_heading);
            RewardPresentation.Text("Victory",_heading,"☆  전투 승리",18,RewardPresentation.Hex("E6C77E"),215,76,800,28,true);
            RewardPresentation.Text("Title",_heading,"보상 선택",48,Color.white,215,110,1100,70,true);
            _cardsRoot=UIBuild.ScrollArea("RewardCards",Body,out _cardsScroll);
            RewardPresentation.Place((RectTransform)_cardsScroll.transform,195,196,1610,682);
            _cardsScroll.vertical=false;_cardsScroll.horizontal=true;
            _cardsScroll.verticalScrollbar.gameObject.SetActive(false);
            _cardsRoot.anchorMin=_cardsRoot.anchorMax=new Vector2(0,1);_cardsRoot.pivot=new Vector2(0,1);
            for(int i=0;i<RewardManager.MaxRewardCount;i++)_cards.Add(new RewardChoiceCard(_cardsRoot,i,SelectCard));
            _previousPage=RewardPresentation.Button("PreviousRewards",_heading,"‹",()=>ScrollPage(-1),110,494,60);
            _nextPage=RewardPresentation.Button("NextRewards",_heading,"›",()=>ScrollPage(1),1820,494,60);
            _previousPage.gameObject.AddComponent<CanvasGroup>();
            _nextPage.gameObject.AddComponent<CanvasGroup>();
            _pageLabel=RewardPresentation.Text("RewardPosition",_heading,"",18,Color.white,765,876,390,32,true);
            _pageLabel.alignment=TextAlignmentOptions.Center;
            _cardsScroll.onValueChanged.AddListener(_=>RefreshScrollPosition());
            _footer=UIBuild.Container("RewardFooter",Body);UIBuild.Stretch(_footer);
            _selectionHint=RewardPresentation.Text("SelectionHint",_footer,"",18,Color.white,900,882,805,32);
            _selectionHint.alignment=TextAlignmentOptions.Right;
            RewardPresentation.Button("ViewDeck",_footer,"덱 보기",()=>GameManager.Instance?.uiManager?.ShowCodex(),855,930,220);
            _reroll=RewardPresentation.Button("Reroll",_footer,"다시 굴리기",OnReroll,1095,930,250);
            _rerollLabel=_reroll.GetComponentInChildren<TextMeshProUGUI>();
            _rerollLabel.rectTransform.offsetMax=new Vector2(-58,_rerollLabel.rectTransform.offsetMax.y);
            var badge=RewardPresentation.Surface("TicketBadge",_reroll.transform,198,24,34,28,RewardPresentation.Gold,8);
            _ticketBadge=RewardPresentation.Text("TicketCount",badge.transform,"0",16,RewardPresentation.Navy,0,0,34,28,true);_ticketBadge.alignment=TextAlignmentOptions.Center;
            _confirm=RewardPresentation.Button("ConfirmReward",_footer,"카드를 고르세요",()=>OnPick(_selectedIndex),1365,930,340,true);
            _confirm.interactable=false;
            _continue=RewardPresentation.Button("FinishRoyalReward",_footer,"보상 선택 마치기",()=>GameManager.Instance?.rewardManager?.FinishRewardSelection(),1095,930,250);
            _continue.gameObject.SetActive(false);
            _targetPicker=new UnitTargetPicker(Body,OnTargetPicked,ShowRewardCards,"보상 목록으로 돌아가기");
            _codeFlow=new RewardCodeFlow(Body,ShowRewardCards,SetTitle,"보상 목록으로 돌아가기",rewardPresentation:true);
            var navigation=_footer.gameObject.AddComponent<RewardNavigation>();
            navigation.Move=direction=>
            {
                if(_rewards.Count==0)return;
                int index=(_selectedIndex+(direction.x<0?-1:1)+_rewards.Count)%_rewards.Count;
                SelectCard(index);
                if(_rewards.Count>3) { _cardsScroll.StopMovement();_cardsScroll.horizontalNormalizedPosition=Mathf.Clamp01(index/(float)(_rewards.Count-1));RefreshScrollPosition(); }
            };
            navigation.Submit=()=>{if(_confirm.interactable)_confirm.onClick.Invoke();};
            navigation.Info=()=>GameManager.Instance?.uiManager?.ShowCodex();
        }
        /// <summary>리롤 티켓 1장으로 선택지를 다시 굴린다(운명의 주사위, Detail_17 §6).</summary>
        private void OnReroll()
        {
            InventoryManager inventory = GameManager.Instance?.inventoryManager;
            RewardManager rewards = GameManager.Instance?.rewardManager;
            RoundManager round = GameManager.Instance?.RoundManager;
            if (inventory == null || rewards == null || !rewards.CanRerollSelection || inventory.rerollTicketCount <= 0) return;
            var rerolled = rewards.RerollRewards(_rewards.Count, round?.Round ?? 1);
            inventory.rerollTicketCount--;
            inventory.RefreshPanel();
            Show(rerolled);
        }

        private void RefreshReroll()
        {
            int tickets = GameManager.Instance?.inventoryManager?.rerollTicketCount ?? 0;
            _reroll.gameObject.SetActive(true);
            _reroll.interactable=tickets>0;

            FitContentHeight(994f);
            if (_ticketBadge != null) _ticketBadge.text=tickets.ToString();
            TooltipTrigger.Attach(_reroll.gameObject,()=>"리롤 티켓",()=>new[]{UITooltip.Line.Note("티켓 1장을 사용하여 모든 보상 선택지를 다시 뽑습니다.",UITheme.TextSecondary)},UITheme.Accent);

        }

        public void Show(List<RewardDef> rewards)
        {
            EnsureBuilt();
            UITooltip.HideAny();
            GuideTermTooltip.CloseAll();
            _rewards = rewards ?? new List<RewardDef>();
            GameManager.Instance?.rewardManager?.BeginRewardSelection(_rewards);
            _selectedIndex=-1;

            int shown=Mathf.Min(_rewards.Count,_cards.Count);
            _cardsScroll.StopMovement();
            ((RectTransform)_cardsScroll.transform).sizeDelta=new Vector2(shown>3?1610:1530,682);
            base.Show();
            FitContentHeight(994f);
            Canvas.ForceUpdateCanvases();
            _cardsRoot.sizeDelta=new Vector2(shown<=3?1530:shown*510,676);
            _cardsRoot.anchoredPosition=Vector2.zero;
            for(int i=0;i<_cards.Count;i++)
            {
                if(i<shown)_cards[i].Layout(i,0,Mathf.Max(1,shown),1);
                _cards[i].Bind(i<shown?_rewards[i]:null);
                _cards[i].SetSelected(false);
            }

            _firstVisible=-1;RefreshScrollPosition();
            ShowRewardCards();
            Show();
        }

        private void ScrollPage(int direction)
        {
            _cardsScroll.StopMovement();
            float overflow=_cardsRoot.rect.width-_cardsScroll.viewport.rect.width;
            if(overflow<=0)return;
            _cardsScroll.horizontalNormalizedPosition=Mathf.Clamp01(_cardsScroll.horizontalNormalizedPosition+direction*1530f/overflow);
            RefreshScrollPosition();
        }
        private void RefreshScrollPosition()
        {
            bool overflow=_rewards.Count>3;
            _previousPage.gameObject.SetActive(overflow);_nextPage.gameObject.SetActive(overflow);_pageLabel.gameObject.SetActive(overflow);
            if(!overflow)return;
            float position=Mathf.Clamp01(_cardsScroll.horizontalNormalizedPosition);
            _previousPage.interactable=position>.001f;_nextPage.interactable=position<.999f;
            _previousPage.GetComponent<CanvasGroup>().alpha=_previousPage.interactable?1f:.3f;
            _nextPage.GetComponent<CanvasGroup>().alpha=_nextPage.interactable?1f:.3f;
            int first=Mathf.Clamp(Mathf.RoundToInt(position*(_rewards.Count-3)),0,_rewards.Count-3);
            if(first==_firstVisible)return;
            _firstVisible=first;_pageLabel.text=$"{first+1}–{first+3} / {_rewards.Count}";
        }
        private void SelectCard(int index)
        {
            if(index<0||index>=_rewards.Count || !GameManager.Instance.rewardManager.CanClaimReward(_rewards[index]))return;
            _selectedIndex=index;
            for(int i=0;i<_cards.Count;i++)_cards[i].SetSelected(i==index,true);

            RefreshPurchaseState();
        }

        private void OnPick(int index)
        {
            if (index < 0 || index >= _rewards.Count || !GameManager.Instance.rewardManager.CanClaimReward(_rewards[index])) return;

            RewardDef reward = _rewards[index];
            UITooltip.HideAny();
            _codeFlow.Note = PurchaseNote(reward);
            if (reward.IsCodeReward)
            {
                _cardsScroll.gameObject.SetActive(false);
                _heading.gameObject.SetActive(false);
                _footer.gameObject.SetActive(false);
                // 보상 비교와 대상 선택은 같은 전면 공간에서 이어진다.
                FitContentHeight(PickerHeight);
                bool opened = _codeFlow.StartReceive(reward.codeId, reward.displayName,
                    (unit, overwrite) => ClaimAndRefresh(reward, unit, overwrite));
                if (!opened) ShowRewardCards();
                return;
            }

            if (reward.RequiresTargetSelection)
            {
                ShowRewardTargets(reward);
                return;
            }

            // 대상 지정이 필요 없는 보상은 기존 동작대로 필드 위 첫 아군을 문맥 대상으로 사용한다.
            Unit target = GridManager.Instance?.heroList
                ?.FirstOrDefault(hero => hero != null && hero.isActive && !hero.IsEnemy);
            ClaimAndRefresh(reward, target);
        }

        private void ShowRewardTargets(RewardDef reward)
        {
            List<Unit> candidates = TargetCandidates(reward);
            if (candidates.Count == 0) return;

            _pendingTargetReward = reward;
            _footer.gameObject.SetActive(false);
            _cardsScroll.gameObject.SetActive(false);
            FitContentHeight(PickerHeight);
            SetTitle(reward.displayName + " — 대상 선택");
            string note = PurchaseNote(reward);
            _targetPicker.Show(candidates, TargetGuide(reward) + (string.IsNullOrEmpty(note) ? "" : "\n" + note), unit => TargetPreview(reward, unit));
        }

        private string PurchaseNote(RewardDef reward)
        {
            var game=GameManager.Instance;
            return game.rewardManager.FreeRewardClaimed
                ? $"가격 {game.rewardManager.SelectionPrice(reward):N0}G · 보유 {game.inventoryManager.Gold:N0}G · 왕실 구매 {game.rewardManager.PaidRewardCount}/2"
                : "";
        }

        /// <summary>대상 선택 판의 안내문. 상점도 같은 문구를 쓴다.</summary>
        public static string TargetGuide(RewardDef reward)
        {
            if (reward.IsExpGrant)
                return "경험치를 받을 아군을 선택하세요. 받는 양을 함께 표시합니다.";
            if (reward.RequiresLevelTargetSelection)
                return "레벨을 올릴 아군을 선택하세요. 오른 뒤의 레벨을 함께 표시합니다.";

            return reward.RequiresReviveTargetSelection
                ? "부활시킬 아군을 선택하세요. 부활 후 체력을 함께 표시합니다."
                : "회복할 아군을 선택하세요. 현재 체력과 회복 후 체력을 함께 표시합니다.";
        }

        /// <summary>카드 아래 한 줄. 쓰고 나면 체력이 어떻게 되는지를 미리 보여 준다.</summary>
        public static string TargetPreview(RewardDef reward, Unit unit)
        {
            if (reward.IsExpGrant)
            {
                int exp = Mathf.Max(1, Mathf.RoundToInt(unit.ExpToNextLevel * reward.expPercentOfNext));
                return $"Lv.{unit.Level}\nEXP +{exp:N0}";
            }
            if (reward.RequiresLevelTargetSelection)
            {
                return $"Lv.{unit.Level}\n→ Lv.{unit.Level + reward.levelGrant}";
            }

            if (reward.RequiresReviveTargetSelection)
            {
                int after = RewardManager.CalculateReviveHp(reward, unit);
                return $"전투 불능\n→ HP {after:N0} / {unit.HpMax:N0}";
            }

            int amount = RewardManager.CalculateHealingAmount(reward, unit);
            int healed = Mathf.Min(unit.HpMax, unit.HpCurr + amount);
            return $"HP {unit.HpCurr:N0} / {unit.HpMax:N0}\n→ {healed:N0} / {unit.HpMax:N0}";
        }

        /// <summary>회복·부활 대상 후보. 상점도 같은 조건을 쓴다.</summary>
        public static List<Unit> TargetCandidates(RewardDef reward)
        {
            if (reward.RequiresLevelTargetSelection) return RewardManager.LevelGrantCandidates();

            return GridManager.Instance?.heroList?
                .Where(hero => reward.RequiresReviveTargetSelection
                    ? RewardManager.IsValidReviveTarget(hero)
                    : RewardManager.IsValidHealingTarget(hero) && hero.HpCurr < hero.HpMax)
                .ToList() ?? new List<Unit>();
        }

        private void OnTargetPicked(Unit target)
        {
            if (_pendingTargetReward == null) return;
            bool valid = _pendingTargetReward.RequiresLevelTargetSelection
                ? RewardManager.IsValidLevelTarget(target)
                : _pendingTargetReward.RequiresReviveTargetSelection
                    ? RewardManager.IsValidReviveTarget(target)
                    : RewardManager.IsValidHealingTarget(target);
            if (!valid) return;
            ClaimAndRefresh(_pendingTargetReward, target);
            _pendingTargetReward = null;
        }

        private void ShowRewardCards()
        {
            _pendingTargetReward = null;
            SetTitle(Title);
            if (_cardsScroll != null) _cardsScroll.gameObject.SetActive(true);
            _heading.gameObject.SetActive(true);
            _targetPicker?.SetActive(false);
            _codeFlow?.Hide();
            _footer.gameObject.SetActive(true);
            _confirm.interactable=_selectedIndex>=0;

            if (_reroll != null) RefreshReroll();
            RefreshPurchaseState();
        }

        private void ClaimAndRefresh(RewardDef reward, Unit target, int overwrite = 0)
        {
            var manager=GameManager.Instance?.rewardManager;
            if(manager==null)return;
            if(!manager.TryClaimReward(reward,target,overwrite)) { ShowRewardCards(); return; }
            if(!manager.RoyalSelection) { manager.FinishRewardSelection(); return; }
            _selectedIndex=-1;
            for(int i=0;i<_cards.Count;i++)_cards[i].SetSelected(false);
            ShowRewardCards();
        }
        private void RefreshPurchaseState()
        {
            var manager=GameManager.Instance?.rewardManager;if(manager==null)return;
            bool paid=manager.FreeRewardClaimed;
            for(int i=0;i<_rewards.Count && i<_cards.Count;i++)
                _cards[i].SetPurchaseState(manager.IsClaimed(_rewards[i]),paid?RewardManager.ShopPrice(_rewards[i],GameManager.Instance.RoundManager.Stage):0);
            _continue.gameObject.SetActive(paid && manager.RoyalSelection);
            _reroll.gameObject.SetActive(!paid);
            _reroll.interactable=manager.CanRerollSelection && (GameManager.Instance.inventoryManager?.rerollTicketCount??0)>0;
            bool selected=_selectedIndex>=0 && manager.CanClaimReward(_rewards[_selectedIndex]);
            _confirm.interactable=selected;
            _confirm.GetComponentInChildren<TextMeshProUGUI>().text=!selected?"카드를 고르세요":paid?$"추가 구매 · {manager.SelectionPrice(_rewards[_selectedIndex]):N0}G":_rewards[_selectedIndex].IsCodeReward?"받을 아군 고르기 →":"받기";
            _selectionHint.text=paid?$"왕실의 구매권 · {manager.PaidRewardCount}/2 구매 · 보유 {GameManager.Instance.inventoryManager.Gold:N0}G":"";
        }

    }
}
