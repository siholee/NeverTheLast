using System.Collections.Generic;
using System.Linq;
using Core;
using Codes.Base;
using Entities;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;

namespace Managers.UI.Screens
{
    /// <summary>
    /// 해금 안내. 확인 전까지 저장해 두어 종료 후에도 안내를 놓치지 않는다 — <b>모르고 지나간 해금은 열리지 않은 것과 같다</b>.
    /// 대기열에 여럿이면 하나씩 뜬다. 문구는 유닛 데이터에서 읽는다.
    /// </summary>
    public static class CharacterUnlockDialog
    {
        private static Canvas _activeCanvas;
        public static bool IsOpen => _activeCanvas != null && _activeCanvas.gameObject.activeInHierarchy;
        public static void ShowPending()
        {
            if (Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Any(c => c.name == "CharacterUnlock")) return;
            List<int> pending = SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds;
            if (pending == null || pending.Count == 0) return;

            var units = (GameManager.Instance?.unitDataList ?? DataManager.LoadUnitDataList())?.units;
            // 비공개 동료의 알림은 보관한다. 뒤에 있는 공개 동료의 알림까지 막지 않는다.
            int unitId = pending.FirstOrDefault(id => units?.Any(u => u.id == id && u.enabled) == true);
            if (unitId <= 0) return;
            UnitData data = units?.FirstOrDefault(unit => unit != null && unit.id == unitId);
            // 데이터가 없으면 알릴 것도 없다. 대기열에 남겨 두면 매번 빈 창이 뜨므로 조용히 턴다.
            if (data == null)
            {
                SaveSystem.AcknowledgeCharacterUnlock(unitId);
                return;
            }

            var canvas = UIBuild.Canvas("CharacterUnlock", 100);
            _activeCanvas = canvas;
            UIBuild.EnsureEventSystem();
            UIBuild.Backdrop("Backdrop", canvas.transform);
            var panel = UIBuild.Panel("Panel", canvas.transform, UITheme.Surface);
            UIBuild.Pin(panel.rectTransform,new Vector2(.5f,.5f),new Vector2(1060,740),Vector2.zero);
            panel.sprite=UIShapes.RoundedRect(14,CompanionUI.Hex("#FBFAF6"));
            var artBack=CompanionUI.Panel("PortraitBackground",panel.transform,CompanionUI.Hex("#EFE7D2"),0,0,430,740);
            var portrait=CompanionUI.Portrait("Portrait",panel.transform,data,0,0,430,740);
            var fresh=CompanionUI.Panel("NewCompanion",portrait.transform,CompanionUI.Gold,24,24,110,36);
            CompanionUI.Text("NewLabel",fresh.transform,"새 동료",16,16,0,90,36,null,true);
            var earned=AchievementSystem.GetAll().FirstOrDefault(e=>e.RewardUnitIds.Contains(unitId)&&e.Completed);
            CompanionUI.Text("Category",panel.transform,earned==null?"새로운 동료":"도전과제 · "+earned.Definition.title,16,480,42,530,32,CompanionUI.Hex("#6E531C"),true);
            CompanionUI.Text("Title",panel.transform,data.name,44,480,86,530,60,null,true);
            CompanionUI.Text("Body",panel.transform,ElementName(data.element)+" · "+CompanionUI.Role(data.id)+" · "+Tags(data),16,480,152,530,32,UITheme.TextSecondary);
            CompanionUI.Text("Quote",panel.transform,string.IsNullOrWhiteSpace(data.unlockQuote)?Quote():"“"+data.unlockQuote+"”",18,480,202,530,68,CompanionUI.Hex("#2C4A30"));
            CompanionUI.Text("Description",panel.transform,data.tagline,19,480,282,530,96);
            int slotY=402;
            foreach(var slot in new[]{"normal","ultimate","passive"})
            {
                if(data.codes==null||!data.codes.TryGetValue(slot,out int code))continue;
                var box=CompanionUI.Panel("Skill"+slot,panel.transform,Color.white,480,slotY,530,66,CompanionUI.Hex("#D9DFE8"),1);
                var kind=slot=="normal"?CodeCatalog.Slot.Normal:slot=="ultimate"?CodeCatalog.Slot.Ultimate:CodeCatalog.Slot.Passive;
                var entry=CodeCatalog.Find(kind,code);
                string summary=data.unlockSummaries!=null&&data.unlockSummaries.TryGetValue(slot,out var copy)?copy:CodeText.Plain(entry?.description??"");
                var chip=CompanionUI.Panel("SkillKind",box.transform,slot=="normal"?CompanionUI.Navy:slot=="ultimate"?CompanionUI.Hex("#F3E3B8"):CompanionUI.Hex("#E1E6F0"),12,16,64,30);
                var tag=CompanionUI.Text("Kind",chip.transform,slot=="normal"?"일반":slot=="ultimate"?"초월기":"고유",14,0,0,64,30,slot=="normal"?Color.white:UITheme.TextPrimary,true);
                tag.alignment=TextAlignmentOptions.Center;
                var label=CompanionUI.Text("SkillText",box.transform,"<b>"+entry?.verbalName+"</b> · "+summary,17,90,5,424,56);
                label.overflowMode=TextOverflowModes.Ellipsis;
                slotY+=78;
            }
            CompanionUI.Text("NextSelection",panel.transform,data.unlockCondition,16,480,662,290,44,UITheme.TextSecondary);
            var button = UIBuild.Button("Confirm", panel.transform, "함께 가자", () =>
            {
                SaveSystem.AcknowledgeCharacterUnlock(unitId);
                canvas.gameObject.SetActive(false);
                Object.Destroy(canvas.gameObject);
                ShowPending();
            }, true);
            UIBuild.Pin((RectTransform)button.transform, new Vector2(1f, 0), new Vector2(200, 58), new Vector2(-50, 40));
            button.image.sprite=UIShapes.RoundedRect(10,CompanionUI.Gold);
            button.GetComponentInChildren<TextMeshProUGUI>().color=UITheme.TextPrimary;
            UIScaledText.Attach(button.GetComponentInChildren<TextMeshProUGUI>(),20);
        }

        private static string BuildBody(UnitData data)
        {
            string tags = data.tags == null || data.tags.Count == 0 ? "" : " / " + string.Join(" · ", data.tags.Select(TagName));
            return $"새로 해금한 동료\n\n{ElementName(data.element)}{tags}\n{data.tagline}\n\n" +
                   "이제 다음 여정부터 편성할 수 있습니다.";
        }

        private static string Tags(UnitData data)=>string.Join(" · ",(data.tags??new()).Select(TagName));
        private static string TagName(string tag)=>tag switch
        {
            "Giant"=>"거인","Victoria"=>"빅토리아","Nord"=>"북유럽","Divine"=>"신","Roman"=>"로마","Human"=>"인간","Greek"=>"그리스","Hero"=>"영웅",
            "Akasha"=>"아카샤","Gaul"=>"갈리아","Egypt"=>"이집트","Hwaryeong"=>"화령","Beast"=>"짐승",
            "Malian"=>"말리","Treasury"=>"재보","Mesopotamian"=>"메소포타미아","Vedic"=>"베다",
            "Lokapala"=>"로카팔라","Takamagahara"=>"타카마가하라","Yamato"=>"야마토",_=>"기타"
        };

        private static string Quote() => "“끝까지 함께 걸었으니, 이번에는 제가 앞에 서 볼게요.”";

        private static string ElementName(string element) => element switch
        {
            "Pyro" => "불",
            "Hydro" => "물",
            "Cryo" => "얼음",
            "Electro" => "번개",
            "Anemo" => "바람",
            "Geo" => "바위",
            "Dendro" => "풀",
            _ => element ?? "",
        };
    }
}
