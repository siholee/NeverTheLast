#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BaseClasses;
using Codes.Passive;
using Codes.Restored;
using Combat;
using Core;
using Entities;
using Managers.Stage;
using UnityEngine;
using static BaseClasses.BaseEnums;
using Kind = Managers.ActionScheduler.ActionKind;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        // 2026-11-17: SD 프레임 교체·밀집 열·개별 카드 보정을 실제 렌더 좌표로 검증한다.
        private bool[] V18Mask(SpriteRenderer renderer, Rect? sourceCore = null)
        {
            var mask = new bool[Screen.width * Screen.height];
            var sprite = renderer.sprite;
            var texture = sprite.texture;
            var old = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            var read = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, rt); RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); read.Apply();
                var pixels = read.GetPixels32();
                var camera = Camera.main;
                Vector2 origin = camera.WorldToScreenPoint(renderer.transform.TransformPoint(Vector3.zero));
                Vector2 axisX = (Vector2)camera.WorldToScreenPoint(renderer.transform.TransformPoint(Vector3.right)) - origin;
                Vector2 axisY = (Vector2)camera.WorldToScreenPoint(renderer.transform.TransformPoint(Vector3.up)) - origin;
                float det = axisX.x * axisY.y - axisX.y * axisY.x;
                Rect rect = sprite.rect, tr = sprite.textureRect;
                for (int y = 0; y < Screen.height; y++) for (int x = 0; x < Screen.width; x++)
                {
                    Vector2 d = new Vector2(x + .5f, y + .5f) - origin;
                    float lx = (d.x * axisY.y - d.y * axisY.x) / det;
                    float ly = (axisX.x * d.y - axisX.y * d.x) / det;
                    if (renderer.flipX) lx = -lx;
                    if (renderer.flipY) ly = -ly;
                    float u = (lx * sprite.pixelsPerUnit + sprite.pivot.x) / rect.width;
                    float v = (ly * sprite.pixelsPerUnit + sprite.pivot.y) / rect.height;
                    if (u < 0 || u >= 1 || v < 0 || v >= 1) continue;
                    if (sourceCore.HasValue && !sourceCore.Value.Contains(new Vector2(u * 1024, (1-v) * 1280))) continue;
                    int tx = Mathf.FloorToInt(rect.x + u * rect.width), ty = Mathf.FloorToInt(rect.y + v * rect.height);
                    if (tx < tr.xMin || tx >= tr.xMax || ty < tr.yMin || ty >= tr.yMax) continue;
                    mask[y * Screen.width + x] = pixels[ty * texture.width + tx].a >= 129;
                }
            }
            finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); Destroy(read); }
            return mask;
        }

        private Rect V18Bounds(bool[] mask)
        {
            int left=Screen.width, right=-1, bottom=Screen.height, top=-1;
            for(int p=0;p<mask.Length;p++) if(mask[p])
            { int x=p%Screen.width,y=p/Screen.width; left=Math.Min(left,x);right=Math.Max(right,x);bottom=Math.Min(bottom,y);top=Math.Max(top,y); }
            return Rect.MinMaxRect(left,Screen.height-1-top,right+1,Screen.height-bottom);
        }

        private void V18ScoutLabelDistances()
        {
            var units=AliveEnemies().Concat(AliveAllies()).Where(u=>Effects.Vfx.CardMotion.ViewOf(u)?.StageProxy!=null).OrderBy(u=>u.currentCell.yPos).ToArray();
            var masks=units.Select(u=>V18Mask(Effects.Vfx.CardMotion.ViewOf(u).StageProxy.Frames.Renderer)).ToArray();
            var popup=FindFirstObjectByType<Effects.StatusPopup>();
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            var entries=(System.Collections.IEnumerable)typeof(Effects.StatusPopup).GetField("_live",flags).GetValue(popup);
            foreach(var entry in entries)
            {
                var notice=entry.GetType().GetField("Notice",flags).GetValue(entry);
                var target=(Unit)notice.GetType().GetField("Target",flags).GetValue(notice);
                if(target.ID!=11143)continue;
                var label=(TMPro.TextMeshProUGUI)entry.GetType().GetField("Label",flags).GetValue(entry);
                label.ForceMeshUpdate();
                Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity),max=new(float.NegativeInfinity,float.NegativeInfinity);
                foreach(var glyph in label.textInfo.characterInfo.Take(label.textInfo.characterCount).Where(c=>c.isVisible))
                {
                    min=Vector2.Min(min,RectTransformUtility.WorldToScreenPoint(null,label.transform.TransformPoint(glyph.bottomLeft)));
                    max=Vector2.Max(max,RectTransformUtility.WorldToScreenPoint(null,label.transform.TransformPoint(glyph.topRight)));
                }
                // 아이콘까지 포함한 라벨 경계로 중앙선과 다른 유닛 귀속을 검사한다.
                var icon=label.transform.parent.Find("StatusGlyph") as RectTransform;
                var corners=new Vector3[4];icon.GetWorldCorners(corners);
                foreach(var corner in corners)
                {
                    Vector2 p=RectTransformUtility.WorldToScreenPoint(null,corner);
                    min=Vector2.Min(min,p);max=Vector2.Max(max,p);
                }
                var backing=label.transform.parent.Find("ScoutNoticeBacking")?.GetComponent<UnityEngine.UI.Image>();
                bool backed=backing!=null && backing.gameObject.activeSelf;
                if(backed)
                {
                    backing.rectTransform.GetWorldCorners(corners);
                    foreach(var corner in corners)
                    { Vector2 point=RectTransformUtility.WorldToScreenPoint(null,corner);min=Vector2.Min(min,point);max=Vector2.Max(max,point); }
                    // 검정 배경 위 .85 흰색 합성은 모든 원화보다 어두운 최악의 받침판이다.
                    float Luminance(Color c) => .2126f*Mathf.GammaToLinearSpace(c.r)+.7152f*Mathf.GammaToLinearSpace(c.g)+.0722f*Mathf.GammaToLinearSpace(c.b);
                    float alpha=backing.color.a;
                    Color plate=backing.color*alpha;plate.a=1;
                    float contrast=(Luminance(plate)+.05f)/(Luminance(label.color)+.05f);
                    RecordMechanic($"정찰병 받침판 대비 row{target.currentCell.yPos}",">=4.5:1 (검정 원화 위 최악 합성)",
                        $"contrast={contrast:F3};text={label.color};plate={backing.color};bounds=({min.x:F3},{Screen.height-max.y:F3})..({max.x:F3},{Screen.height-min.y:F3})",contrast>=4.5f);
                }
                if(backed && target.currentCell.yPos==2)
                {
                    float topDepth=(Screen.height-(min.y+max.y)*.5f)-V18Bounds(masks[Array.IndexOf(units,target)]).yMin;
                    // 2026-11-17 Root 결정: 타 실루엣 비중첩 우선, 자기 갓 꼭대기 아래 130px까지 허용.
                    bool onOwnSilhouette=masks[Array.IndexOf(units,target)].Where((pixel,p)=>pixel &&
                        p%Screen.width+.5f>=min.x && p%Screen.width+.5f<=max.x &&
                        p/Screen.width+.5f>=min.y && p/Screen.width+.5f<=max.y).Any();
                    RecordMechanic("정찰병 받침판 꼭대기 높이","자기 실루엣 안·자기 갓 꼭대기 아래 <=130px (타 실루엣 비중첩 우선)",
                        $"depth={topDepth:F3}px;onOwnSilhouette={onOwnSilhouette}",onOwnSilhouette && topDepth>=0f && topDepth<=130f);
                    int ownIndex=Array.IndexOf(units,target),stride=Screen.width+1;
                    int[] ownPrefix=new int[(Screen.width+1)*(Screen.height+1)],otherPrefix=new int[ownPrefix.Length];
                    for(int y=0;y<Screen.height;y++)
                    {
                        int ownRow=0,otherRow=0;
                        for(int x=0;x<Screen.width;x++)
                        {
                            int pixel=y*Screen.width+x;
                            if(masks[ownIndex][pixel])ownRow++;
                            for(int i=0;i<masks.Length;i++)
                                if(i!=ownIndex && masks[i][pixel]) {otherRow++;break;}
                            ownPrefix[(y+1)*stride+x+1]=ownPrefix[y*stride+x+1]+ownRow;
                            otherPrefix[(y+1)*stride+x+1]=otherPrefix[y*stride+x+1]+otherRow;
                        }
                    }
                    int Pixels(int[] prefix,int x,int y,int w,int h) => prefix[(y+h)*stride+x+w]-prefix[y*stride+x+w]-prefix[(y+h)*stride+x]+prefix[y*stride+x];
                    Rect ownBounds=V18Bounds(masks[ownIndex]);
                    int free=0;float plateWidth=max.x-min.x,plateHeight=max.y-min.y;
                    for(int depth=20;depth<=40;depth++)
                    for(int x=Screen.width/2+16;x<=Mathf.CeilToInt(ownBounds.xMax);x++)
                    {
                        int y=Mathf.RoundToInt(Screen.height-ownBounds.yMin-depth-plateHeight*.5f),w=Mathf.CeilToInt(plateWidth),h=Mathf.CeilToInt(plateHeight);
                        if(y<0||y+h>Screen.height||x+w>Screen.width)continue;
                        if(Pixels(ownPrefix,x,y,w,h)>0 && Pixels(otherPrefix,x,y,w,h)==0)free++;
                    }
                    RecordMechanic("정찰병 갓 꼭대기 띠 참고","20~40px·중앙선 16px·자기 원화 겹침·타 원화 비중첩 후보 수 기록",
                        $"plate={plateWidth:F3}x{plateHeight:F3}px;top={ownBounds.yMin:F3}px;freeRasterPositions={free};1px격자,8px여유검사이전",true);
                }
                var distances=new List<string>();
                float ownDistance=float.MaxValue,otherDistance=float.MaxValue;
                for(int i=0;i<units.Length;i++)
                {
                    float d=float.MaxValue;
                    for(int p=0;p<masks[i].Length;p++)if(masks[i][p])
                    {
                        float x=p%Screen.width+.5f,y=p/Screen.width+.5f;
                        float dx=Mathf.Max(min.x-x,0,x-max.x),dy=Mathf.Max(min.y-y,0,y-max.y);
                        d=Mathf.Min(d,dx*dx+dy*dy);
                    }
                    distances.Add($"{(units[i].IsEnemy?"enemy":"ally")}{units[i].ID}/row{units[i].currentCell.yPos}{(units[i]==target?"(self)":"")}={Mathf.Sqrt(d):F3}px;mask={V18Bounds(masks[i])}");
                    if(units[i]==target)ownDistance=Mathf.Sqrt(d);
                    else otherDistance=Mathf.Min(otherDistance,Mathf.Sqrt(d));
                }
                RecordMechanic($"정찰병 라벨 귀속 row{target.currentCell.yPos}","글자 경계→alpha129 실루엣 최근접 거리(상자 기준)",
                    $"{label.text};text=({min.x:F3},{Screen.height-max.y:F3})..({max.x:F3},{Screen.height-min.y:F3});"+string.Join(" / ",distances),ownDistance<=60f);
                float centerMargin=target.IsEnemy ? min.x-Screen.width*.5f : Screen.width*.5f-max.x;
                RecordMechanic($"정찰병 라벨 중앙선 row{target.currentCell.yPos}",">=16px",$"margin={centerMargin:F3}px",centerMargin>=16f);
                RecordMechanic($"정찰병 라벨 타 실루엣 row{target.currentCell.yPos}",">=8px·자기가 최근접",$"self={ownDistance:F3}px;other={otherDistance:F3}px;backed={backed}",otherDistance>=8f && ownDistance<otherDistance);
                RecordMechanic($"정찰병 원화 중첩 받침판 row{target.currentCell.yPos}","원화 비중첩 또는 받침판 사용",$"self={ownDistance:F3}px;backed={backed}",ownDistance>0f || backed);
            }
        }

        private void V18Gap(Unit a, Unit b)
        {
            var am=V18Mask(Effects.Vfx.CardMotion.ViewOf(a).StageProxy.Frames.Renderer);
            var bm=V18Mask(Effects.Vfx.CardMotion.ViewOf(b).StageProxy.Frames.Renderer);
            var border=new List<Vector2Int>();
            for(int y=1;y<Screen.height-1;y++) for(int x=1;x<Screen.width-1;x++)
            { int p=y*Screen.width+x; if(bm[p] && (!bm[p-1]||!bm[p+1]||!bm[p-Screen.width]||!bm[p+Screen.width]))border.Add(new Vector2Int(x,y)); }
            float distance=float.MaxValue;
            for(int y=1;y<Screen.height-1;y++) for(int x=1;x<Screen.width-1;x++)
            {
                int p=y*Screen.width+x;
                if(!am[p])continue;
                if(bm[p]){distance=0;break;}
                if(am[p-1]&&am[p+1]&&am[p-Screen.width]&&am[p+Screen.width])continue;
                foreach(var q in border) distance=Math.Min(distance,(new Vector2(x,y)-q).sqrMagnitude);
            }
            distance=Mathf.Sqrt(distance);
            RecordMechanic($"혼합 실루엣 간격 {a.ID}/{b.ID}",">=12px",$"distance={distance:F3}px;A={V18Bounds(am)};B={V18Bounds(bm)}",distance>=12f);
        }

        private void V18Overlap(string label, Unit[] units, Rect core)
        {
            var renderers = units.Select(u => Effects.Vfx.CardMotion.ViewOf(u).StageProxy.Frames.Renderer).ToArray();
            var masks = renderers.Select(r => V18Mask(r)).ToArray();
            var cores = renderers.Select(r => V18Mask(r, core)).ToArray();
            for (int i = 0; i < units.Length; i++) for (int j = i + 1; j < units.Length; j++)
            {
                int overlap = 0, covered = 0;
                int behind = renderers[i].sortingOrder < renderers[j].sortingOrder ? i : j;
                int ahead = behind == i ? j : i;
                for (int p = 0; p < masks[i].Length; p++)
                {
                    if (masks[i][p] && masks[j][p]) overlap++;
                    if (cores[behind][p] && masks[ahead][p]) covered++;
                }
                float ratio = (float)overlap / Mathf.Min(masks[i].Count(v => v), masks[j].Count(v => v));
                RecordMechanic($"{label} {i}/{j} 불투명 실루엣", "교집합/작은 면적 <=25%, 뒤 개체 핵심부 가림0px",
                    $"overlap={overlap}px;ratio={ratio:P3};coreCovered={covered}px;areas={masks[i].Count(v=>v)}/{masks[j].Count(v=>v)};screen={Screen.width}x{Screen.height}", ratio <= .25f && covered == 0);
            }
        }

        private IEnumerator V18HeadFrames(Unit scylla, int count)
        {
            var rig = Effects.Vfx.CardMotion.ViewOf(scylla).StageProxy.Frames;
            yield return null;
            string prefix = count == 6 ? "SCYLLA_SD" : $"SCYLLA_H{count}_SD";
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var poseMethod = typeof(Entities.View.SdFrameRig).GetMethod("SetPose", flags);
            var before = rig.Renderer.transform.localPosition;
            var scale = rig.Renderer.transform.localScale;
            // 정상 행동 모션과 독립된 프레임 교체 검사. 포즈 유지 확인 후 기존 시계는 그대로 둔다.
            foreach (Entities.View.SdFrameRig.Pose pose in Enum.GetValues(typeof(Entities.View.SdFrameRig.Pose)))
            {
                poseMethod.Invoke(rig, new object[] { pose });
                BaiumCheck($"H{count}/{pose} 프레임", prefix + "_" + pose, rig.Renderer.sprite.name);
                BaiumCheck($"H{count}/{pose} 위치·배율 유지", true,
                    rig.Renderer.transform.localPosition == before && rig.Renderer.transform.localScale == scale);
            }
            poseMethod.Invoke(rig, new object[] { Entities.View.SdFrameRig.Pose.IDLE });
            yield return CaptureStill($"v18_scylla_H{count}");
            BaiumCheck($"H{count} 촬영 접두어 유지", prefix, rig.FramePrefix);
        }

        private IEnumerator ScenarioSdFixV18(VerifyScenarioRequest config)
        {
            DebugMode.BeginSession(); _yvFailures.Clear();
            var game = GameManager.Instance; bool enabled = game.enabled;
            try
            {
                if (Managers.Stage.VisualModeState.Current == Managers.Stage.VisualMode.Card)
                {
                    yield return OdysseyManual(config, 23);
                    yield return WaitFeedbackTime(1.5f);
                    yield return CaptureStill("v18_abyss_horror_card");
                    var view = Effects.Vfx.CardMotion.ViewOf(AliveEnemies().Single());
                    const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    var portrait = (SpriteRenderer)typeof(Entities.View.UnitCardView).GetField("_portrait", flags).GetValue(view);
                    var orb = (RectTransform)typeof(Entities.View.UnitCardView).GetField("_ultRoot", flags).GetValue(view);
                    var mask = V18Mask(portrait);
                    var corners = new Vector3[4]; orb.GetWorldCorners(corners);
                    Vector2 lo = Camera.main.WorldToScreenPoint(corners[0]), hi = Camera.main.WorldToScreenPoint(corners[2]);
                    Vector2 center = (lo + hi) * .5f, radius = (hi - lo) * .5f;
                    int area = 0, covered = 0;
                    for (int y=0;y<Screen.height;y++) for (int x=0;x<Screen.width;x++)
                    {
                        Vector2 d = new((x+.5f-center.x)/radius.x,(y+.5f-center.y)/radius.y);
                        if (d.sqrMagnitude>1) continue;
                        area++; if(mask[y*Screen.width+x]) covered++;
                    }
                    int left=Screen.width, right=0;
                    for(int p=0;p<mask.Length;p++) if(mask[p]) {left=Math.Min(left,p%Screen.width);right=Math.Max(right,p%Screen.width);}
                    var glass = ((GameObject)typeof(Entities.View.UnitCardView).GetField("_bottomGlass",flags).GetValue(view)).GetComponent<RectTransform>();
                    glass.GetWorldCorners(corners);
                    float cardLeft=Camera.main.WorldToScreenPoint(corners[0]).x;
                    float cardRight=Camera.main.WorldToScreenPoint(corners[2]).x;
                    float visible=1f-(float)covered/area;
                    Rect portraitBounds=V18Bounds(mask);
                    float panelTop=Screen.height-Camera.main.WorldToScreenPoint(corners[2]).y;
                    RecordMechanic("심연의 공포 Card 높이·접점", "원화 하단이 정보판 뒤에 붙음",
                        $"portrait={portraitBounds};panelTop={panelTop:F3};gap={panelTop-portraitBounds.yMax:F3}px",portraitBounds.yMax>=panelTop);
                    RecordMechanic("심연의 공포 Card HUD·폭", "원형 면적 노출>=80%, 불투명 원화 카드 폭 내",
                        $"visible={visible:P3};covered={covered}/{area}px;portraitX={left}..{right};cardX={cardLeft:F2}..{cardRight:F2};orb={lo}..{hi}",
                        visible>=.8f && left>=cardLeft && right<=cardRight);
                    OsFinish(enabled);
                    yield break;
                }
                yield return OdysseyManual(config, 17);
                yield return WaitFeedbackTime(1.5f);
                yield return CaptureStill("v18_three_scouts");
                V18Overlap("정찰병3", AliveEnemies().OrderBy(u=>u.currentCell.yPos).ToArray(), new Rect(300, 620, 400, 370));
                yield return OdysseyManual(config, 20);
                yield return WaitFeedbackTime(1.5f);
                yield return CaptureStill("v18_hunter_siren");
                var siren = AliveEnemies().Single(u=>u.ID==11145);
                var hunter = AliveEnemies().Single(u=>u.ID==11142);
                var sirenRig = Effects.Vfx.CardMotion.ViewOf(siren).StageProxy.Frames;
                var sm = V18Mask(sirenRig.Renderer, new Rect(300,360,330,440));
                var hm = V18Mask(Effects.Vfx.CardMotion.ViewOf(hunter).StageProxy.Frames.Renderer);
                RecordMechanic("상어·세이렌 표시 높이", "상어 scale .90, 표시 높이 기록",
                    $"hunter={V18Bounds(hm)};siren={V18Bounds(V18Mask(sirenRig.Renderer))}",true);
                int hidden = sm.Where((v,i)=>v && hm[i]).Count();
                RecordMechanic("세이렌 얼굴·상체 가림", "0px", $"{hidden}px / {sm.Count(v=>v)}px", hidden==0);
                yield return OdysseyManual(config, 22);
                yield return WaitFeedbackTime(1.5f);
                yield return CaptureStill("v18_mixed_rear_siren");
                siren = AliveEnemies().Single(u=>u.ID==11145);
                V18Gap(AliveEnemies().Single(u=>u.ID==11144),siren);
                V18Overlap("혼합 후열 세이렌·정찰병",new[]{siren,AliveEnemies().Single(u=>u.ID==11143)},new Rect(300,360,330,440));
                sm = V18Mask(Effects.Vfx.CardMotion.ViewOf(siren).StageProxy.Frames.Renderer, new Rect(300,360,330,440));
                foreach(var other in AliveEnemies().Where(u=>u!=siren))
                {
                    var otherRenderer = Effects.Vfx.CardMotion.ViewOf(other).StageProxy.Frames.Renderer;
                    var sirenRenderer = Effects.Vfx.CardMotion.ViewOf(siren).StageProxy.Frames.Renderer;
                    hm = V18Mask(otherRenderer);
                    int intersection = sm.Where((v,i)=>v && hm[i]).Count();
                    hidden = otherRenderer.sortingOrder > sirenRenderer.sortingOrder ? intersection : 0;
                    RecordMechanic($"혼합 후열 세이렌·{other.ID} 얼굴·상체 가림", "앞에 그려지는 타 유닛의 핵심부 가림0px",
                        $"hidden={hidden}px;intersection={intersection}px;core={sm.Count(v=>v)}px;orders={sirenRenderer.sortingOrder}/{otherRenderer.sortingOrder}", hidden==0);
                }
                yield return OdysseyManual(config, 24);
                Unit scylla = AliveEnemies().Single(), source = AliveAllies().First();
                Unit provider = OdysseyProvider();
                yield return V18HeadFrames(scylla, 6);
                OdysseyLethalHit(scylla, source);
                yield return V18HeadFrames(scylla, 4);
                OdysseyBreak(scylla, provider);
                yield return V18HeadFrames(scylla, 3);
                // 강인도를 복원한 뒤 실제 격파로 3→2, 다음 목숨 소진으로 2→1.
                scylla.ClearToughness();
                scylla.GrantToughness(150, provider);
                OdysseyBreak(scylla, provider);
                yield return V18HeadFrames(scylla, 2);
                OdysseyLethalHit(scylla, source);
                yield return V18HeadFrames(scylla, 1);
                yield return WaitFeedbackTime(2.2f);
                yield return CaptureStill("v18_scylla_H1_clean");
                if(config.trigger == "label_fix3")
                {
                    // 현행 패턴에는 밀집 후열+전열 조합이 없다. 실제 혼합 패턴과 보조 조건을 분리한다.
                    yield return OdysseyManual(config, 19);
                    yield return WaitFeedbackTime(1.5f);
                    yield return CaptureStill("v18_native_stage19_front_rear_no_offset");
                    V18Gap(AliveEnemies().Single(u=>u.ID==11146),AliveEnemies().Single(u=>u.ID==11144));
                    yield return OdysseyManual(config, 22);
                    var grid=GridManager.Instance;
                    grid.SpawnUnit(1,1,true,11142);
                    VisualModeState.Set(VisualMode.Card);
                    VisualModeState.Set(VisualMode.Stage);
                    grid.RequestFieldLayoutRefresh();
                    yield return null;
                    yield return WaitFeedbackTime(1.5f);
                    yield return CaptureStill("v18_supplemental_stage22_plus_front_hunter");
                    foreach(var rear in AliveEnemies().Where(u=>u.currentCell.xPos==2))
                    {
                        var mask=V18Mask(Effects.Vfx.CardMotion.ViewOf(rear).StageProxy.Frames.Renderer);
                        Rect silhouette=V18Bounds(mask);
                        var meter=GameObject.Find("DamageMeter").GetComponent<RectTransform>();
                        var corners=new Vector3[4];meter.GetWorldCorners(corners);
                        Vector2 lo=RectTransformUtility.WorldToScreenPoint(null,corners[0]),hi=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
                        int hudPixels=0;
                        for(int p=0;p<mask.Length;p++)if(mask[p] && p%Screen.width>=lo.x && p%Screen.width<=hi.x && p/Screen.width>=lo.y && p/Screen.width<=hi.y)hudPixels++;
                        RecordMechanic($"보조 혼합 {rear.ID} 불투명 경계", "화면 내부·HUD 교집합0px",
                            $"{silhouette};rightMargin={Screen.width-silhouette.xMax:F3}px;hudPixels={hudPixels};hud=({lo}..{hi})",
                            silhouette.xMin>=0 && silhouette.xMax<=Screen.width && hudPixels==0);
                        V18Gap(rear,AliveEnemies().Single(u=>u.currentCell.xPos==1));
                    }
                }
            }
            finally { game.enabled = enabled; }
            OsFinish(enabled);
        }

        private static void ResolveOdysseyRecruitForVerification()
        {
            var game = GameManager.Instance;
            if (game.ThemeStoryActive)
            {
                game.ThemeStory.Skip();
                if (game.ThemeStory.WaitingForRecruit) game.CancelRecruitForRoster();
                game.CompleteThemeStory();
                return;
            }
            var current = (StageEventData)typeof(GameManager).GetField("currentStageEvent", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(game);
            if (game.gameState != GameState.EventStage || current?.id != GameManager.OdysseyRecruitEventId) return;
            game.CancelRecruitForRoster();
            game.CompleteEventStage();
        }

        private static void OdysseyBreak(Unit enemy, Unit source)
        {
            enemy.TakeDamage(new DamageContext(source, 1, CodeType.Normal,
                new() { DamageTag.NormalAttack, DamageTag.SingleTarget, DamageTag.TrueDamage }) { ToughnessReduction = 10000 });
        }

        private static DamageContext OdysseyLethalHit(Unit enemy, Unit source, float reduction = 0)
        {
            var hit = new DamageContext(source, enemy.HpMax * 10, CodeType.Normal,
                new() { DamageTag.SingleTarget, DamageTag.NormalAttack, DamageTag.TrueDamage })
                { ToughnessReduction = reduction };
            enemy.TakeDamage(hit);
            return hit;
        }

        private void OdysseyCheckDisplay(Unit unit, int expected)
        {
            string key = unit.ID == 13090 ? OdysseyEnemyTrait.HeadsKey : OdysseyEnemyTrait.LivesKey;
            var status = unit.ActiveStatuses.SingleOrDefault(s => s.Key == key);
            string name = unit.ID == 13090 ? $"남은 머리 {expected}" : $"남은 목숨 {expected}";
            BaiumCheck($"{unit.ID} 현재 수 표시 문자열", name, status?.StatusName ?? "상태 없음");
            BaiumCheck($"{unit.ID} 상태 아이콘 표시 수", expected, OdysseyEnemyTrait.DisplayCount(status));
            var view = Effects.Vfx.CardMotion.ViewOf(unit);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var statuses = view == null ? null : typeof(Entities.View.UnitCardView).GetField("_dotStatuses", flags)?.GetValue(view) as List<Entities.Status.UnitStatus>;
            var counts = view == null ? null : typeof(Entities.View.UnitCardView).GetField("_dotStackCounts", flags)?.GetValue(view) as List<int>;
            var digits = view == null ? null : typeof(Entities.View.UnitCardView).GetField("_dotCounts", flags)?.GetValue(view) as UnityEngine.UI.Image[];
            int slot = statuses?.FindIndex(s => s.Key == key) ?? -1;
            BaiumCheck($"{unit.ID} 실제 HUD 숫자 활성·수 일치", true,
                slot >= 0 && counts != null && digits != null && slot < counts.Count && slot < digits.Length &&
                counts[slot] == expected && digits[slot].isActiveAndEnabled == (expected > 0) &&
                (expected == 0 || digits[slot].sprite == Managers.UI.Theme.UIShapes.Digit(expected, Color.white) ||
                    Managers.Stage.VisualModeState.Current == Managers.Stage.VisualMode.Card &&
                    digits[slot].sprite == Managers.UI.Theme.StatusIcons.PixelStackDigit(expected)));
        }

        private IEnumerator OdysseyWaitNotice(string name, int count = 1, string companion = null)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            bool visible = false;
            do
            {
                yield return null;
                string[] names = FeedbackNames();
                visible = names.Count(n => n.StartsWith(name, StringComparison.Ordinal)) >= count &&
                    (companion == null || names.Any(n => n.StartsWith(companion, StringComparison.Ordinal)));
            } while (!visible && Time.realtimeSinceStartup < deadline);
            BaiumCheck($"실제 팝업 노출 {name}" + (companion == null ? "" : $" / {companion}"), true, visible);
        }

        private static bool OdysseyPopupVisible(string name, int count)
        {
            return FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Count(t => t.name == "StatusName" && t.text.StartsWith(name, StringComparison.Ordinal) &&
                    t.color.a * t.canvasRenderer.GetAlpha() * t.GetComponentsInParent<CanvasGroup>().Aggregate(1f, (a,g) => a*g.alpha) >= .8f) >= count;
        }

        private IEnumerator OdysseyPopupCapture(string tag, string name, int count = 1)
        {
            // 갱신 직전 줄의 alpha와 행동서열 전환 프레임을 새 알림으로 오인하지 않는다.
            yield return WaitFeedbackTime(.16f);
            string MeterText() => string.Join("/", FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => t.name == "Total" && t.transform.parent.name == "DamageMeter").Select(t => t.text));
            if(tag.Contains("rebirth"))
            {
                RecordMechanic(tag+" 피해 집계 갱신 전", "실제 누계·표시", $"total={DamageMeter.Total()},display={MeterText()}",true);
                // 고정 연출 시계와 실시간 0.2초 표시 주기를 분리한다. 두 모드 모두 같은 Tick으로 현재 누계를 렌더한다.
                var hud=FindFirstObjectByType<Managers.UI.HUD.BattleHud>();
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var meter=typeof(Managers.UI.HUD.BattleHud).GetField("_damageMeter",flags)?.GetValue(hud) as Managers.UI.HUD.DamageMeterPanel;
                if(meter!=null)
                {
                    typeof(Managers.UI.HUD.DamageMeterPanel).GetField("_nextRefreshAt",flags).SetValue(meter,0f);
                    meter.Tick();
                }
            }
            if (tag.Contains("health_threshold")) yield return WaitFeedbackTime(.4f);
            float deadline = Time.realtimeSinceStartup + 10f;
            bool visible;
            do
            {
                yield return null;
                yield return EndOfFrame;
                var queue=GameObject.Find("ActionQueue");
                bool queueSettled=queue==null || queue.GetComponentsInChildren<CanvasGroup>()
                    .All(g=>g.alpha<=.03f || g.alpha>=.99f);
                visible = queueSettled && OdysseyPopupVisible(name,count) &&
                    (!tag.Equals("odyssey_scout_rebirth") || Managers.Stage.VisualModeState.Current != Managers.Stage.VisualMode.Stage || OdysseyPopupVisible("남은 목숨 2",2)) &&
                    (!tag.Contains("heads_3_after_rebirth") || OdysseyPopupVisible("부활 · 남은 목숨 2",1)) &&
                    (!tag.Contains("heads_1_last_life") || OdysseyPopupVisible("부활 · 남은 목숨 1",1) && OdysseyPopupVisible("강인도 격파",1)) &&
                    (!tag.Contains("rebirth_charge_cancelled") || OdysseyPopupVisible(tag.Contains("11145") ? "노래 중단" : "압살 중단",1));
            } while (!visible && Time.realtimeSinceStartup < deadline);
            // 같은 줄의 문구 갱신 전 alpha를 새 문구의 가시성으로 오인하지 않는다.
            BaiumCheck(tag + " 캡처 팝업 alpha>=0.8", true, visible);
            if (visible)
            {
                RecordMechanic(tag+" PNG 알림 alpha·좌표", "요구 알림 alpha>=0.8·서열 전환 종료",
                    string.Join(" / ",FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
                        .Where(t=>t.name=="StatusName").Select(t=>t.text+":alpha="+
                            (t.color.a*t.canvasRenderer.GetAlpha()*t.GetComponentsInParent<CanvasGroup>().Aggregate(1f,(a,g)=>a*g.alpha)).ToString("F3")+
                            ":position="+t.rectTransform.parent.position)),true);
                if(tag=="odyssey_scout_rebirth" && Managers.Stage.VisualModeState.Current==Managers.Stage.VisualMode.Stage)
                    V18ScoutLabelDistances();
                Capture(tag);
                if (tag.Contains("rebirth"))
                {
                    RecordMechanic(tag + " 피해 집계 촬영 시점", "실제 누계·표시·프레임 기록",
                        $"total={DamageMeter.Total()},display={MeterText()},frame={Time.frameCount},time={Time.unscaledTime}", true);
                    RecordMechanic(tag + " 피해 집계 갱신 후", DamageMeter.Total().ToString("N0"), MeterText(),
                        MeterText() == DamageMeter.Total().ToString("N0"));
                }
            }
            else BaiumCheck(tag + " 팝업 진단", name, string.Join(" / ",
                FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(t => t.name == "StatusName").Select(t => t.text + ":" +
                        t.GetComponentsInParent<CanvasGroup>().Aggregate(1f,(a,g) => a*g.alpha))));
            yield return null;
        }

        private static Unit OdysseyProvider()
        {
            var grid = GridManager.Instance;
            Unit orpheus = grid.heroList.FirstOrDefault(u => u != null && u.isActive && u.ID == 25 && u.IsOnField);
            if (orpheus == null)
            {
                Unit bench = grid.heroList.FirstOrDefault(u => u != null && u.ID == 25);
                if (bench != null) grid.RetireUnit(bench);
                Unit old = AliveAllies().First();
                var cell = old.currentCell;
                grid.RetireUnit(old);
                cell.reservedTime = 0;
                grid.PruneUnitLists();
                orpheus = grid.SpawnUnit(cell.xPos, cell.yPos, false, 25);
            }
            orpheus.ActivePassiveCodes.OfType<OrpheusCheatedDeath>().Single().CastCode();
            return orpheus;
        }

        private IEnumerator OdysseyManual(VerifyScenarioRequest config, int stage)
        {
            yield return LegionManualStage(config, stage);
            foreach (Unit ally in AliveAllies()) YvBoostEnemy(ally);
            foreach (Unit enemy in AliveEnemies()) CfNoCrit(enemy);
        }

        private sealed class OdysseyExecutionReduction : Effects.Base.BaseEffect
        {
            public OdysseyExecutionReduction() : base(0) { }
            public override float ReceivingDamageModifier(Unit unit, DamageContext context)
                => context?.IsExecution == true ? .75f : 1f;
        }

        private static void OdysseyEquipExecution(Unit source, params int[] ids)
        {
            foreach (var passive in source.ActivePassiveCodes.ToList()) passive.StopCode();
            source.ApplyRewardCodeInventory(ids.Concat(Enumerable.Repeat(0, 7 - ids.Length)).ToList(), new List<int>());
            foreach (int id in ids) YvCode(source, id)?.CastCode();
        }

        private IEnumerator OdysseyExecutionChecks(VerifyScenarioRequest config)
        {
            // 33층의 적 묶음 레벨에서 원본 데이터 그대로 목숨 3개인 정찰병을 만든다.
            foreach (int[] rewards in new[] { new[] { 902 }, new[] { 805 } })
            {
                yield return OdysseyManual(config, 33);
                var grid = GridManager.Instance;
                var cell = AliveEnemies().First().currentCell;
                foreach (Unit old in AliveEnemies()) grid.RetireUnit(old);
                cell.reservedTime = 0;
                grid.PruneUnitLists();
                Unit scout = grid.SpawnUnit(cell.xPos, cell.yPos, true, 11143);
                Unit source = AliveAllies().First();
                OdysseyEquipExecution(source, rewards);
                string label = "처형 " + string.Join("+", rewards);
                BaiumCheck(label + " 정찰병 목숨3 준비", 3, scout.LivesRemaining);
                for (int hitIndex = 1; hitIndex <= 2; hitIndex++)
                {
                    if (hitIndex == 1) scout.ModifyHp(20);
                    using (var log = new YvRecorder())
                    {
                        var trigger = new DamageContext(source, hitIndex == 1 ? 1 : scout.HpCurr - 10,
                            CodeType.Normal, new() { DamageTag.NormalAttack, DamageTag.SingleTarget, DamageTag.TrueDamage })
                            { ToughnessReduction = 0 };
                        scout.TakeDamage(trigger);
                        var executions = log.Dealt.Where(h => h.Target == scout && h.DamageContext.IsExecution).ToList();
                        BaiumCheck(label + $" 타격{hitIndex} 목숨 정확히1 감소", 3 - hitIndex, scout.LivesRemaining);
                        BaiumCheck(label + $" 타격{hitIndex} 새 목숨 HP 가득", scout.HpMax, scout.HpCurr);
                        BaiumCheck(label + $" 타격{hitIndex} 처형1회·다음 목숨 추가피해0", true,
                            executions.Count == 1 && executions[0].DamageContext.LifeLost &&
                            executions[0].DamageDealt == (hitIndex == 1 ? 19 : 10));
                    }
                }
                // 트리거 자체가 격파한 타격은 낮은 HP라도 다시 처형하지 않는다.
                OdysseyEquipExecution(source);
                source = OdysseyProvider();
                OdysseyEquipExecution(source, rewards);
                source.ActivePassiveCodes.OfType<OrpheusCheatedDeath>().Single().CastCode();
                scout.GrantToughness(30, source);
                scout.ModifyHp(20);
                using (var log = new YvRecorder())
                {
                    var breaking = new DamageContext(source, 1, CodeType.Normal,
                        new() { DamageTag.NormalAttack, DamageTag.SingleTarget, DamageTag.TrueDamage }) { ToughnessReduction = 30 };
                    scout.TakeDamage(breaking);
                    BaiumCheck(label + " 트리거 격파 뒤 처형0", true, breaking.ToughnessBroken && scout.HpCurr == 19 &&
                        !log.Dealt.Any(h => h.Target == scout && h.DamageContext.IsExecution));
                }
                OdysseyEquipExecution(source);
            }

            yield return OdysseyManual(config, 1);
            Unit ordinary = AliveEnemies().First(), holder = AliveAllies().First();
            OdysseyEquipExecution(holder, 902);
            YvAddTestStatus(ordinary, 99906, "verify_execution_reduction", new OdysseyExecutionReduction());
            ordinary.ModifyHp(4);
            using (var log = new YvRecorder())
            {
                ordinary.TakeDamage(new DamageContext(holder, 1, CodeType.Normal,
                    new() { DamageTag.NormalAttack, DamageTag.SingleTarget, DamageTag.TrueDamage }) { ToughnessReduction = 0 });
                int attempts = log.Dealt.Count(h => h.Target == ordinary && h.DamageContext.IsExecution);
                BaiumCheck("처형 902 非목숨 적 경감25% 재시도 처치 유지", true,
                    ordinary.LivesRemaining == 1 && !ordinary.isActive && attempts == 2);
                RecordMechanic("처형 902 경감 재시도 횟수", "2", attempts.ToString(), attempts == 2);
            }
            OdysseyEquipExecution(holder);

            yield return OdysseyManual(config, 33);
            var shiGrid = GridManager.Instance;
            var enemyCell = AliveEnemies().First().currentCell;
            foreach (Unit old in AliveEnemies()) shiGrid.RetireUnit(old);
            enemyCell.reservedTime = 0;
            shiGrid.PruneUnitLists();
            Unit victim = shiGrid.SpawnUnit(enemyCell.xPos, enemyCell.yPos, true, 11143);
            Unit shi = AliveAllies().FirstOrDefault(u => u.ID == 2);
            if (shi == null)
            {
                var old = AliveAllies().First();
                var allyCell = old.currentCell;
                shiGrid.RetireUnit(old);
                allyCell.reservedTime = 0;
                shiGrid.PruneUnitLists();
                shi = shiGrid.SpawnUnit(allyCell.xPos, allyCell.yPos, false, 2);
            }
            OdysseyEquipExecution(shi, 902);
            shi.ActiveUltimateCode?.StopCode();
            CfNoCrit(shi);
            var slash = (Codes.Normal.ShiGhostSlash)shi.ActiveNormalCode;
            for (int hitIndex = 1; hitIndex <= 2; hitIndex++)
            {
                victim.ModifyHp(1);
                using (var log = new YvRecorder())
                {
                    yield return NordAction(shi, Kind.Special, s => s.EnqueueSpecial(shi,
                        "verify_execution_shi", "처형 검증 멸참",
                        () => slash.CastSpecial(victim, Codes.Normal.ShiGhostSlash.SpecialSource.Trait)));
                    var executions = log.Dealt.Where(h => h.Target == victim && h.DamageContext.IsExecution).ToList();
                    BaiumCheck($"처형 시 특성 멸참 타격{hitIndex} 목숨1 감소·HP 가득·추가피해0", true,
                        victim.LivesRemaining == 3 - hitIndex && victim.HpCurr == victim.HpMax &&
                        executions.Count == 1 && executions[0].DamageContext.LifeLost && executions[0].DamageDealt == 1);
                }
            }
            OdysseyEquipExecution(shi);
        }

        private IEnumerator ScenarioOdysseyTheme(VerifyScenarioRequest config)
        {
            float previousCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            DebugMode.BeginSession();
            _yvFailures.Clear();
            var game = GameManager.Instance;
            bool wasEnabled = game.enabled;
            try
            {
                yield return OdysseyExecutionChecks(config);
                foreach (var particle in new[] { ("오르페우스", "은", "는", "오르페우스는"), ("아그리파", "은", "는", "아그리파는"),
                    ("찬드라", "이", "가", "찬드라가"), ("니콜", "이", "가", "니콜이"), ("니콜", "을", "를", "니콜을"),
                    ("니콜", "과", "와", "니콜과"), ("아그리파", "과", "와", "아그리파와"), ("'니콜'", "을", "를", "'니콜'을") })
                    BaiumCheck("공용 조사 " + particle.Item4, particle.Item4, KoreanParticle.With(particle.Item1,particle.Item2,particle.Item3));
                VerifyEnemyHpGrowth(game.dataManager.FetchEnemyDataList());
                BaiumCheck("오디세이 데이터 7종", 7, game.dataManager.FetchEnemyDataList().enemies.Count(e => e.themeId == 122));
                foreach (var data in game.dataManager.FetchEnemyDataList().enemies.Where(e => e.themeId == 122))
                {
                    bool boss = data.id == 13090;
                    foreach (int level in boss ? new[] { 1, 23, 24, 31, 32, 48, 72 } : new[] { 1, 16, 17, 32, 33, 41, 65 })
                        BaiumCheck($"{data.id} Lv.{level} 목숨 공식", boss ? 3 + Math.Max(0, level - 24) / 8 : 2 + Math.Max(0, level - 17) / 16, data.LivesAt(level));
                    var stats = new UnitStats();
                    stats.Load(data);
                    int expectedHp = data.id switch { 11143 => 284, 11142 => 500, 11144 => 432, 11146 => 667, 11145 => 353, 12071 => 1049, 13090 => 1581, _ => -1 };
                    foreach (int level in new[] { 1, 17, 32, 41, 65, 160, 161, 240 })
                        BaiumCheck($"{data.id} Lv.{level} 목숨당 HP", expectedHp, Mathf.RoundToInt(stats.LeveledBase(StatType.MaxHp, level)));
                    if (!boss)
                    {
                        BaiumCheck($"{data.id} 160 이후 추가 공격", 7f, stats.LeveledBase(StatType.Attack, 161) - stats.LeveledBase(StatType.Attack, 160) - data.GrowthOf(StatType.Attack));
                        BaiumCheck($"{data.id} 160 이후 추가 속도", true, Mathf.Abs(stats.LeveledBase(StatType.Speed, 161) - stats.LeveledBase(StatType.Speed, 160) - data.GrowthOf(StatType.Speed) - .15f) < .001f);
                    }
                }
                foreach (var test in new[] { (8, 24), (9, 23), (17, 21), (24, 21), (25, 25), (33, 26), (41, 24) })
                {
                    yield return PrepareStage(config, test.Item1, false, false, false);
                    BaiumCheck($"{test.Item1}층 테마", test.Item2, game.RoundManager.CurrentThemeId);
                    var snapshot = RunManager.Instance.CaptureDebugSnapshot();
                    RunManager.Instance.RestoreDebugSnapshot(JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(snapshot)));
                    ResolveOdysseyRecruitForVerification();
                    BaiumCheck($"{test.Item1}층 복원 테마", test.Item2, game.RoundManager.CurrentThemeId);
                }
                int[] hp = { 1704, 2000, 2198, 1706, 2334, 2138, 2098 };
                string[] layouts = { "2,1=11143;2,2=11143;2,3=11143", "1,1=11142;1,2=11142",
                    "1,1=11146;2,1=11144", "1,1=11142;2,1=11145", "1,1=11146;1,2=11142",
                    "2,1=11144;2,2=11145;2,3=11143", "1,1=12071" };
                for (int slot = 1; slot <= 7; slot++)
                {
                    yield return PrepareStage(config, 16 + slot, false, false, false);
                    var enemies = AliveEnemies().OrderBy(u => u.currentCell.xPos).ThenBy(u => u.currentCell.yPos).ToList();
                    BaiumCheck($"오디세이 슬롯{slot} 배치", layouts[slot - 1], string.Join(";", enemies.Select(u => $"{u.currentCell.xPos},{u.currentCell.yPos}={u.ID}")));
                    BaiumCheck($"오디세이 슬롯{slot} 묶음 레벨", true, enemies.All(u => u.Level == 17));
                    BaiumCheck($"오디세이 슬롯{slot} 총 체력", hp[slot - 1], enemies.Sum(u => u.HpMax * u.LivesRemaining));
                }

                yield return PrepareStage(config, 57, false, false, false);
                BaiumCheck("두 번째 오디세이 정찰병 목숨4·목숨당 HP 고정", true,
                    AliveEnemies().All(u => u.LivesRemaining == 4 && u.HpMax == 284));
                yield return OdysseyManual(config, 57);
                yield return OdysseyPopupCapture("odyssey_stage57_lives4", "남은 목숨 4",3);
                yield return PrepareStage(config, 64, false, false, false);
                BaiumCheck("64층 스킬라 목숨8·목숨당 HP 고정", true,
                    AliveEnemies().Single() is { LivesRemaining: 8, HpMax: 1581 });
                yield return PrepareStage(config, 97, false, false, false);
                BaiumCheck("97층 일반전 목숨7·묶음 레벨97", true, AliveEnemies().All(u => u.Level == 97 && u.LivesRemaining == 7 && u.HpMax == 284));
                yield return PrepareStage(config, 104, false, false, false);
                BaiumCheck("104층 스킬라 목숨13", 13, AliveEnemies().Single().LivesRemaining);

                yield return OdysseyManual(config, 17);
                Unit scout = AliveEnemies().First();
                Unit source = AliveAllies().First();
                foreach (Unit enemy in AliveEnemies())
                {
                    Toughness.Ensure(enemy);
                    BaiumCheck("오르페우스 미제공 강인도 없음", 0, enemy.ToughnessMax);
                    OdysseyCheckDisplay(enemy, 2);
                }
                yield return OdysseyPopupCapture("odyssey_three_scouts_lives2", "남은 목숨 2",3);
                int deaths = 0, livesEnded = 0;
                int rewardKills = game.BattleKilledEnemyIds.Count;
                int economyKills = game.KillCount, goldBefore = game.inventoryManager.Gold;
                var defeats = new List<CombatDefeatContext>();
                int onKills = 0;
                void Killed(CombatDefeatContext info) { if (info.Grantor == scout) onKills++; }
                void Died(Unit target, Unit attacker) { if (target == scout) deaths++; }
                void Defeated(CombatDefeatContext info) { if (info.Grantor == scout) defeats.Add(info); }
                void LifeEnded(CombatDefeatContext info) { if (info.Grantor == scout && info.DmgCtx?.ResolvedDamage > 0) livesEnded++; }
                Unit.AnyUnitDied += Died;
                Toughness.EnemyDefeated += Defeated;
                Toughness.LifeEnded += LifeEnded;
                source.AddListener<CombatDefeatContext>(UnitEventType.OnKill, Killed);
                try
                {
                    source.ClearUltimateResource();
                    int manaBefore = source.ManaCurr;
                    var originalCell = scout.currentCell;
                    scout.ModifyHp(10);
                    long meterBefore = DamageMeter.Total();
                    DamageContext rebirth = OdysseyLethalHit(scout, source);
                    BaiumCheck("정찰병 부활 실제 피해 집계 누락 없음", (long)rebirth.HpDamage, DamageMeter.Total()-meterBefore);
                    BaiumCheck("부활 직후 현재 목숨 체력 가득·초과피해 절삭", true,
                        rebirth.LifeLost && rebirth.HpDamage == 10 && scout is { isActive: true, LivesRemaining: 1 } && scout.HpCurr == scout.HpMax);
                    BaiumCheck("부활 전투 처치 1회·실사망과 드랍 기록 없음", true,
                        deaths == 0 && livesEnded == 1 && game.BattleKilledEnemyIds.Count == rewardKills &&
                        defeats.Count == 1 && defeats[0].IsLifeLost && !defeats[0].IsToughnessBreak);
                    BaiumCheck("부활 OnKill·처치 마나1회·동일 칸", true, onKills == 1 && source.ManaCurr == Math.Min(source.ManaMax, manaBefore + Unit.ManaPerKill) && scout.currentCell == originalCell);
                    BaiumCheck("부활 경제 처치·골드 미지급", true, game.KillCount == economyKills && game.inventoryManager.Gold == goldBefore);
                    yield return OdysseyPopupCapture("odyssey_scout_rebirth", "부활 · 남은 목숨 1");
                    var followup = new DamageContext(source, 1, CodeType.Effect, new() { DamageTag.TrueDamage }) { IsDamageOverTime = true };
                    scout.TakeDamage(followup);
                    BaiumCheck("이후 지속피해는 새 목숨에서 처리", scout.HpMax - 1, scout.HpCurr);
                    OdysseyCheckDisplay(scout, 1);
                    OdysseyLethalHit(scout, source);
                    BaiumCheck("최종 사망은 처치·실사망·드랍 기록 각 1회", true,
                        deaths == 1 && livesEnded == 2 && game.BattleKilledEnemyIds.Count == rewardKills + 1 &&
                        defeats.Count == 2 && !defeats[1].IsLifeLost && !scout.isActive);
                    BaiumCheck("최종 사망 OnKill 누적2회", 2, onKills);
                    BaiumCheck("최종 사망 경제 처치·골드 1회", true, game.KillCount == economyKills + 1 && game.inventoryManager.Gold == goldBefore + CombatKillEconomy.GoldForStage(17));
                }
                finally
                {
                    Unit.AnyUnitDied -= Died;
                    Toughness.EnemyDefeated -= Defeated;
                    Toughness.LifeEnded -= LifeEnded;
                    source.RemoveListener<CombatDefeatContext>(UnitEventType.OnKill, Killed);
                }

                Unit provider;

                yield return OdysseyManual(config, 17);
                provider = OdysseyProvider();
                var toughnessScouts = AliveEnemies();
                OdysseyLethalHit(toughnessScouts[0], provider, 10);
                BaiumCheck("부활 시 양수 강인도 잔량20 유지", 20, toughnessScouts[0].ToughnessCurr);
                int combinedDefeats = 0, combinedBreaks = 0;
                void CombinedDefeat(CombatDefeatContext c) { if (c.Grantor == toughnessScouts[1]) combinedDefeats++; }
                void CombinedBreak(CombatDefeatContext c) { if (c.Grantor == toughnessScouts[1]) combinedBreaks++; }
                Toughness.EnemyDefeated += CombinedDefeat;
                Toughness.Broken += CombinedBreak;
                try
                {
                    var combined = OdysseyLethalHit(toughnessScouts[1], provider, 30);
                    BaiumCheck("동시 부활 격파 처치1회·격파전용1회·강인도 복구", true, combined.LifeLost && combined.ToughnessBroken && combinedDefeats == 1 && combinedBreaks == 1 && toughnessScouts[1].ToughnessCurr == 30);
                }
                finally { Toughness.EnemyDefeated -= CombinedDefeat; Toughness.Broken -= CombinedBreak; }

                yield return OdysseyManual(config, 19);
                Unit hippo = AliveEnemies().Single(u => u.ID == 11146);
                provider = OdysseyProvider();
                float Armor() => CfModifier(hippo, OdysseyEnemyTrait.LivesKey, e => e.ReceivingDamageModifier(hippo, null));
                BaiumCheck("물결 갑피 초기15%", .85f, Armor());
                OdysseyBreak(hippo, provider);
                BaiumCheck("물결 갑피 격파 해제", 1f, Armor());
                yield return NordAction(hippo, Kind.Normal, scheduler => scheduler.AdvanceAction(hippo, 1));
                BaiumCheck("물결 갑피 회복 복구", .85f, Armor());

                foreach (var test in new[] { (20, 11145, .85f), (23, 12071, 1.1f) })
                {
                    yield return OdysseyManual(config, test.Item1);
                    Unit actor = AliveEnemies().Single(u => u.ID == test.Item2);
                    provider = OdysseyProvider();
                    foreach (Unit ally in AliveAllies()) YvBoostEnemy(ally);
                    var normal = (RestoredEnemyNormal)actor.ActiveNormalCode;
                    Coroutine chargeCapture = StartCoroutine(OdysseyPopupCapture($"odyssey_enemy_{actor.ID}_charged_ready",
                        actor.ID == 11145 ? "노래 준비 · 다음 차례 광역" : "압살 준비 · 다음 차례 광역"));
                    yield return NordAction(actor, Kind.Ultimate, _ => actor.FillUltimateResource());
                    yield return chargeCapture;
                    var chargeView = Effects.Vfx.CardMotion.ViewOf(actor);
                    var ring = typeof(Entities.View.UnitCardView).GetField("_ultOutline", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(chargeView) as UnityEngine.UI.Image;
                    BaiumCheck($"{actor.ID} 충전 경고 링", true, ring != null && ring.color == Managers.UI.Theme.StatusIcons.ChargeWarning);
                    BaiumCheck($"{actor.ID} 충전 준비·마나 보존", true, normal.Charged && actor.ManaCurr == actor.ManaMax && !actor.CanCastUltimateCode());

                    actor.ControlStarts(new ControlContext(provider, 1));
                    BaiumCheck($"{actor.ID} 제어로 격파 대체 금지", true, normal.Charged);
                    actor.ControlEnds();
                    OdysseyBreak(actor, provider);
                    BaiumCheck($"{actor.ID} 준비 중 격파 취소·마나50%", true, !normal.Charged && actor.ManaCurr == actor.ManaMax / 2);
                    yield return OdysseyPopupCapture($"odyssey_enemy_{actor.ID}_break_charge_cancelled", actor.ID == 11145 ? "노래 중단" : "압살 중단");
                    yield return NordAction(actor, Kind.Ultimate, _ => actor.FillUltimateResource());
                    var hits = new List<DamageResolvedContext>();
                    void Damage(DamageResolvedContext hit) { if (hit.Attacker == actor) hits.Add(hit); }
                    Unit.AnyDamageDealt += Damage;
                    try { yield return NordAction(actor, Kind.Normal, scheduler => scheduler.AdvanceAction(actor, 1)); }
                    finally { Unit.AnyDamageDealt -= Damage; }
                    BaiumCheck($"{actor.ID} 격파 없는 전체 방출", true, hits.Count == AliveAllies().Count && hits.All(h => h.DamageContext.HasTag(DamageTag.AllTarget)) && !normal.Charged);
                    BaiumCheck($"{actor.ID} 방출 위력", true, hits.All(h => h.DamageContext.Damage == Mathf.RoundToInt(actor.StatValue(StatType.Attack) * test.Item3)));
                    yield return NordAction(actor, Kind.Ultimate, _ => actor.FillUltimateResource());
                    var cancelled = OdysseyLethalHit(actor, provider);
                    BaiumCheck($"{actor.ID} 준비 중 목숨만 끊어도 방출 취소", true,
                        cancelled.LifeLost && !cancelled.ToughnessBroken && !normal.Charged && actor.ManaCurr == actor.ManaMax / 2);
                    yield return OdysseyPopupCapture($"odyssey_enemy_{actor.ID}_rebirth_charge_cancelled", "부활 · 남은 목숨 1");
                }

                // 격파 없는 목숨 구간 6→4→2를 독립 촬영한다. 아래 기존 격파·동시 판정 검사도 유지한다.
                yield return OdysseyManual(config, 24);
                Unit cleanScylla = AliveEnemies().Single();
                Unit cleanSource = AliveAllies().First();
                var cleanHeads = cleanScylla.ActivePassiveCodes.OfType<OdysseyEnemyTrait>().Single();
                yield return OdysseyPopupCapture("odyssey_scylla_lives3_heads6", "남은 머리 6");
                OdysseyLethalHit(cleanScylla, cleanSource);
                BaiumCheck("격파 없이 첫 부활 머리4·목숨2", true, cleanHeads.Heads == 4 && cleanScylla.LivesRemaining == 2);
                yield return OdysseyPopupCapture("odyssey_scylla_lives2_heads4", "머리가 떨어졌다 · 6→4");
                OdysseyLethalHit(cleanScylla, cleanSource);
                BaiumCheck("격파 없이 두 번째 부활 머리2·마지막 목숨", true, cleanHeads.Heads == 2 && cleanScylla.LivesRemaining == 1);
                yield return OdysseyPopupCapture("odyssey_scylla_last_life_heads2", "머리가 떨어졌다 · 4→2");

                yield return OdysseyManual(config, 24);
                Unit scylla = AliveEnemies().Single();
                provider = OdysseyProvider();
                foreach (Unit ally in AliveAllies()) YvBoostEnemy(ally);
                var heads = scylla.ActivePassiveCodes.OfType<OdysseyEnemyTrait>().Single();
                BaiumCheck("스킬라 단독 전열y2", "13090/1/2", $"{scylla.ID}/{scylla.currentCell.xPos}/{scylla.currentCell.yPos}");
                BaiumCheck("스킬라 초기 머리6", 6, heads.Heads);
                yield return OdysseyWaitNotice("남은 머리 6");
                OdysseyCheckDisplay(scylla, heads.Heads);
                yield return OdysseyPopupCapture("odyssey_scylla_heads_6", "남은 머리 6");
                int count = 0;
                bool quarterPower = true;
                void Bite(DamageResolvedContext hit) { if (hit.Attacker == scylla) { count++; quarterPower &= hit.DamageContext.Damage == Mathf.RoundToInt(scylla.StatValue(StatType.Attack) * .25f); } }
                Unit.AnyDamageDealt += Bite;
                try { yield return NordAction(scylla, Kind.Normal, scheduler => scheduler.AdvanceAction(scylla, 1)); }
                finally { Unit.AnyDamageDealt -= Bite; }
                BaiumCheck("스킬라 일반6타", 6, count);
                BaiumCheck("스킬라 각 머리 공격력25%", true, quarterPower);
                OdysseyBreak(scylla, provider);
                BaiumCheck("스킬라 격파 머리-1", 5, heads.Heads);
                BaiumCheck("수동 행동 종료 뒤 촬영 서열은 비어 있음", 0, game.ActionScheduler.ForecastOrderCached(6).Count);
                yield return OdysseyWaitNotice("머리가 떨어졌다 · 6→5");
                OdysseyCheckDisplay(scylla, heads.Heads);
                yield return OdysseyPopupCapture("odyssey_scylla_heads_5_after_break", "머리가 떨어졌다 · 6→5");
                BaiumCheck("스킬라 격파 머리 감소 알림 한 줄", false,
                    FeedbackNames().Any(n => n.StartsWith("남은 머리 5") || n.StartsWith("강인도 격파")));
                var defeatList = new List<CombatDefeatContext>();
                void ScyllaDefeated(CombatDefeatContext info) { if (info.Grantor == scylla) defeatList.Add(info); }
                Toughness.EnemyDefeated += ScyllaDefeated;
                try
                {
                    OdysseyLethalHit(scylla, provider);
                    BaiumCheck("스킬라 부활 머리 −2·이미 격파된 강인도 회복", true,
                        heads.Heads == 3 && scylla.LivesRemaining == 2 && scylla.ToughnessCurr == 150);
                    yield return OdysseyPopupCapture("odyssey_scylla_heads_3_after_rebirth", "머리가 떨어졌다 · 5→3");
                    // 직전 5→3 촬영의 줄·피해 숫자가 끝난 뒤 다음 실제 타격을 촬영한다.
                    yield return WaitFeedbackTime(1.5f);
                    var simultaneous = OdysseyLethalHit(scylla, provider, 150);
                    BaiumCheck("부활과 격파가 동시에 발생해도 전투 처치는 한 번", true,
                        simultaneous.ToughnessBroken && defeatList.Count == 2 && defeatList[1].IsLifeLost && defeatList[1].IsToughnessBreak);
                    BaiumCheck("마지막 목숨 머리 최소 1", 1, heads.Heads);
                    yield return OdysseyPopupCapture("odyssey_scylla_heads_1_last_life", "머리가 떨어졌다 · 3→1");
                }
                finally { Toughness.EnemyDefeated -= ScyllaDefeated; }
                OdysseyCheckDisplay(scylla, 1);
                count = 0; Unit.AnyDamageDealt += Bite;
                try { yield return NordAction(scylla, Kind.Normal, scheduler => scheduler.AdvanceAction(scylla, 1)); }
                finally { Unit.AnyDamageDealt -= Bite; }
                BaiumCheck("스킬라 최소 머리 일반1타", 1, count);
                yield return OdysseyRecruitChecks(config);
                yield return OdysseyLiveOrderCapture(config);
            }
            finally { game.enabled = wasEnabled; Time.captureDeltaTime = previousCaptureDelta; }
            OsFinish(wasEnabled);
        }

        // 실제 사건 본문/후보와 대기석 카드가 렌더 가능한 상태일 때만 촬영한다.
        private IEnumerator OdysseyLiveOrderCapture(VerifyScenarioRequest config)
        {
            var game = GameManager.Instance;
            game.enabled = true;
            yield return PrepareStage(config, 23, false, false, false);
            ResolveOdysseyRecruitForVerification();
            int started = 0, finished = 0;
            void Started(Unit unit, Kind kind, string label) { started++; }
            void Finished(Unit unit, Kind kind) { finished++; }
            ActionScheduler.AnyActionStarted += Started;
            ActionScheduler.AnyActionFinished += Finished;
            try
            {
                game.StartRound();
                float deadline = Time.realtimeSinceStartup + 20f;
                while (started == 0 && game.gameState == GameState.RoundInProgress && Time.realtimeSinceStartup < deadline)
                    yield return null;
                for (int frame = 0; frame < 18 && game.gameState == GameState.RoundInProgress; frame++)
                {
                    yield return WaitFeedbackTime(.12f);
                    yield return EndOfFrame;
                    Capture("odyssey_order_live_" + frame.ToString("D2"));
                    RecordMechanic("실전 서열 프레임 " + frame, "자동 전투·서열 존재",
                        $"started={started}, finished={finished}, forecast={game.ActionScheduler.ForecastOrderCached(7).Count}, acting={game.ActionScheduler.ActingUnit?.UnitName}",
                        game.enabled && game.ActionScheduler.ForecastOrderCached(7).Count > 0);
                }
                BaiumCheck("실전 자동 행동 시작", true, started > 0);
                BaiumCheck("실전 자동 행동 완료", true, finished > 0);
            }
            finally
            {
                ActionScheduler.AnyActionStarted -= Started;
                ActionScheduler.AnyActionFinished -= Finished;
            }
            FreezeBattleForManualCapture();
        }

        private static bool OdysseyUiTextVisible(TMPro.TextMeshProUGUI text)
        {
            if (text == null || !text.isActiveAndEnabled || text.color.a <= .1f ||
                text.canvasRenderer.GetAlpha() <= .1f) return false;
            float alpha = 1f;
            foreach (var group in text.GetComponentsInParent<CanvasGroup>()) alpha *= group.alpha;
            return alpha > .1f && text.maxVisibleCharacters > 0;
        }

        private static TMPro.TextMeshProUGUI OdysseyEventBody()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var screen = typeof(UIManager).GetField("_event", flags)?.GetValue(GameManager.Instance.uiManager);
            return screen?.GetType().GetField("_body", flags)?.GetValue(screen) as TMPro.TextMeshProUGUI;
        }

        private IEnumerator OdysseyUiCapture(string tag, Func<bool> visible)
        {
            yield return new WaitForSecondsRealtime(.5f);
            float deadline = Time.realtimeSinceStartup + 10f;
            bool shown;
            do { yield return null; shown = visible(); }
            while (!shown && Time.realtimeSinceStartup < deadline);
            BaiumCheck($"{tag} 실제 UI 노출(최대10초)", true, shown);
            if (tag.EndsWith("_full_roster"))
                RecordMechanic(tag + " 촬영 모드", "요청한 실제 표시 모드",
                    VisualModeState.Current.ToString(), VisualModeState.Current == ResolveVisualMode(null));
            yield return CaptureStill(tag + (shown ? "" : "_ui_not_visible"));
            if (tag is "join_picked_field_to_bench" or "join_picked_bench_to_field_row4")
            {
                // 합성 PNG의 발광 alpha를 배경과 짝지어 실측하기 위한 검증 전용 원본.
                var ring=GameObject.Find("PickedSourceRing")?.GetComponent<SpriteRenderer>();
                if(ring!=null && ring.enabled)
                {
                    string directory=System.IO.Path.Combine(_request.captureDirectory,"inspection");
                    System.IO.Directory.CreateDirectory(directory);
                    try
                    {
                        foreach(bool enabled in new[]{true,false})
                        {
                            ring.enabled=enabled;
                            yield return EndOfFrame;
                            var pixels=ScreenCapture.CaptureScreenshotAsTexture();
                            try { System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,tag+(enabled?"_ring.png":"_background.png")),pixels.EncodeToPNG()); }
                            finally { Destroy(pixels); }
                        }
                        RecordMechanic(tag+" 원래 자리 링", "PNG 배경 대조·정렬 확인",
                            $"bounds={ring.bounds},layer={ring.sortingLayerName},order={ring.sortingOrder},rendererAlpha={ring.color.a}",true);
                    }
                    finally { ring.enabled=true; }
                }
            }
            // CaptureStill의 렌더 대기 중 사라진 UI도 성공으로 기록하지 않는다.
            BaiumCheck($"{tag} 촬영 직후 UI 유지", true, visible());
        }

        private static bool OdysseyBodyContains(string message)
        {
            var body = OdysseyEventBody();
            return OdysseyUiTextVisible(body) && body.text.Contains(message);
        }

        private static string OdysseyField(RunSaveData save) => string.Join(";", save.heroUnits
            .Where(u => !u.isBench).Select(u => $"{u.unitId}/{u.xPos}/{u.yPos}").OrderBy(s => s));

        private void OdysseyJoinState(string step, string field, int benchCount, int orpheusCount, bool recorded)
        {
            var save = RunManager.Instance.CaptureDebugSnapshot();
            BaiumCheck($"{step} 대기석 인원", benchCount, save.heroUnits.Count(u => u.isBench));
            BaiumCheck($"{step} 필드 편성 불변", field, OdysseyField(save));
            BaiumCheck($"{step} 오르페우스 수", orpheusCount, save.heroUnits.Count(u => u.unitId == 25));
            BaiumCheck($"{step} 모든 동료 중복 없음", true, save.heroUnits.GroupBy(u => u.unitId).All(g => g.Count() == 1));
            BaiumCheck($"{step} 런당1회 기록 수", recorded ? 1 : 0,
                save.triggeredEventIds?.Count(id => id == GameManager.OdysseyRecruitEventId) ?? 0);
        }

        private static bool OdysseyBenchCardVisible()
        {
            Unit unit = GridManager.Instance.heroList.FirstOrDefault(u => u != null && u.isActive && u.ID == 25 && u.IsBench);
            var view = unit == null ? null : Effects.Vfx.CardMotion.ViewOf(unit);
            if (view == null || !view.isActiveAndEnabled || !Cell.PlacementModeActive) return false;
            var portrait = typeof(Entities.View.UnitCardView).GetField("_portrait", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(view) as SpriteRenderer;
            if (portrait == null || !portrait.enabled || !portrait.gameObject.activeInHierarchy || portrait.color.a <= .1f || portrait.sprite == null) return false;
            var camera = Camera.main;
            if (camera == null) return false;
            var point = camera.WorldToViewportPoint(portrait.bounds.center);
            return point.z > 0 && point.x > 0 && point.x < 1 && point.y > 0 && point.y < 1 &&
                FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Any(t => OdysseyUiTextVisible(t) && t.text.Contains("ESC 완료"));
        }

        private IEnumerator ScenarioOdysseyJoinUi(VerifyScenarioRequest config)
        {
            DebugMode.BeginSession();
            _yvFailures.Clear();
            var intro = DataManager.LoadThemeIntroDataList().themeIntros.Single(t => t.themeId == 21);
            YvCheck("테마별 영입 일반화 후 오디세이 데이터", "25 / odyssey_orpheus_join",
                intro.recruitUnitId + " / " + GameManager.ThemeRecruitEventId(21),
                intro.recruitUnitId == 25 && GameManager.ThemeRecruitEventId(21) == GameManager.OdysseyRecruitEventId);
            var game = GameManager.Instance;
            var run = RunManager.Instance;
            bool wasEnabled = game.enabled;
            try
            {
                yield return PrepareStage(config, 16, false, false, false);
                var baseline = run.CaptureDebugSnapshot();
                foreach (string mode in new[] { "empty", "already_field", "dismiss", "decline" })
                {
                    var save = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(baseline));
                    save.currentStage = 17;
                    save.currentThemeId = 21;
                    save.triggeredEventIds.RemoveAll(id => id == GameManager.OdysseyRecruitEventId || id == GameManager.ThemeStoryEventId(21));
                    save.pendingThemeStoryId = 0;
                    save.heroUnits.RemoveAll(u => u.isBench || u.unitId == 25);
                    if (mode == "already_field")
                    {
                        var old = save.heroUnits[0];
                        save.heroUnits[0] = new UnitSaveData { unitId = 25, xPos = old.xPos, yPos = old.yPos, currentHP = 1000 };
                    }
                    bool full = mode is "dismiss" or "decline";
                    if (full)
                    {
                        var ids = save.heroUnits.Select(u => u.unitId).ToHashSet();
                        foreach (int id in game.unitDataList.units.Select(u => u.id).Where(id => id != 25 && !ids.Contains(id)).Distinct().Take(5))
                            save.heroUnits.Add(new UnitSaveData { unitId = id, isBench = true, currentHP = 1000 });
                    }
                    string field = OdysseyField(save);
                    run.RestoreDebugSnapshot(save);
                    StorySeekRecruit(game);
                    if (full)
                    {
                        yield return OdysseyUiCapture($"join_{mode}_full_roster", () => OdysseyBodyContains("떠나보낼 대기 동료"));
                        OdysseyJoinState(mode + " 선택 전", field, 5, 0, false);
                        var names = FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                            .Where(t => t.name == "Name" && t.transform.parent.name.StartsWith("Leave") && OdysseyUiTextVisible(t))
                            .Select(t => t.text).OrderBy(n => n).ToArray();
                        string expected = string.Join(";", GridManager.Instance.heroList.Where(u => u != null && u.isActive && u.IsBench)
                            .Select(u => u.UnitName).OrderBy(n => n));
                        BaiumCheck(mode + " 화면 후보는 대기 동료5명만", expected, string.Join(";", names));
                        BaiumCheck(mode + " 화면 후보 수", 5, names.Length);
                        if (mode == "dismiss")
                            game.DismissUnitForRecruit(GridManager.Instance.heroList.First(u => u != null && u.isActive && u.IsBench).ID);
                        else game.CancelRecruitForRoster();
                    }
                    if (mode is "empty" or "dismiss")
                    {
                        yield return OdysseyUiCapture($"join_{mode}_notice", () => game.ThemeStory?.BannerVisible == true);
                        BaiumCheck(mode + " portrait banner", true, GameObject.Find("RecruitPortrait")?.GetComponent<UnityEngine.UI.Image>()?.sprite != null);
                    }
                    else yield return CaptureStill($"join_{mode}_story_variant");
                    int bench = mode == "empty" ? 1 : full ? 5 : 0;
                    int orpheus = mode == "decline" ? 0 : 1;
                    OdysseyJoinState(mode + " 알림", field, bench, orpheus, true);
                    ResolveOdysseyRecruitForVerification();
                    yield return WaitForState(GameState.Preparation, 10f);
                    game.OpenDeckSetupFromPreparation();
                    if (mode is "empty" or "dismiss")
                        yield return OdysseyUiCapture($"join_{mode}_bench_orpheus", OdysseyBenchCardVisible);
                    else if (mode == "decline")
                        yield return OdysseyUiCapture("join_decline_no_recruit_bench", () => Cell.PlacementModeActive &&
                            FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                                .Any(t => OdysseyUiTextVisible(t) && t.text.Contains("ESC 완료")));
                    var benchNames = FindObjectsByType<TMPro.TextMeshPro>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                        .Where(t => t.name == "Name" && t.enabled && t.GetComponentInParent<Entities.View.UnitCardView>()?.BoundUnit?.IsBench == true).ToArray();
                    if (mode is "empty" or "dismiss" or "decline")
                    {
                        BaiumCheck(mode + " 대기석 상시 이름 수", bench, benchNames.Length);
                        BaiumCheck(mode + " 이름에서 NEW 분리", false, benchNames.Any(t => t.text.Contains("NEW")));
                        BaiumCheck(mode + " 대기석 원소 아이콘 수", bench, benchNames.Count(t =>
                            t.GetComponentInParent<Entities.View.UnitCardView>().transform.GetComponentsInChildren<UnityEngine.UI.Image>()
                                .Any(i => i.name == "Mark" && i.isActiveAndEnabled && i.sprite != null)));
                        var strip = GridManager.Instance.transform.Find("BenchStrip")?.GetComponent<SpriteRenderer>();
                        BaiumCheck(mode + " 대기석 독립 판 활성", true, strip != null && strip.enabled);
                        if (mode == "empty")
                            BaiumCheck("빈 대기석 필드용 원형 표식 없음", true, FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                                .Where(i => i.name.StartsWith("FormationMark")).All(i => !i.enabled || i.transform.position.y > strip.bounds.max.y));
                        BaiumCheck(mode + " 신규 합류 표식", mode != "decline", FindObjectsByType<TMPro.TextMeshPro>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Any(t => t.name == "BenchNew" && t.enabled && t.text == "NEW"));
                    }
                    if (mode == "empty")
                    {
                        var picked = GridManager.Instance.heroList.First(u => u != null && u.isActive && u.IsOnField);
                        var drag = DragAndDropManager.Instance;
                        Vector2 pointer = Camera.main.WorldToScreenPoint(picked.currentCell.transform.position);
                        drag.StartDrag(picked.currentCell, pointer);
                        var destination = FindObjectsByType<Cell>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                            .First(c => c.xPos == -1 && c.yPos == 4 && !c.isOccupied);
                        drag.UpdateDragPointer(Camera.main.WorldToScreenPoint(destination.transform.position));
                        yield return OdysseyUiCapture("join_selected_placement", () =>
                        {
                            drag.UpdateDragPointer(Camera.main.WorldToScreenPoint(destination.transform.position));
                            return drag.IsDragging() && Cell.PlacementModeActive;
                        });
                        var dropFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                        var stageFigure = Effects.Vfx.CardMotion.ViewOf(picked)?.StageProxy;
                        if (stageFigure?.Frames != null)
                        {
                            var ghost = GameObject.Find("DragPreview").GetComponentInChildren<Entities.View.StageFigure>()?.Frames?.Renderer;
                            BaiumCheck("Stage 집은 유닛과 SD 잔상 스프라이트 일치", stageFigure.Frames.Renderer.sprite.name, ghost?.sprite?.name ?? "없음");
                        }
                        bool hovered = (bool)typeof(Cell).GetField("_dropTargetHovered",dropFlags).GetValue(destination);
                        bool valid = (bool)typeof(Cell).GetField("_dropTargetValid",dropFlags).GetValue(destination);
                        BaiumCheck("집은 유닛 실제 목적지 강조 활성", true, hovered && valid && (destination.DropTargetFeedbackVisible ||
                            destination.transform.Find("StagePreparationSlot")?.GetComponent<SpriteRenderer>()?.enabled == true));
                        drag.CancelDrag();
                        var originalCell = picked.currentCell;
                        var emptyBench = FindObjectsByType<Cell>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                            .First(c => GridManager.Instance.IsBenchCell(c) && !c.isOccupied);
                        drag.StartDrag(picked.currentCell, Camera.main.WorldToScreenPoint(picked.currentCell.transform.position));
                        yield return OdysseyUiCapture("join_picked_field_to_bench", () => {
                            drag.UpdateDragPointer(Camera.main.WorldToScreenPoint(emptyBench.transform.position)); return drag.IsDragging(); });
                        drag.EndDrag(Camera.main.WorldToScreenPoint(emptyBench.transform.position));
                        var benchUnit=GridManager.Instance.heroList.First(u=>u!=null && u.isActive && u.IsBench && u.ID == 25);
                        drag.StartDrag(benchUnit.currentCell,Camera.main.WorldToScreenPoint(benchUnit.currentCell.transform.position));
                        yield return OdysseyUiCapture("join_picked_bench_to_field_row4", () => {
                            drag.UpdateDragPointer(Camera.main.WorldToScreenPoint(destination.transform.position)); return drag.IsDragging(); });
                        drag.CancelDrag();
                        GridManager.Instance.RelocateUnit(picked, originalCell);
                    }
                    OdysseyJoinState(mode + " 준비", field, bench, orpheus, true);
                    var after = run.CaptureDebugSnapshot();
                    run.RestoreDebugSnapshot(JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(after)));
                    yield return null;
                    BaiumCheck(mode + " 복원 후 재발생 없음", GameState.Preparation, game.gameState);
                    OdysseyJoinState(mode + " 복원", field, bench, orpheus, true);
                }
            }
            finally { game.enabled = wasEnabled; }
            OsFinish(wasEnabled);
        }

        private IEnumerator OdysseyRecruitChecks(VerifyScenarioRequest config)
        {
            var game = GameManager.Instance;
            var run = RunManager.Instance;
            yield return PrepareStage(config, 16, false, false, false);
            var baseline = run.CaptureDebugSnapshot();
            foreach (string mode in new[] { "empty", "already", "already_field", "full", "dismiss" })
            {
                var save = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(baseline));
                save.currentStage = 17;
                save.currentThemeId = 21;
                save.triggeredEventIds.Remove(GameManager.OdysseyRecruitEventId);
                save.triggeredEventIds.Remove(GameManager.ThemeStoryEventId(21));
                save.pendingThemeStoryId = 0;
                if (mode == "empty") save.triggeredEventIds = null; // 구버전 필드 누락 복원
                save.heroUnits.RemoveAll(u => u.isBench || u.unitId == 25);
                if (mode == "already") save.heroUnits.Add(new UnitSaveData { unitId = 25, isBench = true, currentHP = 1000 });
                if (mode == "already_field")
                {
                    var cell = save.heroUnits.First();
                    save.heroUnits[0] = new UnitSaveData { unitId = 25, xPos = cell.xPos, yPos = cell.yPos, currentHP = 1000 };
                }
                if (mode is "full" or "dismiss")
                {
                    var ids = save.heroUnits.Select(u => u.unitId).ToHashSet();
                    foreach (int id in game.unitDataList.units.Select(u => u.id).Where(id => id != 25 && !ids.Contains(id)).Take(5))
                        save.heroUnits.Add(new UnitSaveData { unitId = id, isBench = true, currentHP = 1000 });
                }
                string field = string.Join(";", save.heroUnits.Where(u => !u.isBench).Select(u => $"{u.unitId}/{u.xPos}/{u.yPos}"));
                run.RestoreDebugSnapshot(save);
                StorySeekRecruit(game);
                yield return null;
                if (mode is "full" or "dismiss")
                {
                    var pending = typeof(GameManager).GetField("pendingRecruitChoice", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(game);
                    BaiumCheck("대기석 만원 자리 선택 화면", true, pending != null);
                    if (mode == "dismiss")
                        game.DismissUnitForRecruit(GridManager.Instance.heroList.First(u => u != null && u.isActive && GridManager.Instance.IsBenchCell(u.currentCell)).ID);
                    else game.CancelRecruitForRoster();
                }
                ResolveOdysseyRecruitForVerification();
                var after = run.CaptureDebugSnapshot();
                RecordMechanic("합류 " + mode + " 종료 상태 진단", "완료된 스토리",
                    $"pending={after.pendingThemeStoryId};events={string.Join(",",after.triggeredEventIds)};state={game.gameState}",
                    after.pendingThemeStoryId==0 && after.triggeredEventIds.Contains(GameManager.ThemeStoryEventId(21)));
                BaiumCheck($"합류 {mode} 필드 보존", field, string.Join(";", after.heroUnits.Where(u => !u.isBench).Select(u => $"{u.unitId}/{u.xPos}/{u.yPos}")));
                BaiumCheck($"합류 {mode} 대기석 오르페우스 수", mode is "full" or "already_field" ? 0 : 1, after.heroUnits.Count(u => u.unitId == 25 && u.isBench));
                BaiumCheck($"합류 {mode} 런당1회 저장", true, after.triggeredEventIds.Contains(GameManager.OdysseyRecruitEventId));
                if (mode == "empty")
                    yield return CaptureStill("odyssey_orpheus_recruited_bench_preparation");
                run.RestoreDebugSnapshot(JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(after)));
                BaiumCheck($"합류 {mode} 복원 후 재발생 없음", GameState.Preparation, game.gameState);
            }
        }
    }
}
#endif
