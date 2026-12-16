using System.Collections.Generic;
using System.Linq;
using Core;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    /// <summary>로비·편성·도전과제가 공유하는 표시 규칙. 계정 판정은 소유하지 않는다.</summary>
    internal static class CompanionUI
    {
        internal static readonly Color Navy = Hex("#1D2A4E"), Paper = Hex("#F4F7FB"),
            Teal = Hex("#1FA88F"), Gold = Hex("#C9A55C");
        private static readonly Dictionary<(Sprite,float), Sprite> Muted = new();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearGeneratedPortraits()
        {
            foreach (var sprite in Muted.Values) GeneratedSpriteLifetime.Destroy(sprite);
            Muted.Clear();
        }
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterLifetime() => GeneratedSpriteLifetime.Register(ClearGeneratedPortraits);
#endif
        public static Color Hex(string value) { ColorUtility.TryParseHtmlString(value,out var c); return c; }
        public static void At(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin=rect.anchorMax=new Vector2(0,1); rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(x,-y); rect.sizeDelta=new Vector2(width,height);
        }
        public static void Workspace(RectTransform body)
        {
            var panel=(RectTransform)body.parent;
            UIBuild.Stretch(panel); panel.offsetMin=new Vector2(24,42);panel.offsetMax=new Vector2(-24,-42);
            panel.GetComponent<Image>().sprite=UIShapes.RoundedRect(14,Paper);
            UIBuild.Stretch(body);body.offsetMax=new Vector2(0,-64);
        }
        public static TextMeshProUGUI Text(string key,Transform parent,string text,float size,float x,float y,float w,float h,Color? ink=null,bool bold=false)
        {
            var t=UIBuild.Text(key,parent,text,size,ink??UITheme.TextPrimary,TextAlignmentOptions.MidlineLeft,false);
            t.textWrappingMode=TextWrappingModes.Normal;
            t.raycastTarget=false;t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;At(t.rectTransform,x,y,w,h);return t;
        }
        public static Image Panel(string key,Transform parent,Color fill,float x,float y,float w,float h,Color? edge=null,int border=0)
        {
            var p=UIBuild.Solid(key,parent,Color.white); p.sprite=UIShapes.RoundedRect(12,fill,edge??Color.clear,border);
            p.raycastTarget=false;At(p.rectTransform,x,y,w,h);return p;
        }
        public static string Element(string e)=>e switch {"Pyro"=>"불","Hydro"=>"물","Dendro"=>"풀","Electro"=>"번개","Geo"=>"바위","Anemo"=>"바람","Cryo"=>"얼음",_=>"무속성"};
        public static Color ElementInk(string e)=>Hex(e switch {"Pyro"=>"#C2462E","Hydro"=>"#2C6FB8","Dendro"=>"#3C8A4A","Electro"=>"#7A4BC0","Geo"=>"#8A6A2E","Anemo"=>"#2C8C86","Cryo"=>"#3C8FB0",_=>"#4A5468"});
        public static string Role(int id)
        {
            foreach(var role in SynergyCatalog.UnitOf(id)?.roles??new())
            {
                string label=role switch
                {
                    "HEAL" or "REVIVE"=>"치유","TAUNT" or "BULWARK" or "SHIELD"=>"방호",
                    "DPS_ST" or "DPS_AOE" or "DOT" or "EXECUTE" or "MULTIHIT"=>"딜러",
                    "SUMMON"=>"소환","CONTROL"=>"제어",
                    "AMP_DMG" or "AMP_CRIT" or "AMP_REACT" or "AMP_SUMMON" or "AMP_TOUGH" or "ACT_ACCEL" or "ULT_BATTERY" or "CLEANSE" or "ELEM_APPLY" or "ECON"=>"지원",
                    _=>null
                };
                if(label!=null)return label;
            }
            return "지원";
        }
        public static string Row(int id)=>SynergyCatalog.UnitOf(id)?.row=="Front"?"전열":"후열";
        // 읽기 불가 원화도 작은 GPU 사본에서 처리한다. Resources 원본/import/GUID는 건드리지 않는다.
        public static Sprite Tone(Sprite source,float saturation)
        {
            if(source==null)return null;
            if(Muted.TryGetValue((source,saturation),out var found)&&found!=null)return found;
            int side=saturation>0?1024:256;
            float scale=side/Mathf.Max(source.rect.width,source.rect.height);
            int width=Mathf.Max(1,Mathf.RoundToInt(source.rect.width*scale)),height=Mathf.Max(1,Mathf.RoundToInt(source.rect.height*scale));
            var old=RenderTexture.active;var rt=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            var tex=new Texture2D(width,height,TextureFormat.RGBA32,false) { name=$"{source.name}_CompanionTone_{saturation}" };
            try {
                var r=source.rect;var texture=source.texture;
                Graphics.Blit(texture,rt,new Vector2(r.width/texture.width,r.height/texture.height),new Vector2(r.x/texture.width,r.y/texture.height));
                RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,width,height),0,0);tex.Apply();
                var pixels=tex.GetPixels();
                for(int i=0;i<pixels.Length;i++){var c=pixels[i];float g=c.grayscale;pixels[i]=new Color(Mathf.Lerp(g,c.r,saturation),Mathf.Lerp(g,c.g,saturation),Mathf.Lerp(g,c.b,saturation),c.a);}
                tex.SetPixels(pixels);tex.Apply();
                var sprite=Sprite.Create(tex,new Rect(0,0,width,height),new Vector2(.5f,.5f),100);
                sprite.name=tex.name;
                tex.hideFlags=sprite.hideFlags=HideFlags.HideAndDontSave;Muted[(source,saturation)]=sprite;return sprite;
            } finally {RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);}
        }
        public static Image Portrait(string key,Transform parent,UnitData unit,float x,float y,float w,float h,bool locked=false)
        {
            var image=UIBuild.Solid(key,parent,Color.white);image.type=Image.Type.Simple;image.raycastTarget=false;
            var source=SpriteResource.LoadPortrait(unit?.portrait);
            var sprite=w<=80?UIPortraitCrop.Face(source):ScreenKit.PortraitWindow(source,w/h);
            image.sprite=locked?Tone(sprite,0):sprite;image.color=locked?new Color(.8f,.8f,.8f,.5f):Color.white;
            At(image.rectTransform,x,y,w,h);return image;
        }
        public static void Lock(Transform parent,float x,float y,float size=40)
        {
            var disc=Panel("Lock",parent,new Color(.11f,.16f,.30f,.8f),x,y,size,size);
            disc.sprite=UIShapes.Disc(64,new Color(.11f,.16f,.30f,.8f));
            Panel("Shackle",disc.transform,Color.clear,size*.30f,size*.19f,size*.40f,size*.45f,Color.white,2);
            Panel("LockBody",disc.transform,Color.white,size*.24f,size*.43f,size*.52f,size*.39f);
        }
        public static void Progress(Transform parent,float current,float target,float x,float y,float width)
        {
            Panel("ProgressTrack",parent,Hex("#E1E6EF"),x,y,width,10);
            if(current>0)Panel("ProgressFill",parent,Teal,x,y,width*Mathf.Clamp01(current/Mathf.Max(1,target)),10);
        }
    }
}
