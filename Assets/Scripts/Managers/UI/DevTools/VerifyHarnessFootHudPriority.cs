#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BaseClasses;
using Core;
using Entities;
using Entities.View;
using Effects.Vfx;
using Managers.Stage;
using Managers.UI.HUD;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private bool R2Enabled => _request?.captureDirectory?.Replace('\\','/').Contains("/v11/r2/")==true;
        private readonly StringBuilder _r2Inventory=new("scenario,state,frame,object,kind,layer,layerValue,order,plateMin,belowPlate\n");
        private readonly StringBuilder _r2Faces=new("state,owner,other,kind,pixels,rectanglePx2\n");
        private readonly HashSet<string> _r2Rows=new();
        private readonly Dictionary<string,(int frames,int bodies,int violations)> _r2States=new();
        private readonly HashSet<string> _r2Captured=new();
        private readonly Dictionary<Texture2D,Color32[]> _r2ContactAlpha=new();
        private static string R2Path(Transform t) => t.parent==null?t.name:R2Path(t.parent)+"/"+t.name;
        private static string R2Csv(string s) => "\""+(s ?? string.Empty).Replace("\"","\"\"")+"\"";
        private static bool R2Above(int layer,int order,int otherLayer,int otherOrder) =>
            SortingLayer.GetLayerValueFromID(layer)>SortingLayer.GetLayerValueFromID(otherLayer)||
            layer==otherLayer&&order>=otherOrder;

        private IEnumerator R2AuditFrames()
        {
            while(true)
            {
                yield return EndOfFrame;
                if(!StageBattleHud.Visible||GridManager.Instance==null)continue;
                var plates=FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                    .Where(c=>c.name is "Hud" or "StageFallenCard"&&c.gameObject.activeInHierarchy&&c.enabled).ToArray();
                if(plates.Length==0)continue;
                int layer=SortingLayer.NameToID("CombatHud"),minimum=plates.Min(c=>c.sortingOrder);
                var units=GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList).Where(u=>u!=null&&u.currentCell?.Card!=null).ToArray();
                F1AuditRows(units);
                bool contact=units.Any(u=>u.currentCell.Card.IsContactMotion);
                bool ultimate=units.Any(u=>u.isCasting&&_lastActionKind==ActionScheduler.ActionKind.Ultimate);
                bool hit=units.Any(u=>u.currentCell.Card.StageProxy?.Frames?.CurrentPose==SdFrameRig.Pose.HIT);
                bool fallen=FindObjectsByType<CardShatter>(FindObjectsSortMode.None).Length>0;
                bool summon=FindObjectsByType<StageSummonVisual>(FindObjectsSortMode.None).Length>0;
                var camera=Camera.main;
                bool contactOverlap=!_r2Captured.Contains("contact-overlap")&&camera!=null&&units.Where(u=>!u.IsEnemy&&u.currentCell.Card.IsContactMotion).Any(u=>
                {
                    var renderer=u.currentCell.Card.StageProxy?.Frames?.Renderer;
                    if(renderer==null)return false;
                    var lo=camera.WorldToScreenPoint(renderer.bounds.min);
                    var hi=camera.WorldToScreenPoint(renderer.bounds.max);
                    var body=Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
                    return units.Any(e=>e.IsEnemy&&body.Overlaps(e.currentCell.Card.StageHudHitRect(camera))&&R2ContactPixels(renderer,e.currentCell.Card.StageHudHitRect(camera),camera)>64);
                });
                bool castMotion=ultimate&&units.Any(u=>u.isCasting&&u.currentCell.Card.StageProxy?.Frames?.CurrentPose is SdFrameRig.Pose.WINDUP or SdFrameRig.Pose.STRIKE);
                var panel=FindAnyObjectByType<BattleHud>()?.CommandPanelForVerification;
                string state=GameManager.Instance.gameState+"/"+(panel?.DebugTargeting==true?"target":"command")+
                    (contact?"/contact":"")+(ultimate?"/cast":"")+(hit?"/hit":"")+(fallen?"/fallen":"")+(summon?"/summon":"")+"/speed"+Time.timeScale;
                string key=_currentScenario+"/"+state;
                int bodies=0,violations=0;
                foreach(var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if(!renderer.enabled||!renderer.gameObject.activeInHierarchy)continue;
                    var canvas=renderer.GetComponentInParent<Canvas>();
                    bool body=canvas==null&&(renderer.GetComponentInParent<StageFigure>()!=null||renderer.GetComponentInParent<StageSummonVisual>()!=null||renderer.GetComponentInParent<SdFrameRig>()!=null||renderer.GetComponentInParent<CardShatter>()!=null);
                    string kind=body?"body":canvas!=null?"canvas-text":"effect-or-world";
                    bool below=!R2Above(renderer.sortingLayerID,renderer.sortingOrder,layer,minimum);
                    if(body){bodies++;if(!below)violations++;}
                    R2InventoryRow(key,renderer.transform,kind,renderer.sortingLayerID,renderer.sortingOrder,minimum,below);
                }
                foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if(!canvas.enabled||!canvas.gameObject.activeInHierarchy)continue;
                    bool body=canvas.GetComponentInParent<StageSummonVisual>()!=null;
                    bool below=!R2Above(canvas.sortingLayerID,canvas.sortingOrder,layer,minimum);
                    if(body){bodies++;if(!below)violations++;}
                    R2InventoryRow(key,canvas.transform,body?"body-canvas":"canvas",canvas.sortingLayerID,canvas.sortingOrder,minimum,below);
                }
                var prior=_r2States.GetValueOrDefault(key);
                _r2States[key]=(prior.frames+1,prior.bodies+bodies,prior.violations+violations);
                // 실제 왕복·시전·피격·소환의 첫 표본만 촬영한다. 모션 전체 정렬은 위에서 매 프레임 검사한다.
                string capture=contact?"contact":ultimate?"cast":hit?"hit":fallen?"fallen":summon?"summon":null;
                if(capture!=null&&_r2Captured.Add(capture))Capture("r2_"+capture);
                if(contactOverlap&&_r2Captured.Add("contact-overlap"))Capture("r2_contact_overlap");
                if(castMotion&&_r2Captured.Add("cast-motion"))Capture("r2_cast_motion");
            }
        }
        private void R2InventoryRow(string state,Transform target,string kind,int layer,int order,int minimum,bool below)
        {
            string name=R2Path(target);string key=state+"|"+name+"|"+kind+"|"+layer+"|"+order;
            if(!_r2Rows.Add(key))return;
            _r2Inventory.AppendLine(FormattableString.Invariant($"{R2Csv(_currentScenario)},{R2Csv(state)},{Time.frameCount},{R2Csv(name)},{kind},{SortingLayer.IDToName(layer)},{SortingLayer.GetLayerValueFromID(layer)},{order},{minimum},{below}"));
        }
        private void R2FinishAudit()
        {
            F1Finish();
            Directory.CreateDirectory(_request.captureDirectory);
            File.WriteAllText(Path.Combine(_request.captureDirectory,"sorting-inventory.csv"),_r2Inventory.ToString());
            File.WriteAllText(Path.Combine(_request.captureDirectory,"face-overlap.csv"),_r2Faces.ToString());
            var csv=new StringBuilder("state,frames,bodySamples,violations\n");
            foreach(var entry in _r2States)
            {
                csv.AppendLine($"{R2Csv(entry.Key)},{entry.Value.frames},{entry.Value.bodies},{entry.Value.violations}");
                RecordMechanic("r2_body_"+entry.Key,"모든 몸 Renderer/Canvas < 최하위 발밑 판",$"frames={entry.Value.frames}; samples={entry.Value.bodies}; violations={entry.Value.violations}",entry.Value.bodies>0&&entry.Value.violations==0);
            }
            File.WriteAllText(Path.Combine(_request.captureDirectory,"sorting-coverage.csv"),csv.ToString());
        }

        private bool F1Enabled => _request?.captureDirectory?.Replace('\\','/').Contains("/v11/r2/fix1/")==true;
        private readonly List<(string path,Rect rect)> _f1Pills=new();
        private readonly StringBuilder _f1CaptureFrames=new("path,requestedFrame,capturedFrame\n");
        private IEnumerator F1WriteCapture(string path,int requestedFrame)
        {
            // 같은 프레임의 여러 CaptureScreenshot 요청이 마지막 파일만 남기는 것을 피한다.
            yield return EndOfFrame;
            var pixels=ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                File.WriteAllBytes(path,pixels.EncodeToPNG());
                _f1CaptureFrames.AppendLine($"{R2Csv(path)},{requestedFrame},{Time.frameCount}");
            }
            finally {Destroy(pixels);}
        }
        private readonly StringBuilder _f1Geometry=new("capture,owner,kind,x,y,width,height,detail\n");
        private int _f1Rows,_f1Overlaps,_f1Outside,_f1Digits,_f1DigitOverlap;
        private int _f1FrameTags,_f1FrameOverlap,_f1FrameOutside;
        private void F1AuditRows(Unit[] units)
        {
            if(!F1Enabled)return;
            foreach(var unit in units)
            {
                var view=unit.currentCell.Card;
                var tag=view.GetComponentsInChildren<TMPro.TextMeshPro>(true).FirstOrDefault(t=>t.name=="StageSummonBadge");
                if(tag==null||!tag.enabled||!tag.gameObject.activeInHierarchy||string.IsNullOrEmpty(tag.text))continue;
                _f1FrameTags++;Rect r=F1Rect(tag.rectTransform),plate=view.StageHudHitRect(Camera.main);
                if(r.xMin<plate.xMin+9.9f||r.xMax>plate.xMax-9.9f)_f1FrameOutside++;
                foreach(var chip in view.GetComponentsInChildren<UnityEngine.UI.Image>(true).Where(i=>i.enabled&&i.gameObject.activeInHierarchy&&System.Text.RegularExpressions.Regex.IsMatch(i.name,@"^StatusBack\d+$")))
                    if(F1Area(r,F1Rect(chip.rectTransform))>.001f)_f1FrameOverlap++;
            }
        }
        private Rect F1Rect(RectTransform rect)
        {
            var corners=new Vector3[4];rect.GetWorldCorners(corners);
            bool overlay=rect.GetComponentInParent<Canvas>().rootCanvas.renderMode==RenderMode.ScreenSpaceOverlay;
            var points=corners.Select(p=>overlay?(Vector2)p:(Vector2)Camera.main.WorldToScreenPoint(p)).ToArray();
            return Rect.MinMaxRect(points.Min(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.x),points.Max(p=>p.y));
        }
        private static float F1Area(Rect a,Rect b)=>Mathf.Max(0,Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin))*Mathf.Max(0,Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin));
        private void F1CaptureGeometry(string path)
        {
            if(!F1Enabled||!StageBattleHud.Visible)return;
            foreach(var u in AliveAllies().Concat(AliveEnemies()).Where(u=>u.currentCell?.Card!=null))
            {
                var view=u.currentCell.Card;var images=view.GetComponentsInChildren<UnityEngine.UI.Image>(true);
                var tag=view.GetComponentsInChildren<TMPro.TextMeshPro>(true).FirstOrDefault(t=>t.name=="StageSummonBadge");
                Rect tagRect=tag!=null?F1Rect(tag.rectTransform):default;
                bool hasTag=tag!=null&&!string.IsNullOrEmpty(tag.text);
                Rect plate=view.StageHudHitRect(Camera.main);
                void Row(string kind,Rect r,string detail)=>_f1Geometry.AppendLine(FormattableString.Invariant($"{R2Csv(path)},{u.ID},{kind},{r.x:R},{r.y:R},{r.width:R},{r.height:R},{R2Csv(detail)}"));
                if(hasTag)
                {
                    _f1Rows++;Row("tag",tagRect,tag.text);
                    if(tagRect.xMin<plate.xMin+9.9f||tagRect.xMax>plate.xMax-9.9f)_f1Outside++;
                    float preferred=tag.GetPreferredValues(tag.text,float.PositiveInfinity,float.PositiveInfinity).x;
                    RecordMechanic("f1_tag_text_"+_f1Rows,"소환 표 실제 글자 폭이 표 사각형 안에 있음",$"text={tag.text}; preferred={preferred:R}; width={tagRect.width:R}",preferred<=tagRect.width+.001f);
                }
                foreach(var chip in images.Where(i=>i.enabled&&i.gameObject.activeInHierarchy&&System.Text.RegularExpressions.Regex.IsMatch(i.name,@"^StatusBack\d+$")))
                {
                    Rect r=F1Rect(chip.rectTransform);Row("chip",r,chip.name);
                    if(hasTag&&F1Area(r,tagRect)>.001f)_f1Overlaps++;
                }
                foreach(var digit in images.Where(i=>i.enabled&&i.gameObject.activeInHierarchy&&System.Text.RegularExpressions.Regex.IsMatch(i.name,@"^StatusCount\d+$")))
                {
                    string index=digit.name.Substring("StatusCount".Length);
                    var back=images.First(i=>i.name=="StatusCountBack"+index);
                    var icon=images.First(i=>i.name=="Status"+index);
                    Rect dr=F1Rect(digit.rectTransform),br=F1Rect(back.rectTransform),ir=F1Rect(icon.rectTransform);
                    _f1Digits++;if(F1Area(dr,ir)>.001f)_f1DigitOverlap++;
                    _f1Pills.Add((path,br));Row("pill",br,$"enabled={back.enabled}; type={back.type}; color={back.color}; digit={dr}; icon={ir}");
                    RecordMechanic("f1_pill_geometry_"+_f1Digits,"흰 알약12×12·숫자9·아이콘과 숫자 교집합0",$"back={br}; digit={dr}; icon={ir}; type={back.type}",back.enabled&&Mathf.Abs(br.width-12)<.1f&&Mathf.Abs(br.height-12)<.1f&&Mathf.Abs(dr.height-9)<.1f&&F1Area(dr,ir)<.001f);
                }
            }
            var button=FindAnyObjectByType<BattleHud>()?.CommandPanelForVerification?.AutoButton;
            if(button!=null&&button.gameObject.activeInHierarchy)
            {
                Rect b=F1Rect(button.GetComponent<RectTransform>()),t=F1Rect(button.GetComponentInChildren<TMPro.TextMeshProUGUI>(true).rectTransform);
                RecordMechanic("f1_auto_inset_"+_captureSequence,"자동 글자 사각형이1.5px 테두리 안쪽",$"button={b}; text={t}",t.xMin>=b.xMin+1.5f&&t.xMax<=b.xMax-1.5f&&t.yMin>=b.yMin+1.5f&&t.yMax<=b.yMax-1.5f);
            }
        }
        private void F1Finish()
        {
            if(!F1Enabled)return;
            Directory.CreateDirectory(_request.captureDirectory);
            File.WriteAllText(Path.Combine(_request.captureDirectory,"fix1-geometry.csv"),_f1Geometry.ToString());
            File.WriteAllText(Path.Combine(_request.captureDirectory,"fix1-capture-frames.csv"),_f1CaptureFrames.ToString());
            RecordMechanic("f1_tag_overlap","모든 소환 표/칩 교집합0·판 안쪽",$"tags={_f1Rows}; overlaps={_f1Overlaps}; outside={_f1Outside}",_f1Rows>0&&_f1Overlaps==0&&_f1Outside==0);
            RecordMechanic("f1_tag_frames","매 렌더 프레임의 모든 소환 표/칩 교집합0·판 안쪽",$"tags={_f1FrameTags}; overlaps={_f1FrameOverlap}; outside={_f1FrameOutside}",_f1FrameTags>0&&_f1FrameOverlap==0&&_f1FrameOutside==0);
            RecordMechanic("f1_digit_overlap","알약 숫자/아이콘 교집합0",$"digits={_f1Digits}; overlaps={_f1DigitOverlap}",_f1Digits>0&&_f1DigitOverlap==0);
            foreach(var group in _f1Pills.GroupBy(p=>p.path))
            {
                var texture=new Texture2D(2,2);
                try
                {
                    if(!File.Exists(group.Key)){RecordMechanic("f1_png_missing","실제 PNG 존재",group.Key,false);continue;}
                    ImageConversion.LoadImage(texture,File.ReadAllBytes(group.Key));
                    foreach(var pill in group)
                    {
                        int bright=0,total=0;float sum=0;
                        for(int y=Mathf.CeilToInt(pill.rect.yMin+2);y<pill.rect.yMax-2;y++)
                        for(int x=Mathf.CeilToInt(pill.rect.xMin+2);x<pill.rect.xMax-2;x++)
                        {Color c=texture.GetPixel(x,y);float l=(c.r+c.g+c.b)/3;sum+=l;total++;if(l>.8f)bright++;}
                        RecordMechanic("f1_png_pill_"+_result.mechanics.Count,"실제 PNG 흰 알약 밝은 면25% 이상·평균 휘도.6 이상",$"path={group.Key}; rect={pill.rect}; bright={bright}/{total}; mean={sum/Mathf.Max(1,total):R}",total>0&&bright>=total*.25f&&sum/total>=.6f);
                    }
                }
                finally {Destroy(texture);}
            }
        }

        // Import 설정을 바꾸지 않고 실제 GPU 텍스처의 alpha를 읽는다.
        private int R2ContactPixels(SpriteRenderer renderer,Rect plate,Camera camera)
        {
            var sprite=renderer.sprite;var texture=sprite.texture;
            if(!_r2ContactAlpha.TryGetValue(texture,out var alpha))
                _r2ContactAlpha[texture]=alpha=R2ReadPixels(texture);
            int pixels=0;
            for(int y=Mathf.CeilToInt(plate.yMin);y<plate.yMax;y++)
            for(int x=Mathf.CeilToInt(plate.xMin);x<plate.xMax;x++)
            {
                var p=renderer.transform.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(x+.5f,y+.5f,camera.WorldToScreenPoint(renderer.transform.position).z)));
                if(renderer.flipX)p.x=-p.x;if(renderer.flipY)p.y=-p.y;
                int tx=Mathf.FloorToInt(p.x*sprite.pixelsPerUnit+sprite.pivot.x+sprite.rect.x),ty=Mathf.FloorToInt(p.y*sprite.pixelsPerUnit+sprite.pivot.y+sprite.rect.y);
                if(tx>=sprite.rect.xMin&&tx<sprite.rect.xMax&&ty>=sprite.rect.yMin&&ty<sprite.rect.yMax&&alpha[ty*texture.width+tx].a>255*.35f)pixels++;
            }
            return pixels;
        }

        private static Color32[] R2ReadPixels(Texture2D texture)
        {
            var previous = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            var readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, temporary);
                RenderTexture.active = temporary;
                readable.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                readable.Apply();
                return readable.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
                Destroy(readable);
            }
        }

        private void R2Snapshot(string tag)
        {
            if(!R2Enabled)return;
            var camera=Camera.main;var grid=GridManager.Instance;
            var panel=FindAnyObjectByType<BattleHud>().CommandPanelForVerification;
            var button=panel.AutoButton;var nav=(RectTransform)button.transform.parent;
            var glass=nav.Find("StageNavigationGlass").GetComponent<Image>();
            bool battle=GameManager.Instance.gameState==BaseEnums.GameState.RoundInProgress;
            string[] names={"TopAutoBattle","SpeedButton","BattlePauseButton","DamageMeterButton","CodexButton","SettingsButton"};
            float[] xs={6,64,122,208,266,324};
            bool layout=Mathf.Abs(nav.rect.width-(battle?382:324))<.5f&&button.gameObject.activeInHierarchy==battle;
            for(int i=battle?0:1;i<names.Length;i++)
            {
                var rect=(RectTransform)nav.Find(names[i]);
                layout&=Vector2.Distance(rect.sizeDelta,new Vector2(52,52))<.5f&&Mathf.Abs(rect.anchoredPosition.x-(xs[i]-(battle?0:58)))<.5f;
            }
            layout&=Mathf.Abs(((RectTransform)nav.Find("NavigationRule")).anchoredPosition.x-(battle?191:133))<.5f;
            var icon=button.transform.Find("AutoCycle").GetComponent<Image>();
            var label=button.GetComponentInChildren<TextMeshProUGUI>();
            bool automatic=GameManager.Instance.ActionScheduler.UsesAutomaticCommands;
            Color gold=new(.953f,.851f,.561f);
            Sprite expected=UIShapes.StageGlassRect(52,52,10,automatic?new Color(.953f,.851f,.561f,.22f):new Color(1,1,1,.08f),automatic?new Color(.953f,.851f,.561f,.22f):new Color(1,1,1,.08f),rim:automatic?new Color(.953f,.851f,.561f,.9f):Color.clear,rimWidth:1.5f,reference:UIShapes.StageNavigation);
            RecordMechanic("r2_navigation_"+tag,"자동52×52·6칸 순서·폭382/324·별도82×62 없음",$"width={nav.rect.width}; auto={ShScreen((RectTransform)button.transform)}; battle={battle}",layout);
            RecordMechanic("r2_auto_style_"+tag,"24px 순환·자동10px·다른 활성 버튼과 같은 금색22%/1.5px",$"icon={icon.rectTransform.rect.size}; font={label.fontSize}; label={label.text}; tint={icon.color}",!battle||button.image.sprite==expected&&icon.color==(automatic?gold:Color.white)&&label.text=="자동"&&label.fontSize==10&&icon.rectTransform.rect.size==new Vector2(24,24));
            Rect box=ShScreen(glass.rectTransform);
            var units=grid.heroList.Concat(grid.enemyList).Where(u=>u!=null&&u.isActive&&u.currentCell?.Card!=null).ToArray();
            var obstacles=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(r=>(r.name is "ActionQueue" or "ActionOrderBar" or "DamageMeter" or "ActionOrder")&&r.gameObject.activeInHierarchy).ToArray();
            foreach(var obstacle in obstacles)
                RecordMechanic("r2_top_clear_"+tag+"_"+obstacle.name,"묶음·서열·피해 집계 교집합0px²",$"nav={box}; other={ShScreen(obstacle)}",!box.Overlaps(ShScreen(obstacle)));
            foreach(var unit in units.Where(u=>u.IsEnemy))
            {
                Rect plate=unit.currentCell.Card.StageHudHitRect(camera);plate.y=Screen.height-plate.yMax;
                RecordMechanic("r2_top_enemy_"+tag+unit.ID+unit.currentCell.name,"묶음·적 판 교집합0px²",$"nav={box}; plate={plate}",!box.Overlaps(plate));
            }
            foreach(var a in units)foreach(var b in units.Where(u=>u!=a))
            {
                Rect ar=a.currentCell.Card.StageHudHitRect(camera),br=b.currentCell.Card.StageHudHitRect(camera);
                bool sorted=Mathf.Abs(ar.yMax-br.yMax)<.01f||ar.yMax>=br.yMax||a.currentCell.Card.StageHudOrder>b.currentCell.Card.StageHudOrder;
                RecordMechanic("r2_band_"+tag+a.currentCell.name+b.currentCell.name,"화면 아래 판 우선·띠4칸 비중첩·31000 미만",$"a={a.currentCell.Card.StageHudOrder}; b={b.currentCell.Card.StageHudOrder}",sorted&&Mathf.Abs(a.currentCell.Card.StageHudOrder-b.currentCell.Card.StageHudOrder)>=4&&a.currentCell.Card.StageHudOrder+3<31000);
            }
            var alphaPixels = new Dictionary<Texture2D, Color32[]>();
            foreach(var owner in units)
            {
                Rect plate=owner.currentCell.Card.StageHudHitRect(camera);
                foreach(var other in units.Where(u=>u!=owner))
                {
                    var rig=other.currentCell.Card.StageProxy?.Frames;if(rig==null)continue;
                    var bounds=rig.Renderer.bounds;
                    Vector3 lo=camera.WorldToScreenPoint(bounds.min),hi=camera.WorldToScreenPoint(bounds.max),crown=camera.WorldToScreenPoint(rig.CrownWorld);
                    Rect face=Rect.MinMaxRect(lo.x,crown.y-(hi.y-lo.y)*.28f,hi.x,crown.y);
                    float width=Mathf.Max(0,Mathf.Min(plate.xMax,face.xMax)-Mathf.Max(plate.xMin,face.xMin));
                    float height=Mathf.Max(0,Mathf.Min(plate.yMax,face.yMax)-Mathf.Max(plate.yMin,face.yMin));
                    var sourceTexture=rig.Renderer.sprite.texture;
                    if(!alphaPixels.TryGetValue(sourceTexture,out var alpha))
                        alphaPixels[sourceTexture]=alpha=R2ReadPixels(sourceTexture);
                    int pixels=0;
                    for(int y=Mathf.CeilToInt(Mathf.Max(plate.yMin,face.yMin));y<Mathf.Min(plate.yMax,face.yMax);y++)
                    for(int x=Mathf.CeilToInt(Mathf.Max(plate.xMin,face.xMin));x<Mathf.Min(plate.xMax,face.xMax);x++)
                    {
                        var renderer=rig.Renderer;var sprite=renderer.sprite;
                        Vector3 p=renderer.transform.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(x+.5f,y+.5f,camera.WorldToScreenPoint(renderer.transform.position).z)));
                        if(renderer.flipX)p.x=-p.x;if(renderer.flipY)p.y=-p.y;
                        int tx=Mathf.FloorToInt(p.x*sprite.pixelsPerUnit+sprite.pivot.x+sprite.rect.x),ty=Mathf.FloorToInt(p.y*sprite.pixelsPerUnit+sprite.pivot.y+sprite.rect.y);
                        if(tx>=sprite.rect.xMin&&tx<sprite.rect.xMax&&ty>=sprite.rect.yMin&&ty<sprite.rect.yMax&&alpha[ty*sourceTexture.width+tx].a>255*.35f)pixels++;
                    }
                    _r2Faces.AppendLine(FormattableString.Invariant($"{tag},{owner.currentCell.name},{other.currentCell.name},face,{pixels},{width*height:R}"));
                    var badge=other.currentCell.Card.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c=>c.name=="StageAttachedElements");
                    if(badge!=null)foreach(var image in badge.GetComponentsInChildren<Image>().Where(i=>i.enabled&&i.name.StartsWith("ElementWell")))
                    {
                        var corners=new Vector3[4];image.rectTransform.GetWorldCorners(corners);
                        Vector2 p0=camera.WorldToScreenPoint(corners[0]),p1=camera.WorldToScreenPoint(corners[2]);
                        Rect r=Rect.MinMaxRect(p0.x,p0.y,p1.x,p1.y);
                        float area=Mathf.Max(0,Mathf.Min(plate.xMax,r.xMax)-Mathf.Max(plate.xMin,r.xMin))*Mathf.Max(0,Mathf.Min(plate.yMax,r.yMax)-Mathf.Max(plate.yMin,r.yMin));
                        _r2Faces.AppendLine(FormattableString.Invariant($"{tag},{owner.currentCell.name},{other.currentCell.name},badge,{Mathf.CeilToInt(area)},{area:R}"));
                    }
                }
            }
        }
    }
}
#endif
