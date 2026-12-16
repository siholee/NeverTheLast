#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Core;
using Entities.View;
using Entities;
using UnityEngine.EventSystems;
using Managers.Stage;
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        // S1과 같은 20입력. 발밑 HUD 간격과 3인 이하 후열 배치의 독립 수치 기대값이다.
        private IEnumerator ScenarioS7Layout()
        {
            // v10의 단일 열 공식 기대값. 준비 7표본은 r4 원래 픽셀을 그대로 보존한다.
            double[,] reference =
            {
                {-1.000000000,0.000000000,0.000000000,1.000000000,360.000000000,600.000000000,685.000000000,0.500000000,0.950000000},
                {1.000000000,1.000000000,0.000000000,1.000000000,540.000000000,1500.000000000,685.000000000,0.500000000,0.950000000},
                {-1.000000000,0.000000000,0.000000000,2.000000000,300.000000000,660.000000000,588.666666667,0.333333333,0.913333333},
                {-1.000000000,0.000000000,1.000000000,2.000000000,500.000000000,460.000000000,797.333333333,0.666666667,0.986666667},
                {1.000000000,1.000000000,0.000000000,2.000000000,480.000000000,1440.000000000,588.666666667,0.333333333,0.913333333},
                {1.000000000,1.000000000,1.000000000,2.000000000,680.000000000,1640.000000000,797.333333333,0.666666667,0.986666667},
                {-1.000000000,1.000000000,0.000000000,3.000000000,366.666666667,593.333333333,481.666666667,0.166666667,0.876666667},
                {-1.000000000,1.000000000,1.000000000,3.000000000,540.000000000,420.000000000,685.000000000,0.500000000,0.950000000},
                {-1.000000000,1.000000000,2.000000000,3.000000000,713.333333333,246.666666667,888.333333333,0.833333333,1.023333333},
                {1.000000000,0.000000000,0.000000000,4.000000000,100.000000000,1060.000000000,380.000000000,0.000000000,0.840000000},
                {1.000000000,0.000000000,1.000000000,4.000000000,273.333333333,1233.333333333,583.333333333,0.333333333,0.913333333},
                {1.000000000,0.000000000,2.000000000,4.000000000,446.666666667,1406.666666667,786.666666667,0.666666667,0.986666667},
                {1.000000000,0.000000000,3.000000000,4.000000000,620.000000000,1580.000000000,990.000000000,1.000000000,1.060000000},
                {-1,0,0,0,100,860,380,0,0.84},
                {-1,0,1,0,273.333333333,686.666666667,583.333333333,0.3333333333333333,0.913333333},
                {-1,0,2,0,446.666666667,513.333333333,786.666666667,0.6666666666666666,0.986666667},
                {-1,0,3,0,620,340,990,1,1.06},
                {1,1,0,0,280,1240,380,0,0.84},
                {1,1,2,0,626.666666667,1586.666666667,786.666666667,0.6666666666666666,0.986666667},
                {1,1,3,0,800,1760,990,1,1.06}
            };
            for (int i = 0; i < reference.GetLength(0); i++)
            {
                int side=(int)reference[i,0], column=(int)reference[i,1], index=(int)reference[i,2], count=(int)reference[i,3];
                StageLayout.Slot slot = count == 0 ? StageLayout.ForBattle(side,column,index,4,0)
                    : StageLayout.ForBattle(side,column,index,count,0);
                float distance=count==0?StageLayout.BattleDistance(column,slot.Depth01,4,0):StageLayout.BattleDistance(column,slot.Depth01,count,0);
                double error=Math.Max(Math.Abs(distance-reference[i,4]),
                    Math.Max(Math.Abs(slot.Pixel.x-reference[i,5]),Math.Abs(slot.Pixel.y-reference[i,6])));
                RecordMechanic("s7_reference_"+i,"시안 d/x/y ±0.5px·t/배율 ±0.000001",
                    FormattableString.Invariant($"input={side},{column},{index},{count}; d={distance:F9}; x={slot.Pixel.x:F9}; y={slot.Pixel.y:F9}; t={slot.Depth01:F9}; scale={slot.Scale:F9}; error={error:F9}"),
                    error<=.5 && Math.Abs(slot.Depth01-reference[i,7])<=.000001 && Math.Abs(slot.Scale-reference[i,8])<=.000001);
            }
            yield return CaptureStill("s7_layout");
        }

        // S6의 사건 비교는 그대로 둔다. 가림은 이전 수동 시전의 정렬 부스트가 없는 새 5:5에서 잰다.
        private IEnumerator ScenarioS7Battle(VerifyScenarioRequest config)
        {
            if (VisualModeState.Current != VisualMode.Stage) { FailCurrent("S7 무대 렌더 전용 검사다."); yield break; }
            yield return PrepareStage(config,6,false,false,false);
            ConfigureStageHudEnemies(config);
            var game=GameManager.Instance; bool prior=game.enabled; game.enabled=false;
            try
            {
                game.StartRound();
                yield return WaitForState(BaseEnums.GameState.RoundInProgress,5f);
                RecordMechanic("s7_five_lineup","실제 RoundInProgress·새 5:5 기본 자세",
                    string.Join("/",AliveAllies().Concat(AliveEnemies()).Select(u=>$"{u.ID}:{u.UnitName}({u.currentCell.xPos},{u.currentCell.yPos})")),
                    game.gameState==BaseEnums.GameState.RoundInProgress && AliveAllies().Count==5 && AliveEnemies().Count==5);
                GridManager.Instance.RefreshFieldLayout();
                game.uiManager?.UpdateGameStatusWithEnemyCount(BaseEnums.GameState.RoundInProgress,0,AliveEnemies().Count);
                yield return WaitUnscaled(.5f);
                RecordStageLayoutChecks("s7_five_party");
                RecordS7StagePixels("battle");
                yield return null;
                yield return CaptureStill("s7_battle_5v5");
            }
            finally { game.ActionScheduler.EndRound(); game.enabled=prior; }
        }

        private sealed class S7Silhouette
        {
            public UnitCardView Owner;
            public SpriteRenderer Renderer;
            public bool[] Pixels;
            public int Count;
            public Rect FullBounds;
        }

        // 셰이더·SpriteRenderer 색/뒤집기/마스크/실제 화면 투영을 그대로 쓴다.
        // Blend SrcAlpha의 RT 알파는 a²이므로 알파 채널을 읽지 않는다.
        // 선형 RT에서 흑/백 배경의 RGB 차 = 1-a. 각 렌더러 a>0.35의 합집합을 센다.
        // 원화 텍스처의 CPU 추정이나 bounds 면적을 가림 픽셀로 취급하지 않는다.
        private void RecordS7StagePixels(string tag)
        {
            if (VisualModeState.Current != VisualMode.Stage) return;
            RecordS1RowBands(tag);
            Camera camera=Camera.main;
            var views=AliveAllies().Concat(AliveEnemies()).Select(u=>u.currentCell?.Card)
                .Where(v=>v?.StageProxy!=null).ToArray();
            if (camera==null || views.Length==0) { FailCurrent("S7 렌더 측정 대상이 없다."); return; }
            Canvas.ForceUpdateCanvases();
            int width=Screen.width, height=Screen.height;
            var plates=views.Select(v=>v.StageHudHitRect(camera)).ToArray();
            RecordMechanic("v10r8_search_"+tag,"국소 후보 비용 기록(합격은 별도 실제 렌더 검사)",StageLocalSpacing.LastSearch,true);
            foreach(var view in views)
            {
                var u=view.BoundUnit;var cell=u.currentCell;int side=u.IsEnemy?1:-1;
                var row=views.Where(v=>v.BoundUnit.currentCell.xPos==cell.xPos).OrderBy(v=>v.BoundUnit.currentCell.yPos).ToArray();
                int other=views.Count(v=>v.BoundUnit.currentCell.xPos==side*(3-Mathf.Abs(cell.xPos)));
                int col=Mathf.Abs(cell.xPos)-1;if(col==1&&other==0)col=0;
                var d=new Vector2(side*StageLayout.BattleSlope(col,row.Length,other),StageLayout.BattleNearY(col,row.Length,other)-380).normalized;
                Vector2 offset=GridManager.Instance.StageDisplayOffset(u);float along=offset.y/d.y;
                float outward=(offset.x-d.x*along)/side;
                Vector3 screenPoint=camera.WorldToScreenPoint(cell.transform.position);
                Vector2 after=new(960+(screenPoint.x-Screen.width*.5f)/(Screen.height/1080f),(Screen.height-screenPoint.y)/(Screen.height/1080f));
                Vector2 before=after-offset;
                RecordMechanic("v10r8_offset_"+tag+"_"+EntityId.ToULong(u.GetEntityId()),"사선48px·바깥 수평40px 이내, 크기/깊이 보존",
                    $"id={u.ID}; side={side}; cell={cell.xPos},{cell.yPos}; beforeX={before.x:R}; beforeY={before.y:R}; afterX={after.x:R}; afterY={after.y:R}; dx={offset.x:R}; dy={offset.y:R}; along={along:R}; outward={outward:R}; distance={offset.magnitude:R}; solves={StageLocalSpacing.SolveCount}",
                    Mathf.Abs(along)<=48.001f&&outward>=-.001f&&outward<=40.001f);
            }
            var fallen=FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(c=>c.name=="StageFallenCard").ToArray();
            bool Shown(Canvas c)=>c.gameObject.activeInHierarchy&&c.GetComponentsInParent<CanvasGroup>(true).All(g=>g.alpha>0f);
            Rect FallenRect(Canvas c){Rect top=ShScreen((RectTransform)c.transform,true);return new Rect(top.x,height-top.yMax,top.width,top.height);}
            var fallenPlates=fallen.Where(Shown).Select(FallenRect).ToArray();
            plates=plates.Concat(fallenPlates).ToArray();
            float minGap=float.PositiveInfinity, plateOverlap=0;
            float Area(Rect a,Rect b)=>Mathf.Max(0,Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin))*Mathf.Max(0,Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin));
            for(int i=0;i<plates.Length;i++)for(int j=i+1;j<plates.Length;j++)
            {
                Rect a=plates[i],b=plates[j];
                float dx=Mathf.Max(0,Mathf.Max(a.xMin-b.xMax,b.xMin-a.xMax));
                float dy=Mathf.Max(0,Mathf.Max(a.yMin-b.yMax,b.yMin-a.yMax));
                minGap=Mathf.Min(minGap,Mathf.Sqrt(dx*dx+dy*dy));plateOverlap+=Area(a,b);
            }
            RecordMechanic("sh_plate_spacing_"+tag,"판끼리 겹침0·화면 내부",$"minimumGapPx={minGap:R}; overlapAreaPx2={plateOverlap:R}; count={plates.Length}",plateOverlap==0&&plates.All(r=>r.xMin>=0&&r.yMin>=0&&r.xMax<=width&&r.yMax<=height));
            RecordMechanic("sh_listener_"+tag,"Play 중 음량0",AudioListener.volume.ToString(),AudioListener.volume==0f);
            foreach(string panelName in new[]{"TopStatusBar","ActionQueue","DamageMeter","FeatureEnemyBanner","PreparationPanel","InfoBand","TreasurySurface"})
            {
                var panel=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).FirstOrDefault(r=>r.name==panelName);
                if(panel==null||panel.GetComponentsInParent<CanvasGroup>().Any(g=>g.alpha<=.01f))continue;
                Rect top=ShScreen(panel);Rect bottom=new(top.x,height-top.yMax,top.width,top.height);
                float overlap=plates.Sum(r=>Area(r,bottom));
                RecordMechanic("sh_plate_chrome_"+tag+"_"+panelName,"판과 표시 중 UI 겹침0",$"rect={bottom}; overlapAreaPx2={overlap:R}",overlap==0);
            }
            var renderers=FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            var canvases=FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            bool[] enabled=renderers.Select(r=>r.enabled).ToArray(), canvasEnabled=canvases.Select(c=>c.enabled).ToArray();
            var target=camera.targetTexture; var active=RenderTexture.active;
            CameraClearFlags clear=camera.clearFlags; Color background=camera.backgroundColor;
            var output=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var read=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            var masks=new List<S7Silhouette>();
            try
            {
                foreach (var r in renderers) r.enabled=false;
                foreach (var c in canvases) c.enabled=false;
                camera.targetTexture=output; camera.clearFlags=CameraClearFlags.SolidColor;
                Color32[] Render(Color color)
                {
                    camera.backgroundColor=color; camera.Render(); RenderTexture.active=output;
                    read.ReadPixels(new Rect(0,0,width,height),0,0); return read.GetPixels32();
                }
                foreach (var view in views)
                    foreach (var renderer in new[]{view.StageProxy.Lower,view.StageProxy.Head})
                    {
                        int ri=Array.IndexOf(renderers,renderer);
                        if (renderer==null || ri<0 || !enabled[ri] || !renderer.gameObject.activeInHierarchy) continue;
                        renderer.enabled=true;
                        Color32[] black=Render(Color.black), white=Render(Color.white);
                        renderer.enabled=false;
                        bool[] pixels=new bool[width*height]; int count=0;
                        for (int p=0;p<pixels.Length;p++)
                        {
                            float alpha=1f-((white[p].r-black[p].r)+(white[p].g-black[p].g)+(white[p].b-black[p].b))/(3f*255f);
                            if (alpha>.35f) { pixels[p]=true; count++; }
                        }
                        masks.Add(new S7Silhouette{Owner=view,Renderer=renderer,Pixels=pixels,Count=count});
                        RecordMechanic("s7_mask_"+tag+"_"+view.BoundUnit.ID+"_"+renderer.name,
                            "실제 렌더 alpha>0.35 픽셀 존재",count.ToString(),count>0);
                        float size=camera.orthographicSize;
                        camera.orthographicSize=size*1.25f;renderer.enabled=true;
                        Color32[] outsideBlack=Render(Color.black),outsideWhite=Render(Color.white);
                        camera.orthographicSize=size;renderer.enabled=false;
                        int outside=0;int xlow=width,ylow=height,xhigh=-1,yhigh=-1;
                        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                        {

                            int p=y*width+x;
                            float a=1f-((outsideWhite[p].r-outsideBlack[p].r)+(outsideWhite[p].g-outsideBlack[p].g)+(outsideWhite[p].b-outsideBlack[p].b))/(3f*255f);
                            if(a>.35f){xlow=Mathf.Min(xlow,x);xhigh=Mathf.Max(xhigh,x);ylow=Mathf.Min(ylow,y);yhigh=Mathf.Max(yhigh,y);if(!(x>=width*.1f&&x<width*.9f&&y>=height*.1f&&y<height*.9f))outside++;}
                        }
                        masks[masks.Count-1].FullBounds=Rect.MinMaxRect((xlow-width*.5f)*1.25f+width*.5f,(ylow-height*.5f)*1.25f+height*.5f,(xhigh+1-width*.5f)*1.25f+width*.5f,(yhigh+1-height*.5f)*1.25f+height*.5f);
                        RecordMechanic("sh_r2_screen_"+tag+"_"+view.BoundUnit.ID,"250px SD 실제 alpha 화면 밖0(1.25배 시야 실측)",outside.ToString(),outside==0);
                    }
                foreach(var visual in FindObjectsByType<StageSummonVisual>(FindObjectsSortMode.None))
                {
                    var renderer=visual.Renderer;int ri=Array.IndexOf(renderers,renderer);
                    if(renderer==null||ri<0||!enabled[ri])continue;
                    renderer.enabled=true;Color32[] black=Render(Color.black),white=Render(Color.white);renderer.enabled=false;
                    bool[] pixels=new bool[width*height];int count=0;
                    for(int p=0;p<pixels.Length;p++)
                        if(1f-((white[p].r-black[p].r)+(white[p].g-black[p].g)+(white[p].b-black[p].b))/(3f*255f)>.35f){pixels[p]=true;count++;}
                    masks.Add(new S7Silhouette{Owner=null,Renderer=renderer,Pixels=pixels,Count=count});
                }
            }
            finally
            {
                for (int i=0;i<renderers.Length;i++) if(renderers[i]!=null) renderers[i].enabled=enabled[i];
                for (int i=0;i<canvases.Length;i++) if(canvases[i]!=null) canvases[i].enabled=canvasEnabled[i];
                camera.targetTexture=target; camera.clearFlags=clear; camera.backgroundColor=background;
                RenderTexture.active=active; RenderTexture.ReleaseTemporary(output); Destroy(read);
            }
            if(tag.Contains("sixth")||tag.Contains("v10r6")||tag.EndsWith("_chips")||tag=="review"||tag=="preparation"||tag=="v10r2_prep_(3, 2)")SaveV10Geometry(tag,plates,masks,views);
            if(tag.StartsWith("v10_"))RecordV10Geometry(tag,plates,masks,views);
            int CountPixels(Rect rect, Func<S7Silhouette,bool> select)
            {
                var chosen=masks.Where(select).ToArray();
                int total=0;
                for (int y=Mathf.Max(0,Mathf.CeilToInt(rect.yMin-.5f));y<Mathf.Min(height,Mathf.CeilToInt(rect.yMax-.5f));y++)
                    for (int x=Mathf.Max(0,Mathf.CeilToInt(rect.xMin-.5f));x<Mathf.Min(width,Mathf.CeilToInt(rect.xMax-.5f));x++)
                        for (int i=0;i<chosen.Length;i++)
                            if(chosen[i].Pixels[y*width+x]) { total++; break; }
                return total;
            }
            if(GameManager.Instance.gameState==BaseEnums.GameState.Preparation)
            foreach(var label in camera.GetComponent<StageRowBands>().Labels.Where(l=>l.gameObject.activeInHierarchy))
            {
                Rect top=ShScreen(label.rectTransform,true),rect=new(top.x,height-top.yMax,top.width,top.height);
                int body=CountPixels(rect,m=>true);float area=plates.Sum(p=>Area(p,rect));
                RecordMechanic("v10r3_row_clear_"+tag+"_"+label.name,"행 라벨과 정보판·실제 SD 알파 겹침0",$"bodyPixels={body}; plateArea={area:R}",body==0&&area==0);
            }
            foreach (var view in views)
            {
                Rect rect=view.StageHudHitRect(camera);
                Canvas hud=view.GetComponentsInChildren<Canvas>(true).First(c=>c.name=="Hud");
                int layer=SortingLayer.GetLayerValueFromID(hud.sortingLayerID);
                bool Front(S7Silhouette m) => m.Owner!=view &&
                    (SortingLayer.GetLayerValueFromID(m.Renderer.sortingLayerID)>layer ||
                    (m.Renderer.sortingLayerID==hud.sortingLayerID && m.Renderer.sortingOrder>hud.sortingOrder));
                int area=0;
                for(int y=Mathf.Max(0,Mathf.CeilToInt(rect.yMin-.5f));y<Mathf.Min(height,Mathf.CeilToInt(rect.yMax-.5f));y++)
                    for(int x=Mathf.Max(0,Mathf.CeilToInt(rect.xMin-.5f));x<Mathf.Min(width,Mathf.CeilToInt(rect.xMax-.5f));x++) area++;
                int covered=CountPixels(rect,Front);
                float ratio=area>0?covered/(float)area:0f;
                string sources=string.Join(",",masks.Where(Front).Where(m=>CountPixels(rect,n=>n==m)>0)
                    .Select(m=>m.Owner.BoundUnit.ID+":"+m.Renderer.name));
                RecordMechanic("s7_hud_"+tag+"_"+view.BoundUnit.ID,
                    "발밑 HUD의 전장 실루엣 가림0(준비에도 표시)",
                    FormattableString.Invariant($"unit={view.BoundUnit.UnitName}; resolution={width}x{height}; rect={rect}; layer={layer}; order={hud.sortingOrder}; covered={covered}; area={area}; ratio={ratio:F8}; sources={sources}"),
                    covered==0 && area>0);
                int bodyOverlap=CountPixels(rect,m=>m.Owner!=view);
                var overlapSamples=new List<string>();
                if(bodyOverlap>0)for(int y=Mathf.Max(0,Mathf.CeilToInt(rect.yMin-.5f));y<Mathf.Min(height,Mathf.CeilToInt(rect.yMax-.5f))&&overlapSamples.Count<8;y++)
                    for(int x=Mathf.Max(0,Mathf.CeilToInt(rect.xMin-.5f));x<Mathf.Min(width,Mathf.CeilToInt(rect.xMax-.5f))&&overlapSamples.Count<8;x++)
                        if(masks.Any(m=>m.Owner!=view&&m.Pixels[y*width+x]))overlapSamples.Add(x+","+y);
                RecordMechanic("s7_foot_body_"+tag+"_"+view.BoundUnit.ID,
                    "발밑 정보판과 다른 유닛 실제 alpha>0.35 실루엣 중첩0",bodyOverlap+"; pixels="+string.Join(";",overlapSamples)+"; sources="+string.Join(",",masks.Where(m=>m.Owner!=view&&CountPixels(rect,n=>n==m)>0).Select(m=>m.Owner?.BoundUnit.ID+":"+m.Renderer.transform.parent.name+":"+CountPixels(rect,n=>n==m))),bodyOverlap==0);
            }
            for(int i=0;i<fallen.Length;i++)
            {
                bool shown=Shown(fallen[i]),preparation=GameManager.Instance.gameState==BaseEnums.GameState.Preparation;
                Rect rect=FallenRect(fallen[i]);int body=shown?CountPixels(rect,m=>true):0;
                bool transient=StageBattleHud.Current.FallenTransient(fallen[i]);
                if(!preparation&&shown)
                {
                    float livePlate=views.Sum(v=>Area(v.StageHudHitRect(camera),rect));
                    float badges=views.Sum(v=>v.StageAttachedElementRects(camera).Sum(b=>Area(b,rect)));
                    float scale=height/1080f;
                    RecordMechanic("v10r6_fallen_clear_"+tag+"_"+i,"전투 사본 표시 중 일시 겹침은 정보(사용자 결정)·완료 뒤 겹침0·화면16px",
                        $"rect={rect}; transient={transient}; bodyPixels={body}; plateArea={livePlate:R}; badgeArea={badges:R}",(transient||body==0&&livePlate==0&&badges==0)&&rect.xMin>=16*scale&&rect.yMin>=16*scale&&rect.xMax<=width-16*scale&&rect.yMax<=height-16*scale);
                }
                var deadSd=UnitCardView.ActiveCards.Where(v=>v.BoundUnit!=null&&(!v.BoundUnit.isActive||v.BoundUnit.HpCurr<=0))
                    .SelectMany(v=>v.GetComponentsInChildren<StageFigure>(true)).SelectMany(v=>v.GetComponentsInChildren<SpriteRenderer>(true)).ToArray();
                bool sdHidden=deadSd.All(r=>!r.gameObject.activeInHierarchy||!r.enabled||r.color.a==0f);
                RecordMechanic("sh_r2_fallen_clear_"+tag+"_"+i,preparation?"준비 사본 판·SD 비활성/알파0·살아 있는 실루엣 중첩0":"전투 사본 표시 중 일시 겹침은 정보(사용자 결정)·완료 뒤 실루엣 중첩0",
                    $"rect={rect}; visible={shown}; deadSd={deadSd.Length}; sdHidden={sdHidden}; bodyPixels={body}",(transient||body==0)&&(!preparation||!shown&&sdHidden));
            }
            foreach(var label in FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
                .Where(t=>t.name is "StatusName" or "StageSummonBadge" && !string.IsNullOrWhiteSpace(t.text)))
            {
                if(label.GetComponentsInParent<CanvasGroup>().Any(g=>g.alpha<=.01f))continue;
                bool world=label.GetComponentInParent<Canvas>()?.renderMode==RenderMode.WorldSpace;
                Rect top=ShScreen(label.rectTransform,world);
                Rect box=new(top.x,height-top.yMax,top.width,top.height);
                int body=CountPixels(box,m=>true);
                float panelArea=label.name=="StatusName"?plates.Sum(p=>Area(p,box)):0f;
                RecordMechanic("sh_r2_label_"+tag+"_"+EntityId.ToULong(label.GetEntityId()),"소환 칩/상태 라벨과 실제 alpha 실루엣·다른 정보판 중첩0",
                    $"text={label.text}; rect={box}; bodyPixels={body}; plateAreaPx2={panelArea:R}",body==0&&panelArea==0);
                float chromeArea=0;
                foreach(var chrome in FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(r=>r.name is "TopStatusBar" or "ActionQueue" or "DamageMeter" or "FeatureEnemyBanner"))
                {
                    if(chrome.GetComponentsInParent<CanvasGroup>().Any(g=>g.alpha<=.01f))continue;
                    Rect cr=ShScreen(chrome);chromeArea+=Area(box,new Rect(cr.x,height-cr.yMax,cr.width,cr.height));
                }
                RecordMechanic("sh_r2_label_chrome_"+tag+"_"+EntityId.ToULong(label.GetEntityId()),"소환/상태 라벨과 상단·서열·피해 집계 중첩0",chromeArea.ToString("R"),chromeArea==0);
            }
            if(GameManager.Instance.gameState==BaseEnums.GameState.Preparation)
            {
                var bar=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).FirstOrDefault(r=>r.name=="PreparationPanel");
                if(bar!=null)
                {
                    Rect action=ShScreen(bar);
                    foreach(var label in camera.GetComponent<StageRowBands>().Labels)
                    {
                        Rect row=ShScreen(label.rectTransform,true);float overlap=Area(action,row);
                        RecordMechanic("sh_r2_prep_row_"+label.name,"준비 행동 바와 열 라벨 중첩0",$"bar={action}; label={row}; area={overlap:R}",overlap==0);
                    }
                    var treasury=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).FirstOrDefault(r=>r.name=="PartyTreasury");
                    if(treasury!=null){float overlap=Area(action,ShScreen(treasury));RecordMechanic("sh_r2_prep_treasury","준비 행동 바와 재보 중첩0",overlap.ToString("R"),overlap==0);}
                }
            }
            var ui=FindObjectsByType<RectTransform>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            foreach(string name in new[]{"ActionQueue","DamageMeter","PreparationPanel","TopStatusBar","FeatureEnemyBanner","InfoBand","TreasurySurface"})
            {
                var panel=ui.FirstOrDefault(r=>r.name==name);
                if (panel==null) { if(name is "ActionQueue" or "DamageMeter" or "PreparationPanel") RecordMechanic("s7_boundary_"+tag+"_"+name,"패널 사각형 존재","없음",false); continue; }
                Canvas canvas=panel.GetComponentInParent<Canvas>();
                Camera uiCamera=canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
                var corners=new Vector3[4];panel.GetWorldCorners(corners);
                var points=corners.Select(p=>RectTransformUtility.WorldToScreenPoint(uiCamera,p)).ToArray();
                Rect rect=Rect.MinMaxRect(points.Min(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.x),points.Max(p=>p.y));
                bool visible=panel.gameObject.activeInHierarchy &&
                    panel.GetComponentsInParent<CanvasGroup>(true).All(g=>g.alpha>.01f);
                int overlap=CountPixels(rect,m=>true);
                string units=string.Join(",",views.Where(v=>CountPixels(rect,m=>m.Owner==v)>0).Select(v=>v.BoundUnit.ID));
                RecordMechanic("s7_boundary_"+tag+"_"+name,"표시 중 패널과 유닛 alpha>0.35 영역 중첩0",
                    $"resolution={width}x{height}; rect={rect}; visible={visible}; overlapPixels={overlap}; units={units}",
                    !visible || overlap==0);
            }
            var benchStrip=GridManager.Instance.GetComponentsInChildren<SpriteRenderer>().FirstOrDefault(r=>r.name=="BenchStrip"&&r.enabled);
            if(benchStrip!=null)
            {
                Vector2 a=camera.WorldToScreenPoint(benchStrip.bounds.min),b=camera.WorldToScreenPoint(benchStrip.bounds.max);
                Rect bench=Rect.MinMaxRect(a.x,a.y,b.x,b.y);
                var benchLabel=FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None).FirstOrDefault(t=>t.name=="BenchLabel");
                if(benchLabel!=null)
                {
                    benchLabel.ForceMeshUpdate();
                    var labelCanvas=benchLabel.GetComponentInParent<Canvas>();
                    Camera labelCamera=labelCanvas.renderMode==RenderMode.ScreenSpaceOverlay?null:labelCanvas.worldCamera;
                    var ink=benchLabel.textBounds;
                    Vector2 inkMax=RectTransformUtility.WorldToScreenPoint(labelCamera,benchLabel.transform.TransformPoint(ink.max));
                    float gap=bench.xMin-inkMax.x;
                    RecordMechanic("v10r6_bench_label_"+tag,"대기석 라벨 실제 글자 끝과 띠 사이4px 이상",
                        $"text={benchLabel.text}; inkRight={inkMax.x:R}; stripLeft={bench.xMin:R}; gap={gap:R}; font={benchLabel.fontSize:R}",gap>=4f);
                }
                int bodyPixels=CountPixels(bench,m=>true);float panelArea=plates.Sum(r=>Area(r,bench));
                RecordMechanic("sh_bench_clear_"+tag,"대기석과 필드 몸체·발밑 판 겹침0",$"rect={bench}; bodyPixels={bodyPixels}; plateOverlapPx2={panelArea:R}",bodyPixels==0&&panelArea==0);
                float badgeArea=0;
                foreach(var image in views.SelectMany(v=>v.GetComponentsInChildren<UnityEngine.UI.Image>(true)).Where(i=>i.name.StartsWith("Element")&&i.enabled&&i.gameObject.activeInHierarchy&&i.GetComponentsInParent<CanvasGroup>(true).All(g=>g.alpha>0f)))
                {Rect r=ShScreen(image.rectTransform,true);badgeArea+=Area(bench,new Rect(r.x,height-r.yMax,r.width,r.height));}
                RecordMechanic("v10r5_bench_elements_"+tag,"대기석 띠와 필드 원소 배지 겹침0",badgeArea.ToString("R"),badgeArea==0);
                var topBar=GameObject.Find("TopStatusBar").GetComponent<RectTransform>();
                Rect top=ShScreen(topBar);float topOverlap=Area(bench,new Rect(top.x,height-top.yMax,top.width,top.height));
                RecordMechanic("sh_r2_bench_top_"+tag,"대기석과 상단 바 겹침0",topOverlap.ToString("R"),topOverlap==0);
                var headerBand=GameObject.Find("TopStatusBar").transform.Find("HeaderBand").GetComponent<RectTransform>();
                Rect cardTop=ShScreen(headerBand);float cardOverlap=Area(bench,new Rect(cardTop.x,height-cardTop.yMax,cardTop.width,cardTop.height));
                RecordMechanic("v10_prep_header_bench_"+tag,"준비 좌상단 실제 유리 카드와 대기석 겹침0",cardOverlap.ToString("R"),cardOverlap==0);
                foreach(var unit in GridManager.Instance.heroList.Where(u=>u!=null&&u.isActive&&u.IsBench))
                foreach(var orb in unit.currentCell.Card.GetComponentsInChildren<RectTransform>().Where(r=>r.name=="UltGauge"))
                {
                    Rect glyph=ShScreen(orb,true);float overlap=Area(cardTop,glyph),gap=glyph.yMin-cardTop.yMax;
                    Rect bottom=new(glyph.x,height-glyph.yMax,glyph.width,glyph.height);
                    int body=CountPixels(bottom,m=>true);float plate=plates.Sum(p=>Area(p,bottom));
                    RecordMechanic("v10r5_bench_glyph_"+tag+"_"+unit.ID,"대기석 원형 문양과 준비 카드 Rect 겹침0·간격4px 이상·필드 몸/판0",
                        $"glyph={glyph}; card={cardTop}; overlap={overlap:R}; gap={gap:R}; bodyPixels={body}; plateArea={plate:R}",overlap==0&&gap>=4f&&body==0&&plate==0);
                }
            }
            RecordMechanic("s7_render_environment_"+tag,"실제 에디터 Play·선형 RT·화면 크기 동일",
                $"dataPath={Application.dataPath}; resolution={width}x{height}; masks={masks.Count}; alphaThreshold=0.35; frame={Time.frameCount}",
                !Application.isBatchMode && masks.Count>=views.Length);
        }

        private void RecordS1RowBands(string tag)
        {
            Camera camera = Camera.main;
            var rows = camera.GetComponent<StageRowBands>();
            if (rows?.Bands == null) { FailCurrent("진형 바닥 띠가 없다."); return; }
            bool prep = GameManager.Instance.gameState==BaseEnums.GameState.Preparation;
            var mesh = rows.Bands.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var colors = mesh.colors;
            // 변경된 사선 배치의 독립 16점. 띠 외곽도 기존 ±0.5px로 비교한다.
            Vector2[] reference =
            {
                new(901.730292f,463.673101f),
                new(846.269708f,424.326899f),
                new(527.019708f,940.326899f),
                new(582.480292f,979.673101f),
                new(592.482089f,466.509179f),
                new(541.517911f,421.490821f),
                new(144.017911f,937.490821f),
                new(194.982089f,982.509179f),
                new(1073.730292f,424.326899f),
                new(1018.269708f,463.673101f),
                new(1337.519708f,979.673101f),
                new(1392.980292f,940.326899f),
                new(1378.482089f,421.490821f),
                new(1327.517911f,466.509179f),
                new(1725.017911f,982.509179f),
                new(1775.982089f,937.490821f)
            };

            {
                var points=new List<Vector2>();
                foreach(int side in new[]{-1,1})foreach(int col in new[]{0,1})
                {
                    int nf=AliveAllies().Concat(AliveEnemies()).Count(u=>u.currentCell.yPos>0&&u.currentCell.xPos==side);
                    int nr=AliveAllies().Concat(AliveEnemies()).Count(u=>u.currentCell.yPos>0&&u.currentCell.xPos==side*2);
                    Vector2 pair=V10Offsets(nf,nr);
                    float intercept=col==0?pair.x:nf==0?100:pair.y;
                    float slope=(nf,nr)==(2,4)?(col==0?520:580):(nf,nr)==(3,3)?(col==0?400:520):(nf,nr)==(4,2)?(col==0?504:520):(col==0?nf:nr)==2&&(col==0?nr:nf)==0?600:(nf,nr,col) is (1,4,1) or (4,1,0)?580:(nf,nr,col)==(2,3,1)?540:520;
                    float near=(nf,nr)==(2,4)?(col==0?1214:1006):(nf,nr)==(3,3)?(col==0?1078:1014):(nf,nr)==(4,2)?(col==0?1006:774):((col==0?nf:nr)==2&&(col==0?nr:nf)==0)||(nf,nr) is (1,4) or (4,1)?1006:(nf,nr)==(2,3)?998:990;
                    Vector2 a=new(960+side*intercept,380),b=new(960+side*(intercept+slope),near);
                    Vector2 delta=b-a,normal=new Vector2(-delta.y,delta.x).normalized*34;
                    Vector2 start=a+Vector2.down*36,end=b+Vector2.up*30;
                    points.AddRange(new[]{start-normal,start+normal,end+normal,end-normal});
                }
                reference=points.ToArray();
            }
            int count = 0; float maxError = 0f;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (Mathf.Abs(colors[i].a - .1f) > .001f) continue;
                Vector3 screen = camera.WorldToScreenPoint(rows.Bands.transform.TransformPoint(vertices[i]));
                Vector2 actual = new((screen.x-camera.pixelRect.center.x)*1080f/camera.pixelHeight+960f,
                    (camera.pixelRect.yMax-screen.y)*1080f/camera.pixelHeight);
                if (count < reference.Length) maxError = Mathf.Max(maxError, Vector2.Distance(actual, reference[count]));
                count++;
            }
            RecordMechanic("s1_bands_geometry_"+tag,"아군·적 전후열 4띠, 시안 외곽16점 ±0.5px",
                $"vertices={count}; maxErrorPx={maxError:F6}",count==16 && maxError<=.5f);
            float alpha = rows.Bands.sharedMaterial.color.a;
            RecordMechanic("s1_bands_style_"+tag,"띠 전투10%/준비20%·점선35%/70%·이름 준비만·색보정 뒤/유닛 앞 바닥",
                $"bandAlpha={.1f*alpha:F3}; lineAlpha={.35f*alpha:F3}; labels={rows.Labels.Count(l=>l.gameObject.activeInHierarchy)}; order={rows.Bands.sortingOrder}",
                rows.Bands.enabled && rows.Bands.gameObject.activeInHierarchy && Mathf.Abs(alpha-(prep?2f:1f))<.001f &&
                rows.Labels.Count==4 && rows.Labels.All(l=>l.gameObject.activeInHierarchy==prep) &&
                rows.Bands.sortingOrder==-898 && colors.Any(c=>Mathf.Abs(c.a-.35f)<.001f));
        }

        [Serializable] private sealed class V10GeometryDump
        {
            public int width,height;public string tag;public List<V10MaskDump> masks=new();
        }
        [Serializable] private sealed class V10MaskDump
        {
            public int id,side,column,index;public Rect plate,bounds;public List<int> runs=new();
        }
        private int _v10GeometrySerial;
        private void SaveV10Geometry(string tag,Rect[] plates,List<S7Silhouette> masks,UnitCardView[] views)
        {
            var dump=new V10GeometryDump{width=Screen.width,height=Screen.height,tag=tag};
            foreach(var m in masks.Where(m=>m.Owner!=null))
            {
                var unit=m.Owner.BoundUnit;int vi=Array.IndexOf(views,m.Owner);
                var item=new V10MaskDump{id=unit.ID,side=unit.IsEnemy?1:-1,column=Mathf.Abs(unit.currentCell.xPos)-1,index=vi,plate=plates[vi],bounds=m.FullBounds};
                for(int y=0;y<Screen.height;y++)
                    for(int x=0;x<Screen.width;x++)
                    {
                        if(!m.Pixels[y*Screen.width+x])continue;
                        int start=x;while(x+1<Screen.width&&m.Pixels[y*Screen.width+x+1])x++;
                        item.runs.Add(y);item.runs.Add(start);item.runs.Add(x);
                    }
                dump.masks.Add(item);
            }
            string captureRoot=string.IsNullOrWhiteSpace(_request.captureDirectory)
                ?System.IO.Path.Combine(_requestDirectory,"out",SafeName(_currentScenario))
                :System.IO.Path.GetFullPath(_request.captureDirectory);
            string dir=System.IO.Path.Combine(captureRoot,"geometry");
            System.IO.Directory.CreateDirectory(dir);System.IO.File.WriteAllText(System.IO.Path.Combine(dir,tag+"_"+(_v10GeometrySerial++)+".json"),JsonUtility.ToJson(dump));
        }

        private void RecordV10Geometry(string tag,Rect[] plates,List<S7Silhouette> masks,UnitCardView[] views)
        {
            int width=Screen.width,height=Screen.height;float scale=height/1080f;
            float Gap(Rect a,Rect b)
            {
                float dx=Mathf.Max(0,Mathf.Max(a.xMin-b.xMax,b.xMin-a.xMax));
                float dy=Mathf.Max(0,Mathf.Max(a.yMin-b.yMax,b.yMin-a.yMax));
                return Mathf.Sqrt(dx*dx+dy*dy)/scale;
            }
            var badgeOwners=views.SelectMany(v=>v.StageAttachedElementRects(Camera.main).Select(rect=>(owner:v,rect:rect))).ToArray();
            var badges=badgeOwners.Select(item=>item.rect).ToArray();
            foreach(var r in plates.Concat(badges))
                RecordMechanic("v10_edge_"+tag,"정보판·원소 배지 화면 경계16px",r.ToString(),
                    r.xMin>=16*scale&&r.yMin>=16*scale&&r.xMax<=(width-16*scale)&&r.yMax<=(height-16*scale));
            float minGap=float.PositiveInfinity;
            for(int i=0;i<plates.Length;i++)for(int j=i+1;j<plates.Length;j++)minGap=Mathf.Min(minGap,Gap(plates[i],plates[j]));
            RecordMechanic("v10_clearance_"+tag,"실제 정보판 최소 여유(px)",minGap.ToString("R"),minGap>0);
            var chrome=FindObjectsByType<RectTransform>(FindObjectsSortMode.None)
                .Where(r=>r.name is "HeaderBand" or "ActionQueue" or "StageNavigationGlass" or "PartyTreasury")
                .Where(r=>r.gameObject.activeInHierarchy&&r.GetComponentsInParent<CanvasGroup>().All(g=>g.alpha>.01f))
                .Select(r=>{Rect top=ShScreen(r);return new Rect(top.x,height-top.yMax,top.width,top.height);}).ToArray();
            for(int i=0;i<chrome.Length;i++)for(int j=i+1;j<chrome.Length;j++)
                RecordMechanic("v10_chrome_"+tag+"_"+i+"_"+j,"상단·재보 HUD 사이 겹침0",chrome[i]+"/"+chrome[j],!chrome[i].Overlaps(chrome[j]));
            for(int i=0;i<badges.Length;i++)
            {
                Rect r=badges[i]; int count=0;
                foreach(var m in masks.Where(m=>m.Owner!=badgeOwners[i].owner))
                    for(int y=Mathf.Max(0,(int)r.yMin);y<Mathf.Min(height,(int)r.yMax);y++)
                        for(int x=Mathf.Max(0,(int)r.xMin);x<Mathf.Min(width,(int)r.xMax);x++)if(m.Pixels[y*width+x])count++;
                RecordMechanic("v10_badge_"+tag+"_"+i,"원소 배지와 다른 SD·다른 판·HUD 중첩0(crownY 자기 SD 제외)",
                    $"pixels={count}; owner={badgeOwners[i].owner.BoundUnit.ID}; rect={r}; plates={string.Join(",",plates.Select((p,j)=>(p,j)).Where(p=>p.p.Overlaps(r)).Select(p=>p.j))}; chrome={string.Join(",",chrome.Where(c=>c.Overlaps(r)))}; otherBadges={string.Join(",",badges.Where((b,j)=>j!=i&&b.Overlaps(r)))}",
                    count==0&&plates.All(p=>!p.Overlaps(r))&&chrome.All(c=>!c.Overlaps(r))&&badges.Where((_,j)=>j!=i).All(b=>!b.Overlaps(r)));
            }
            for(int i=0;i<masks.Count;i++)
            {
                var m=masks[i];int left=width,right=-1,bottom=height,top=-1;
                for(int p=0;p<m.Pixels.Length;p++)if(m.Pixels[p]){int x=p%width,y=p/width;left=Mathf.Min(left,x);right=Mathf.Max(right,x);bottom=Mathf.Min(bottom,y);top=Mathf.Max(top,y);}
                RecordMechanic("v10_alpha_bounds_"+tag+"_"+i,"실제 SD alpha 경계 화면16px",left+","+bottom+","+right+","+top,left>=16*scale&&bottom>=16*scale&&right<width-16*scale&&top<height-16*scale);
                for(int j=i+1;j<masks.Count;j++)
                {
                    if(m.Owner==masks[j].Owner)continue;
                    int xmin=width,xmax=-1,ymin=height,ymax=-1,count=0;
                    for(int p=0;p<m.Pixels.Length;p++)if(m.Pixels[p]&&masks[j].Pixels[p])
                    {int x=p%width,y=p/width;count++;xmin=Mathf.Min(xmin,x);xmax=Mathf.Max(xmax,x);ymin=Mathf.Min(ymin,y);ymax=Mathf.Max(ymax,y);}
                    float overlap=count==0?0:Mathf.Min(xmax-xmin+1,ymax-ymin+1)/scale;
                    RecordMechanic("v10_body_"+tag+"_"+i+"_"+j,"실제 몸 교집합의 최소 축30px 이하","pixels="+count+"; depthPx="+overlap,overlap<=30);
                }
            }
        }

        private IEnumerator ScenarioV10Formations(VerifyScenarioRequest config)
        {
            yield return PrepareStage(config,4,false,false,false);
            var game=GameManager.Instance;var grid=GridManager.Instance;bool prior=game.enabled;game.enabled=false;
            try
            {
                game.ActionScheduler.EndRound();game.gameState=BaseEnums.GameState.RoundInProgress;
                game.uiManager?.HidePreparationPhasePanel();
                var hud=FindFirstObjectByType<Managers.UI.HUD.BattleHud>();
                bool initial=hud.DamageMeterVisible;
                game.ActionScheduler.BeginRound();
                Combat.DamageMeter.Begin(AliveAllies());
                long total=Combat.DamageMeter.Total();
                hud.HandleMeterShortcut(true);yield return null;
                RecordMechanic("v10_meter_toggle","기본ON·BackQuote 경로 OFF·누적 불변",hud.DamageMeterVisible+"/"+Combat.DamageMeter.Total(),initial&&!hud.DamageMeterVisible&&total==Combat.DamageMeter.Total());
                var attacker=AliveAllies().First();var victim=AliveEnemies().First();
                victim.TakeDamage(new BaseClasses.DamageContext(attacker,10,BaseEnums.CodeType.Normal,new List<int>{BaseClasses.DamageTag.TrueDamage},false));
                yield return null;
                RecordMechanic("v10_meter_hidden_accumulates","숨긴 동안 실제 피해 이벤트 누적 계속",Combat.DamageMeter.Total().ToString(),!hud.DamageMeterVisible&&Combat.DamageMeter.Total()>total);
                yield return WaitUnscaled(.7f);
                ShOrder("v10r1_meter_off");
                yield return CaptureStill("v10_meter_off");
                GameObject.Find("DamageMeterButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                RecordMechanic("v10_meter_button","실제 집계 버튼 onClick으로 다시 ON",hud.DamageMeterVisible.ToString(),hud.DamageMeterVisible);
                var field=new GameObject("V10InputFocus",typeof(RectTransform),typeof(TMPro.TMP_InputField));
                EventSystem.current.SetSelectedGameObject(field);
                bool ignored=!hud.HandleMeterShortcut(true)&&hud.DamageMeterVisible;
                EventSystem.current.SetSelectedGameObject(null);Destroy(field);
                RecordMechanic("v10_meter_text_focus","텍스트 입력 중 BackQuote 무시",ignored.ToString(),ignored);
                int forms=0;
                for(int nf=0;nf<=4;nf++)for(int nr=0;nr<=4;nr++)
                {
                    if(nf+nr<1||nf+nr>6)continue;
                    game.ActionScheduler.EndRound();
                    foreach(var unit in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(unit);
                    grid.ClearSummons();yield return null;
                    int[] ids={1,2,7,180,80,65};
                    foreach(int side in new[]{-1,1})
                        for(int i=0;i<nf+nr;i++)grid.SpawnUnit(side*(i<nf?1:2),i<nf?i+1:i-nf+1,side>0,side<0?ids[i]:i==0?11062:11086,playEntry:false);
                    game.ActionScheduler.BeginRound();
                    grid.RefreshFieldLayout();yield return grid.WaitForFieldLayoutSettled();
                    foreach(var u in AliveAllies().Concat(AliveEnemies()))u.ClearUltimateResource();
                    yield return WaitUnscaled(.15f);
                    for(int frame=0;frame<4;frame++)yield return null;
                    string form=nf+"_"+nr;
                    RecordStageLayoutChecks("v10_"+form);
                    // 칩 없음과 실제 상태 칩 있음 모두 같은 프레임/알파 경로로 측정한다.
                    RecordS7StagePixels("v10_"+form+"_plain");
                    foreach(var u in AliveAllies().Concat(AliveEnemies()))
                    {
                        u.AddStatus(new Entities.Status.UnitStatus(new Entities.Status.StatusDefinition {Id=991010,Name="방어 강화",IsBeneficial=true,Category=BaseEnums.StatusCategory.Positive},u,u));
                        u.GrantCombatElement(BaseEnums.UnitElement.Cryo,2,u,true,true);
                    }
                    yield return WaitUnscaled(.2f);
                    for(int frame=0;frame<4;frame++)yield return null;
                    RecordS7StagePixels("v10_"+form+"_chips");
                    if((nf,nr)==(2,3))
                    {
                        int solved=StageLocalSpacing.SolveCount;yield return WaitUnscaled(.1f);
                        RecordMechanic("v10r8_cached_layout","편성/포즈 세트 불변이면 프레임별 재탐색0",$"before={solved}; after={StageLocalSpacing.SolveCount}",solved==StageLocalSpacing.SolveCount);
                    }
                    if((nf,nr)==(2,3))MeasureV10r1Glass("formation23");
                    if((nf,nr)==(4,2))yield return CaptureStill("v10r7_enemy_42");
                    if((nf,nr) is (3,2) or (2,2) or (4,1))
                        yield return CaptureStill("v10_"+form);
                    if((nf,nr) is (2,3) or (4,1))
                    {
                        game.ActionScheduler.EndRound();grid.ClearActiveEnemies();yield return null;
                        int front=nf==2?1:1,rear=nf==2?4:1;
                        for(int i=0;i<front+rear;i++)grid.SpawnUnit(i<front?1:2,i<front?i+1:i-front+1,true,i==0?11062:11086,playEntry:false);
                        game.ActionScheduler.BeginRound();grid.RefreshFieldLayout();yield return grid.WaitForFieldLayoutSettled();yield return WaitUnscaled(.2f);
                        if(nf==2)
                        {
                            var prism=AliveEnemies().First();
                            prism.GrantCombatElement(BaseEnums.UnitElement.Hydro,2,prism,true,true);
                            prism.GrantCombatElement(BaseEnums.UnitElement.Electro,2,prism,true,true);
                            yield return WaitUnscaled(.2f);
                            var badges=prism.currentCell.Card.StageAttachedElementRects(Camera.main).OrderBy(r=>r.x).ToArray();
                            float scale=Screen.height/1080f;
                            RecordMechanic("v10_two_elements","실제 부착2개·36px 원·6px 간격·중앙 정렬",
                                string.Join("/",badges.Select(r=>r.ToString())),badges.Length==2&&badges.All(r=>Mathf.Abs(r.width/scale-36)<.5f&&Mathf.Abs(r.height/scale-36)<.5f)&&Mathf.Abs((badges[1].xMin-badges[0].xMax)/scale-6)<.5f);
                        }
                        yield return CaptureStill(nf==2?"v10_ally23_enemy14":"v10_41_vs_11");
                    }
                    forms++;
                }
                RecordMechanic("v10_formation_coverage","기존18진형+6명3진형·양 진영·칩2상태",forms.ToString(),forms==21);
                // 넓은 SD가 각 인덱스에 놓이는 순열을 별도로 실측한다. 원래18진형 검사는 보존한다.
                if(config.trigger=="v10r1_worst")
                {
                    int[] wide={180,80,125,180,80};
                    for(int permutation=0;permutation<5;permutation++)
                    foreach(var form in new[]{(1,4),(2,3),(4,1),(2,0)})
                    {
                        game.ActionScheduler.EndRound();
                        foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);
                        grid.ClearSummons();yield return null;
                        foreach(int side in new[]{-1,1})for(int i=0;i<form.Item1+form.Item2;i++)
                            grid.SpawnUnit(side*(i<form.Item1?1:2),i<form.Item1?i+1:i-form.Item1+1,side>0,side<0?wide[(i+permutation)%5]:(i+permutation)%2==0?11086:11078,playEntry:false);
                        game.ActionScheduler.BeginRound();grid.RefreshFieldLayout();yield return grid.WaitForFieldLayoutSettled();yield return WaitUnscaled(.4f);
                        for(int frame=0;frame<4;frame++)yield return null;
                        string tag=$"v10_worst_{form.Item1}_{form.Item2}_p{permutation}";
                        RecordS7StagePixels(tag+"_plain");
                        foreach(var u in AliveAllies().Concat(AliveEnemies()))
                        {
                            u.AddStatus(new Entities.Status.UnitStatus(new Entities.Status.StatusDefinition {Id=991010,Name="방어 강화",IsBeneficial=true,Category=BaseEnums.StatusCategory.Positive},u,u));
                            u.GrantCombatElement(BaseEnums.UnitElement.Cryo,2,u,true,true);
                        }
                        yield return WaitUnscaled(.2f);for(int frame=0;frame<4;frame++)yield return null;RecordS7StagePixels(tag+"_chips");
                        if(permutation==0&&form==(1,4))
                        {
                            yield return CaptureStill("v10r8_worst_14_uchi");
                            var positions=AliveAllies().Concat(AliveEnemies()).ToDictionary(u=>u,u=>u.currentCell.transform.position);
                            game.gameState=BaseEnums.GameState.Preparation;game.uiManager?.ShowPreparationPhasePanel(false);
                            grid.RefreshFieldLayout();yield return grid.WaitForFieldLayoutSettled();yield return WaitUnscaled(.2f);
                            float error=positions.Max(p=>Vector2.Distance(Camera.main.WorldToScreenPoint(p.Value),Camera.main.WorldToScreenPoint(p.Key.currentCell.transform.position)));
                            RecordMechanic("v10r8_wide_prep_match","동일 넓은1:4 편성 준비=전투 0px",error.ToString("R"),error==0);
                            RecordS7StagePixels("v10r8_wide_preparation");yield return CaptureStill("v10r8_prep_14");
                            game.gameState=BaseEnums.GameState.RoundInProgress;game.uiManager?.HidePreparationPhasePanel();grid.RefreshFieldLayout();
                            yield return grid.WaitForFieldLayoutSettled();yield return WaitUnscaled(.2f);
                            yield return CaptureStill("v10r8_enemy_14_wolf");
                        }
                        if(permutation==0&&form==(2,3))yield return CaptureStill("v10r8_worst_23_loki_badge");
                        foreach(var u in AliveAllies().Concat(AliveEnemies()))RecordMechanic("v10r1_badge_offset_"+tag,"허용 이동량과 관련 SD 기록",$"id={u.ID}; instance={EntityId.ToULong(u.GetEntityId())}; cell={u.currentCell.xPos},{u.currentCell.yPos}; offset={u.currentCell.Card.StageBadgeOffset}",true);
                        if(permutation==0&&form==(1,4))
                        {
                            game.ActionScheduler.EndRound();grid.ClearActiveEnemies();yield return null;
                            for(int i=0;i<5;i++)grid.SpawnUnit(i<2?1:2,i<2?i+1:i-1,true,i==0?11062:11086,playEntry:false);
                            game.ActionScheduler.BeginRound();grid.RefreshFieldLayout();yield return grid.WaitForFieldLayoutSettled();yield return WaitUnscaled(.7f);
                            yield return CaptureStill("v10r1_14_vs_23");
                        }
                    }
                }
            }
            finally{game.ActionScheduler.EndRound();game.enabled=prior;}
        }

        private static Vector2 V10Offsets(int f,int r)
        {
            // 시안 표의 독립 복사. 런타임 StageLayout을 기대값 계산에 호출하지 않는다.
            if(f==0||r==0)return new Vector2(100,280);
            return (f,r) switch
            {
                (1,1)=>new(100,280),(1,2)=>new(8,292),(1,3)=>new(-70,280),(1,4)=>new(-168,156),
                (2,1)=>new(-32,331),(2,2)=>new(-88,307),(2,3)=>new(-59,294),
                (3,1)=>new(-2,397),(3,2)=>new(15,404),(4,1)=>new(100,540),
                (3,3)=>new(18,300),(2,4)=>new(-86,152),(4,2)=>new(90,402),
                _=>throw new ArgumentOutOfRangeException()
            };
        }
    }
}
#endif
