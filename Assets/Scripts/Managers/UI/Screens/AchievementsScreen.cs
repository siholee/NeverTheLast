using System.Linq;
using Core;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    public sealed class AchievementsScreen : ModalScreen
    {
        protected override string CanvasName=>"AchievementsCanvas";
        protected override int SortingOrder=>80;
        protected override string Title=>"도전과제";
        protected override bool AlignToScreenFrame=>true;
        protected override bool CloseOnBackdrop=>true;
        private RectTransform _content;
        private TextMeshProUGUI _count;
        protected override void Build()
        {
            CompanionUI.Workspace(Body);
            Body.parent.Find("ScreenGlyph")?.gameObject.SetActive(false);
            _content=UIBuild.Container("AchievementContent",Body);UIBuild.Stretch(_content);
            _count=CompanionUI.Text("AchievementCount",Body.parent,"",16,1460,14,300,36,CompanionUI.Hex("#C9D3E8"));
            _count.alignment=TextAlignmentOptions.MidlineRight;
            // 작은 트로피는 UIShapes의 둥근 면과 선으로 그린다.
            var glyph=CompanionUI.Panel("Trophy",Body.parent,Color.clear,30,20,22,24);
            CompanionUI.Panel("Cup",glyph.transform,Color.white,4,0,14,12);
            CompanionUI.Panel("Stem",glyph.transform,Color.white,10,10,2,9);
            CompanionUI.Panel("Base",glyph.transform,Color.white,5,20,12,2);
            CompanionUI.Panel("HandleL",glyph.transform,Color.clear,0,2,7,9,Color.white,1);
            CompanionUI.Panel("HandleR",glyph.transform,Color.clear,15,2,7,9,Color.white,1);
        }
        public override void Show()
        {
            base.Show();
            var all=AchievementSystem.GetAll();
            foreach(var entry in all)AchievementSystem.Acknowledge(entry.Definition.id);
            _count.text=$"달성 {all.Count(e=>e.Completed)} / {all.Count}";
            foreach(var old in _content.Cast<Transform>().ToArray()){old.gameObject.SetActive(false);old.SetParent(null,false);Object.Destroy(old.gameObject);}
            var tab=UIBuild.Button("CompanionTab",_content,"동료 해금",null,true);CompanionUI.At(tab.image.rectTransform,56,32,142,44);
            var future=UIBuild.Button("RecordsTab",_content,"기록 · 준비 중",null);future.interactable=false;CompanionUI.At(future.image.rectTransform,208,32,180,44);
            int row=0;
            foreach(var entry in all)
            {
                var card=CompanionUI.Panel("Achievement"+entry.Definition.id,_content,Color.white,56,100+row*116,620,104,CompanionUI.Navy,2);
                card.raycastTarget=true;UIBuild.OnClick(card.gameObject,()=>ShowDetail(entry));
                var unit=DataManager.LoadUnitDataList()?.units?.FirstOrDefault(u=>entry.RewardUnitIds.Contains(u.id));
                var thumb=CompanionUI.Portrait("RewardThumb",card.transform,unit,18,16,72,72,!entry.Completed);
                if(!entry.Completed)thumb.color=new Color(.62f,.62f,.62f,1);
                CompanionUI.Text("AchievementTitle",card.transform,entry.Definition.title,20,106,14,400,32,null,true);
                CompanionUI.Text("RewardNames",card.transform,string.Join(" · ",DataManager.LoadUnitDataList().units.Where(u=>entry.RewardUnitIds.Contains(u.id)).Select(u=>u.name)),14,106,41,345,24,UITheme.TextSecondary);
                CompanionUI.Progress(card.transform,entry.Current,entry.Target,106,67,345);
                CompanionUI.Text("ListProgress",card.transform,$"{entry.Current} / {entry.Target}",15,462,52,65,32);
                var chip=CompanionUI.Panel("State",card.transform,CompanionUI.Hex(entry.Completed?"#E3F4F0":"#E6EBF4"),520,22,82,30);
                CompanionUI.Text("StateText",chip.transform,entry.Completed?"달성":"진행 중",14,8,0,70,30,entry.Completed?CompanionUI.Hex("#17675A"):CompanionUI.Navy,true);
                row++;
            }
            var empty=CompanionUI.Panel("NextAchievement",_content,new Color(1,1,1,.5f),56,100+row*116,620,100);
            for(int i=0;i<30;i++)CompanionUI.Panel("Dash",empty.transform,CompanionUI.Hex("#B6BFCE"),i*20,0,10,1);
            CompanionUI.Text("NextTitle",empty.transform,"다음 도전과제 준비 중",17,20,14,560,28,null,true);
            CompanionUI.Text("NextCopy",empty.transform,"잠긴 동료는 도전과제로 하나씩 열립니다.",15,20,48,560,30,UITheme.TextSecondary);
            if(all.Count>0)ShowDetail(all[0]);
        }
        private void ShowDetail(AchievementSystem.Entry entry)
        {
            var previous=_content.Find("AchievementDetail");if(previous!=null){previous.gameObject.SetActive(false);Object.Destroy(previous.gameObject);}
            var detail=CompanionUI.Panel("AchievementDetail",_content,Color.white,720,32,1096,860,CompanionUI.Hex("#D9DFE8"),1);
            var units=DataManager.LoadUnitDataList()?.units;
            var rewards=entry.RewardUnitIds.Select(id=>units?.FirstOrDefault(u=>u.id==id)).Where(u=>u!=null).ToArray();
            var reward=rewards.FirstOrDefault();
            string rewardNames=string.Join(" · ",rewards.Select(u=>u.name));
            var condition=units?.FirstOrDefault(u=>u.id==entry.Definition.conditionUnitId);
            CompanionUI.Text("Category",detail.transform,"동료 해금 · "+entry.Definition.id,15,40,36,660,28,UITheme.TextSecondary);
            CompanionUI.Text("DetailTitle",detail.transform,entry.Definition.title,34,40,74,660,60,null,true);
            var box=CompanionUI.Panel("Condition",detail.transform,CompanionUI.Paper,40,158,672,198);
            CompanionUI.Text("ConditionLabel",box.transform,"조건",15,24,20,600,28,UITheme.TextSecondary,true);
            CompanionUI.Portrait("ConditionPortrait",box.transform,condition,24,62,56,56);
            CompanionUI.Text("ConditionCopy",box.transform,entry.Definition.description,20,94,54,550,80);
            CompanionUI.Progress(box.transform,entry.Current,entry.Target,24,162,536);
            CompanionUI.Text("DetailProgress",box.transform,$"{entry.Current} / {entry.Target}",17,576,146,80,40,null,true);
            CompanionUI.Text("Guidance",detail.transform,entry.Definition.conditionType=="AllyDamageOverTimeApplied"
                ?"아군과 소환수가 적에게 지속피해 상태를 실제로 부착하거나 갱신한 횟수를 셉니다. 전투 종료마다 계정에 누적됩니다."
                :"무한 모드의 여정은 언젠가 패배로 끝납니다. 끝까지 싸운 여정이면 한 번으로 셉니다. 새로운 여정으로 덮어쓴 여정은 세지 않습니다.",16,40,380,672,112,UITheme.TextSecondary);
            CompanionUI.Text("RewardLabel",detail.transform,"보상",15,756,36,300,28,UITheme.TextSecondary,true);
            if(rewards.Length>1)
            {
                for(int i=0;i<rewards.Length;i++)
                {
                    var item=rewards[i];
                    var row=CompanionUI.Panel("RewardCard"+item.id,detail.transform,CompanionUI.Paper,756,78+i*172,300,156);
                    CompanionUI.Portrait("RewardArt",row.transform,item,8,8,96,140,!entry.Completed);
                    CompanionUI.Text("RewardName",row.transform,item.name,20,116,12,174,32,null,true);
                    CompanionUI.Text("RewardCopy",row.transform,item.tagline,15,116,50,174,96,UITheme.TextSecondary);
                }
            }
            else
            {
            var rewardCard=CompanionUI.Panel("RewardCard",detail.transform,Color.white,756,78,300,384,entry.Completed?CompanionUI.Teal:CompanionUI.Hex("#D9DFE8"),entry.Completed?3:1);
            var art=CompanionUI.Portrait("RewardArt",rewardCard.transform,reward,3,3,294,327,!entry.Completed);
            if(!entry.Completed)art.color=new Color(.6f,.6f,.6f,1);
            var chip=CompanionUI.Panel("RewardElement",rewardCard.transform,CompanionUI.ElementInk(reward?.element),10,10,38,28);
            CompanionUI.Text("Element",chip.transform,CompanionUI.Element(reward?.element),14,4,0,30,28,Color.white,true);
            if(!entry.Completed)CompanionUI.Lock(rewardCard.transform,256,10,34);
            var name=CompanionUI.Text("RewardName",rewardCard.transform,reward?.name??"",22,0,330,300,54,null,true);name.alignment=TextAlignmentOptions.Center;
            CompanionUI.Text("RewardCopy",detail.transform,reward?.tagline??"",16,756,478,300,132,UITheme.TextSecondary);
            }
            if(entry.Completed)
            {
                var done=CompanionUI.Panel("AchievementDone",detail.transform,CompanionUI.Hex("#E3F4F0"),40,756,420,64);
                CompanionUI.Text("DoneText",done.transform,"달성 · "+rewardNames+" 합류",19,28,0,370,64,CompanionUI.Hex("#17675A"),true);
            }
            else
            {
                var start=UIBuild.Button("AchievementNewRun",detail.transform,condition==null?"새 여정 편성":condition.name+"와 새 여정 편성",()=>MainMenuUI.OnNewGame(entry.Definition.conditionUnitId),true);
                CompanionUI.At(start.image.rectTransform,40,756,420,64);
            }
        }
    }
}
