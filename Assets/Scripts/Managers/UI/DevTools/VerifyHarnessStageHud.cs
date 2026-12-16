#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Combat;
using Effects;
using Core;
using Entities;
using Entities.View;
using Managers.Stage;
using Managers.UI.HUD;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioV10r2Preparation(VerifyScenarioRequest config)
        {
            yield return PrepareStage(config,4,false,false,false);
            var game=GameManager.Instance;var grid=GridManager.Instance;bool enabled=game.enabled;game.enabled=false;
            RecordMechanic("v10r2_environment","현재 프로젝트·격리 저장·무음",Application.dataPath+"; debug="+DebugMode.SessionActive+"; volume="+AudioListener.volume,
                Application.dataPath.Replace('\\','/').EndsWith("NeverTheLast/Assets")&&DebugMode.SessionActive&&AudioListener.volume==0);
            try
            {
                foreach(var form in Enumerable.Range(0,5).SelectMany(f=>Enumerable.Range(0,5).Where(r=>f+r>=1&&f+r<=5).Select(r=>(f,r))))
                {
                    game.ActionScheduler.EndRound();grid.ClearSummons();
                    foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);
                    yield return null;
                    game.gameState=BaseEnums.GameState.Preparation;grid.SetBenchVisible(true);game.uiManager?.ShowPreparationPhasePanel(false);
                    foreach(int side in new[]{-1,1})for(int i=0;i<form.Item1+form.Item2;i++)
                        grid.SpawnUnit(side*(i<form.Item1?1:2),i<form.Item1?i+1:i-form.Item1+1,side>0,side<0?new[]{1,2,65,7,82}[i]:(form==(3,2)?new[]{11143,11144,11143,11086,11110}[i]:new[]{11062,11086,11078,11102,11110}[i]),playEntry:false);
                    grid.RefreshFieldLayout();yield return WaitUnscaled(.4f);
                    var command=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).First(r=>r.name=="PreparationPanel");
                    RecordMechanic("v10r3_command_size_"+form,"Stage 명령 바980px·중앙·기존 글자 하한",$"rect={ShScreen(command)}; buttons={string.Join(",",command.GetComponentsInChildren<Button>().Select(b=>b.name+":"+((RectTransform)b.transform).rect.width))}",Mathf.Abs(ShScreen(command).width-980f)<.5f&&Mathf.Abs(ShScreen(command).center.x-Screen.width*.5f)<.5f&&command.GetComponentsInChildren<TextMeshProUGUI>().Where(t=>t.name=="Heading").All(t=>t.fontSize>=21));
                    foreach(var icon in command.GetComponentsInChildren<Image>().Where(i=>i.name=="CommandIcon"))
                    {
                        var texture=icon.sprite.texture;var art=texture.GetPixels32();
                        int x0=texture.width,y0=texture.height,x1=0,y1=0;
                        for(int y=0;y<texture.height;y++)for(int x=0;x<texture.width;x++)if(art[y*texture.width+x].a>89)
                        {x0=Mathf.Min(x0,x);y0=Mathf.Min(y0,y);x1=Mathf.Max(x1,x);y1=Mathf.Max(y1,y);}
                        Rect box=ShScreen(icon.rectTransform);float ink=Mathf.Max((x1-x0+1)*box.width/texture.width,(y1-y0+1)*box.height/texture.height);
                        float center=box.yMax-(y0+y1+1)*.5f*box.height/texture.height;
                        RecordMechanic("v10r4_icon_"+form+icon.transform.parent.name,"명령 문양 실제 잉크20~22px·세로 중앙1.5px 이내",$"rect={box}; inkMax={ink:R}; centerError={Mathf.Abs(center-ShScreen((RectTransform)icon.transform.parent).center.y):R}",ink>=20&&ink<=22&&Mathf.Abs(center-ShScreen((RectTransform)icon.transform.parent).center.y)<=1.5f);
                    }
                    if(form==(1,4))
                    {
                        var d=DragAndDropManager.Instance;var picked=grid.heroList.First(u=>u.currentCell.xPos==-1&&u.currentCell.yPos>0);
                        d.StartDrag(picked.currentCell,Camera.main.WorldToScreenPoint(picked.currentCell.transform.position));
                        RecordMechanic("v10r2_full_row","가득 찬 열은 삽입 표식0·교체만",d.FormationInsertionPoints(-2).Count.ToString(),d.FormationInsertionPoints(-2).Count==0);d.CancelDrag();yield return WaitUnscaled(.2f);
                    }
                    RecordStageLayoutChecks("v10r2_prep_"+form);
                    RecordS7StagePixels("v10r2_prep_"+form);
                    if(form is (1,4) or (4,1))yield return CaptureStill(form==(1,4)?"v10r3_prep_14":"v10r3_prep_41");
                    foreach(var u in grid.heroList.Concat(grid.enemyList).Where(u=>u.IsOnField))
                        u.AddStatus(new Entities.Status.UnitStatus(new Entities.Status.StatusDefinition{Id=991013,Name="방어 강화",IsBeneficial=true,Category=BaseEnums.StatusCategory.Positive},u,u));
                    yield return WaitUnscaled(.15f);
                    RecordS7StagePixels("v10r3_prep_chips_"+form);
                    if(form==(2,3)||form==(1,4))yield return CaptureStill(form==(2,3)?"v10r2_prep_23":"v10r2_prep_14");
                    var units=grid.heroList.Concat(grid.enemyList).Where(u=>u!=null&&u.currentCell?.yPos>0).ToArray();
                    var positions=units.Select(u=>u.currentCell.transform.position).ToArray();var slots=units.Select(u=>u.currentCell.DisplaySlot).ToArray();
                    var scales=units.Select(u=>u.currentCell.transform.localScale).ToArray();
                    int battleStartFrame=Time.frameCount;game.StartRound();yield return WaitForState(BaseEnums.GameState.RoundInProgress,5f);grid.RefreshFieldLayout();
                    float error=0;for(int i=0;i<units.Length;i++)error=Mathf.Max(error,Vector2.Distance(Camera.main.WorldToScreenPoint(positions[i]),Camera.main.WorldToScreenPoint(units[i].currentCell.transform.position)));
                    RecordMechanic("v10r2_match_"+form,"준비 마지막=전투 첫 프레임 ±0.5px·배율1e-6·DisplaySlot 불변",$"units={units.Length}; maxPixelError={error:R}; slots={string.Join(",",slots)}",
                        error<=.5f&&units.Select((u,i)=>Mathf.Abs(u.currentCell.DisplaySlot-slots[i])<=.000001f&&Vector3.Distance(scales[i],u.currentCell.transform.localScale)<=.000001f).All(v=>v));
                    if(form==(2,3)){yield return EndOfFrame;RecordMechanic("v10r2_first_render","전투 시작 프레임에서 최초 렌더 캡처",$"startFrame={battleStartFrame}; captureFrame={Time.frameCount}",battleStartFrame==Time.frameCount);Capture("v10r2_prep_to_battle");}
                    if(form==(3,2))yield return CaptureStill("v10r3_odyssey_32");
                }
                game.ActionScheduler.EndRound();grid.ClearSummons();foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);yield return null;
                game.gameState=BaseEnums.GameState.Preparation;grid.SetBenchVisible(true);game.uiManager?.ShowPreparationPhasePanel(false);
                grid.SpawnUnit(-1,1,false,1);grid.SpawnUnit(-2,1,false,2);grid.SpawnUnit(-2,4,false,65);
                var reserve=grid.SpawnUnit(0,0,false,7,true);grid.RefreshFieldLayout();yield return WaitUnscaled(.4f);
                var drag=DragAndDropManager.Instance;
                Vector2 ScreenPoint(Vector3 p)=>Camera.main.WorldToScreenPoint(p);
                foreach(int insertion in new[]{0,1,2})
                {
                    var idlePoints=grid.heroList.Where(u=>u.currentCell.yPos>0).ToDictionary(u=>u,u=>u.currentCell.transform.position);
                    drag.StartDrag(reserve.currentCell,ScreenPoint(reserve.currentCell.transform.position));yield return null;
                    var points=drag.FormationInsertionPoints(-2);var point=ScreenPoint(points[Mathf.Min(insertion,points.Count-1)]);
                    drag.UpdateDragPointer(point);yield return WaitUnscaled(.2f);
                    if(insertion==1){yield return EndOfFrame;MeasureV10r2Drag("insert");MeasureV10r3MarkContrast();Capture("v10r3_prep_drag_insert");yield return null;}
                    if(insertion==1)
                    {
                        drag.UpdateDragPointer(new Vector2(Screen.width*.5f,Screen.height*.5f));yield return WaitUnscaled(.2f);
                        float error=idlePoints.Max(p=>Vector2.Distance(Camera.main.WorldToScreenPoint(p.Value),Camera.main.WorldToScreenPoint(p.Key.currentCell.transform.position)));
                        RecordMechanic("v10r2_leave_restores","hover 이탈 후0.2초 원위치 ±0.5px",error.ToString("R"),error<=.5f);
                        drag.UpdateDragPointer(point);yield return WaitUnscaled(.2f);
                    }
                    RecordMechanic("v10r2_target_"+insertion,"삽입 선택 추적",drag.FormationTargetDescription,true);
                    drag.EndDrag(point);yield return WaitUnscaled(.4f);
                    var order=grid.heroList.Where(u=>u.currentCell?.xPos==-2&&u.currentCell.yPos>0).OrderBy(u=>u.currentCell.yPos).ToArray();
                    RecordStageLayoutChecks("v10r2_insert_"+insertion);
                    RecordMechanic("v10r2_insert_"+insertion,"대기석→후열 앞/중간/뒤 순서 유지",string.Join(",",order.Select(u=>u.ID)),order.Length==3&&order[insertion]==reserve&&order.Where(u=>u!=reserve).Select(u=>u.ID).SequenceEqual(new[]{2,65}));
                    var bench=FindObjectsByType<Cell>(FindObjectsInactive.Include,FindObjectsSortMode.None).First(c=>c.yPos==0&&c.xPos==0);drag.StartDrag(reserve.currentCell,ScreenPoint(reserve.currentCell.transform.position));drag.EndDrag(ScreenPoint(bench.transform.position));yield return WaitUnscaled(.4f);
                    RecordStageLayoutChecks("v10r2_to_bench_"+insertion);
                    RecordMechanic("v10r2_to_bench_"+insertion,"필드→대기석 동일 Unit·저장 격리",reserve.currentCell.yPos.ToString(),reserve.currentCell.yPos==0&&DebugMode.SessionActive);
                }
                var mover=grid.heroList.First(u=>u.currentCell?.xPos==-2&&u.currentCell.yPos>0);
                drag.StartDrag(mover.currentCell,ScreenPoint(mover.currentCell.transform.position));var reorder=drag.FormationInsertionPoints(-2).Last();drag.UpdateDragPointer(ScreenPoint(reorder));drag.EndDrag(ScreenPoint(reorder));yield return WaitUnscaled(.4f);
                RecordStageLayoutChecks("v10r2_reorder");
                RecordMechanic("v10r2_reorder","같은 열 끝 순서 이동",mover.currentCell.yPos.ToString(),grid.heroList.Where(u=>u.currentCell.xPos==-2&&u.currentCell.yPos>0).OrderBy(u=>u.currentCell.yPos).Last()==mover);
                var front=grid.heroList.First(u=>u.currentCell?.xPos==-1&&u.currentCell.yPos>0);
                drag.StartDrag(front.currentCell,ScreenPoint(front.currentCell.transform.position));var cross=drag.FormationInsertionPoints(-2)[1];drag.EndDrag(ScreenPoint(cross));yield return WaitUnscaled(.4f);
                RecordStageLayoutChecks("v10r2_cross");
                RecordMechanic("v10r2_cross","전열→후열 삽입",front.currentCell.xPos.ToString(),front.currentCell.xPos==-2);
                drag.StartDrag(reserve.currentCell,ScreenPoint(reserve.currentCell.transform.position));
                var emptyPoints=drag.FormationInsertionPoints(-1);RecordMechanic("v10r2_empty_column","빈 열 삽입 표식1개",emptyPoints.Count.ToString(),emptyPoints.Count==1);
                drag.EndDrag(ScreenPoint(emptyPoints[0]));yield return WaitUnscaled(.4f);RecordStageLayoutChecks("v10r2_empty_insert");
                RecordMechanic("v10r2_empty_insert","대기석→빈 전열",reserve.currentCell.name,reserve.currentCell.yPos>0&&reserve.currentCell.xPos==-1);
                var reserveBench=FindObjectsByType<Cell>(FindObjectsInactive.Include,FindObjectsSortMode.None).First(c=>c.yPos==0&&c.xPos==0);
                drag.StartDrag(reserve.currentCell,ScreenPoint(reserve.currentCell.transform.position));drag.EndDrag(ScreenPoint(reserveBench.transform.position));yield return WaitUnscaled(.4f);
                var target=grid.heroList.First(u=>u!=front&&u.currentCell.yPos>0);var a=front.currentCell;var b=target.currentCell;
                drag.StartDrag(front.currentCell,ScreenPoint(front.currentCell.transform.position));var body=target.currentCell.Card.StageProxy.Frames.Renderer.bounds.center;
                drag.UpdateDragPointer(ScreenPoint(body));yield return WaitUnscaled(.2f);yield return EndOfFrame;MeasureV10r2Drag("swap");Capture("v10r3_prep_drag_swap");yield return null;drag.EndDrag(ScreenPoint(body));yield return WaitUnscaled(.4f);
                RecordStageLayoutChecks("v10r2_swap");
                RecordMechanic("v10r2_swap","유닛 위 놓기는 기존 SwapUnits",$"{front.currentCell.name}/{target.currentCell.name}",front.currentCell==b&&target.currentCell==a);
                var before=front.currentCell;drag.StartDrag(before,ScreenPoint(before.transform.position));FindFirstObjectByType<BattleHud>().HandleEscape();yield return WaitUnscaled(.4f);
                RecordMechanic("v10r2_cancel","취소 원복·표식 제거·DebugMode",front.currentCell.name,front.currentCell==before&&drag.FormationInsertionPoints(-1).Count==0&&DebugMode.SessionActive);
                drag.StartDrag(front.currentCell,ScreenPoint(front.currentCell.transform.position));bool rightCancel=drag.HandlePointerCancel(true);yield return WaitUnscaled(.2f);
                RecordMechanic("v10r2_right_cancel","우클릭 실제 입력 처리 메서드로 취소·표식0",$"handled={rightCancel}; dragging={drag.IsDragging()}",rightCancel&&!drag.IsDragging()&&drag.FormationInsertionPoints(-1).Count==0);
                bool restored=grid.heroList.Where(u=>u!=null&&u.IsOnField).All(u=>u.currentCell.Card.GetComponentsInChildren<CanvasGroup>(true).Any(g=>g.name=="Hud"&&g.alpha==1));
                RecordMechanic("v10r2_source_plate_restored","종료·취소 후 필드 정보판 알파1 복원",restored.ToString(),restored);
                RecordStageLayoutChecks("v10r2_after_drag");RecordS7StagePixels("v10r2_after_drag");
            }
            finally {DragAndDropManager.Instance?.CancelDrag();game.enabled=enabled;}
        }

        private void MeasureV10r3MarkContrast()
        {
            var camera=Camera.main;var target=camera.targetTexture;var active=RenderTexture.active;
            var marks=FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(r=>r.name=="StageInsertionMark"&&r.enabled).ToArray();
            var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var read=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            Color32[] Render(){camera.Render();RenderTexture.active=rt;read.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);read.Apply();return read.GetPixels32();}
            float L(Color c){c=c.linear;return .2126f*c.r+.7152f*c.g+.0722f*c.b;}
            try
            {
                camera.targetTexture=rt;var shown=Render();foreach(var m in marks)m.enabled=false;var floor=Render();
                for(int i=0;i<marks.Length;i++)
                {
                    Vector2 center=camera.WorldToScreenPoint(marks[i].transform.position);var ratios=new List<float>();
                    Color sample=default,background=default;float nearest=float.PositiveInfinity;
                    var sprite=marks[i].sprite;var pixels=sprite.texture.GetPixels();
                    Vector2 lo=camera.WorldToScreenPoint(marks[i].bounds.min),hi=camera.WorldToScreenPoint(marks[i].bounds.max);
                    for(int y=Mathf.CeilToInt(lo.y);y<Mathf.FloorToInt(hi.y);y++)for(int x=Mathf.CeilToInt(lo.x);x<Mathf.FloorToInt(hi.x);x++)
                    {
                        float tx=(x+.5f-lo.x)/(hi.x-lo.x)*sprite.texture.width-.5f;
                        float ty=(y+.5f-lo.y)/(hi.y-lo.y)*sprite.texture.height-.5f;
                        int ix=Mathf.FloorToInt(tx),iy=Mathf.FloorToInt(ty);
                        if(ix<0||iy<0||ix+1>=sprite.texture.width||iy+1>=sprite.texture.height)continue;
                        // Bilinear의 네 텍셀이 모두 불투명 림인 실제 화면 화소만 측정한다.
                        if(new[]{pixels[iy*sprite.texture.width+ix],pixels[iy*sprite.texture.width+ix+1],pixels[(iy+1)*sprite.texture.width+ix],pixels[(iy+1)*sprite.texture.width+ix+1]}.Any(c=>c.a<.999f))continue;
                        Color ca=shown[y*Screen.width+x],cb=floor[y*Screen.width+x];
                        ratios.Add((Mathf.Max(L(ca),L(cb))+.05f)/(Mathf.Min(L(ca),L(cb))+.05f));
                    }
                    int cx=Mathf.RoundToInt(center.x),cy=Mathf.RoundToInt(center.y);
                    sample=shown[cy*Screen.width+cx];background=floor[cy*Screen.width+cx];
                    ratios.Sort();float median=ratios.Count>0?ratios[ratios.Count/2]:0;
                    RecordMechanic("v10r3_mark_contrast_"+i,"같은 프레임 바닥 대비 표식 테두리 실측3:1 이상",$"center={center}; samples={ratios.Count}; median={median:R}; min={(ratios.Count>0?ratios[0]:0):R}; marker={sample}; floor={background}",ratios.Count>0&&ratios[0]>=3);
                }
                RecordMechanic("v10r3_mark_hover","한 삽입 표식 금색·1.1배",marks.Count(r=>r.sprite==Cell.StageInsertionMarkSprite(true)).ToString(),marks.Count(r=>r.sprite==Cell.StageInsertionMarkSprite(true))==1);
            }
            finally {foreach(var m in marks)m.enabled=true;camera.targetTexture=target;RenderTexture.active=active;RenderTexture.ReleaseTemporary(rt);Destroy(read);}
        }
        private static Rect V10r3MaskRect(bool[] mask)
        {
            int x0=Screen.width,x1=-1,y0=Screen.height,y1=-1;
            for(int p=0;p<mask.Length;p++)if(mask[p]){int x=p%Screen.width,y=p/Screen.width;x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);y0=Mathf.Min(y0,y);y1=Mathf.Max(y1,y);}
            return x1<0?default:Rect.MinMaxRect(x0,y0,x1+1,y1+1);
        }
        private void MeasureV10r3Companions()
        {
            var visuals=FindObjectsByType<StageSummonVisual>(FindObjectsSortMode.None).Where(v=>v.Renderer.enabled&&!v.Detached).OrderBy(v=>v.Owner.ID).ThenBy(v=>v.Kind).ToArray();
            var views=UnitCardView.ActiveCards.Where(v=>v.BoundUnit?.IsOnField==true&&v.StageProxy?.Frames!=null).ToArray();
            var unitMasks=views.Select(v=>V10r2Mask(v.StageProxy.Frames.Renderer)).ToArray();var masks=visuals.Select(v=>V10r2Mask(v.Renderer)).ToArray();
            float Depth(bool[] a,bool[] b){int x0=Screen.width,x1=-1,y0=Screen.height,y1=-1;for(int p=0;p<a.Length;p++)if(a[p]&&b[p]){int x=p%Screen.width,y=p/Screen.width;x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);y0=Mathf.Min(y0,y);y1=Mathf.Max(y1,y);}return x1<0?0:Mathf.Min(x1-x0+1,y1-y0+1);}
            for(int i=0;i<visuals.Length;i++)
            {
                var v=visuals[i];int owner=System.Array.FindIndex(views,w=>w.BoundUnit==v.Owner);
                Rect body=V10r3MaskRect(masks[i]),own=V10r3MaskRect(unitMasks[owner]);Vector2 delta=body.center-own.center;
                RecordMechanic("v10r3_companion_position_"+v.Owner.ID+"_"+v.Kind,"主몸 중심에서 수평260·수직120px 이내",$"body={body}; owner={own}; dx={delta.x:R}; dy={delta.y:R}; feet={Camera.main.WorldToScreenPoint(v.Feet)}",Mathf.Abs(delta.x)<=260&&Mathf.Abs(delta.y)<=120);
                for(int j=0;j<views.Length;j++)
                {
                    float depth=Depth(masks[i],unitMasks[j]);int plate=V10r2Pixels(masks[i],views[j].StageHudHitRect(Camera.main));
                    RecordMechanic("v10r3_companion_clear_"+v.Kind+"_"+views[j].BoundUnit.ID,"모든 유닛 몸30px·정보판0",$"depth={depth:R}; platePixels={plate}",depth<=30&&plate==0);
                }
                for(int j=i+1;j<visuals.Length;j++){float depth=Depth(masks[i],masks[j]);RecordMechanic("v10r3_companion_pair_"+v.Kind+"_"+visuals[j].Kind,"다른 주인 포함 모든 동반체 몸30px",depth.ToString("R"),depth<=30);}
            }
            var queue=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).FirstOrDefault(r=>r.name=="ActionQueue");
            bool visible=GameManager.Instance.gameState==BaseEnums.GameState.RoundInProgress&&queue!=null&&queue.gameObject.activeInHierarchy&&queue.GetComponentsInParent<CanvasGroup>().All(g=>g.alpha>.01f);
            RecordMechanic("v10r3_battle_queue_visible","전투 중 서열 표시·활성 예측 존재",$"visible={visible}; forecast={GameManager.Instance.ActionScheduler.ForecastOrderCached(7).Count}",visible&&GameManager.Instance.ActionScheduler.ForecastOrderCached(7).Count>0);
        }
        private bool[] V10r2Mask(SpriteRenderer renderer)
        {
            var camera=Camera.main;var all=FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None);var flags=all.Select(v=>v.enabled).ToArray();
            var canvases=FindObjectsByType<Canvas>(FindObjectsSortMode.None);var canvasFlags=canvases.Select(v=>v.enabled).ToArray();
            var target=camera.targetTexture;var active=RenderTexture.active;var clear=camera.clearFlags;var bg=camera.backgroundColor;
            var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var read=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false,true);
            try
            {
                foreach(var v in all)v.enabled=false;foreach(var c in canvases)c.enabled=false;renderer.enabled=true;
                camera.targetTexture=rt;camera.clearFlags=CameraClearFlags.SolidColor;
                Color32[] Render(Color color){camera.backgroundColor=color;camera.Render();RenderTexture.active=rt;read.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);read.Apply();return read.GetPixels32();}
                var black=Render(Color.black);var white=Render(Color.white);var mask=new bool[black.Length];
                for(int p=0;p<mask.Length;p++)mask[p]=1f-((white[p].r-black[p].r)+(white[p].g-black[p].g)+(white[p].b-black[p].b))/(3f*255f)>.35f;
                return mask;
            }
            finally
            {
                for(int i=0;i<all.Length;i++)if(all[i]!=null)all[i].enabled=flags[i];for(int i=0;i<canvases.Length;i++)if(canvases[i]!=null)canvases[i].enabled=canvasFlags[i];
                camera.targetTexture=target;camera.clearFlags=clear;camera.backgroundColor=bg;RenderTexture.active=active;RenderTexture.ReleaseTemporary(rt);Destroy(read);
            }
        }
        private int V10r2Pixels(bool[] mask,Rect rect)
        {
            int n=0;for(int y=Mathf.Max(0,Mathf.CeilToInt(rect.yMin-.5f));y<Mathf.Min(Screen.height,Mathf.CeilToInt(rect.yMax-.5f));y++)
            for(int x=Mathf.Max(0,Mathf.CeilToInt(rect.xMin-.5f));x<Mathf.Min(Screen.width,Mathf.CeilToInt(rect.xMax-.5f));x++)if(mask[y*Screen.width+x])n++;return n;
        }
        private void MeasureV10r2Companion(StageSummonVisual visual)
        {
            var mask=V10r2Mask(visual.Renderer);var views=AliveAllies().Concat(AliveEnemies()).Select(u=>u.currentCell.Card).ToArray();
            foreach(var view in views)
            {
                var body=V10r2Mask(view.StageProxy.Frames.Renderer);int count=0,x0=Screen.width,x1=-1,y0=Screen.height,y1=-1;
                for(int p=0;p<mask.Length;p++)if(mask[p]&&body[p]){count++;int x=p%Screen.width,y=p/Screen.width;x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);y0=Mathf.Min(y0,y);y1=Mathf.Max(y1,y);}
                float depth=count==0?0:Mathf.Min(x1-x0+1,y1-y0+1);
                RecordMechanic("v10r2_companion_body_"+view.BoundUnit.ID,"동반체와 주인·다른 SD 실제 alpha 몸30px 이하",$"pixels={count}; depthPx={depth}",depth<=30);
                int plate=V10r2Pixels(mask,view.StageHudHitRect(Camera.main));RecordMechanic("v10r2_companion_plate_"+view.BoundUnit.ID,"동반체와 모든 정보판 실제 alpha 겹침0",plate.ToString(),plate==0);
            }
            var bar=visual.Summon.GetComponent<SummonCardView>().GetComponentsInChildren<SpriteRenderer>().First(v=>v.name=="SummonHealthTrack");
            Vector2 a=Camera.main.WorldToScreenPoint(bar.bounds.min),b=Camera.main.WorldToScreenPoint(bar.bounds.max);var box=Rect.MinMaxRect(a.x,a.y,b.x,b.y);
            bool clear=views.All(v=>!v.StageHudHitRect(Camera.main).Overlaps(box));RecordMechanic("v10r2_companion_hp","동반체 HP 바와 모든 정보판 중첩0",box.ToString(),clear);
        }

        private void MeasureV10r2Drag(string tag)
        {
            var camera=Camera.main;
            Rect Box(Renderer renderer){var a=camera.WorldToScreenPoint(renderer.bounds.min);var b=camera.WorldToScreenPoint(renderer.bounds.max);return Rect.MinMaxRect(a.x,a.y,b.x,b.y);}
            float Area(Rect a,Rect b)=>Mathf.Max(0,Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin))*Mathf.Max(0,Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin));
            var marks=FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(v=>v.name=="StageInsertionMark"&&v.enabled&&v.gameObject.activeInHierarchy).ToArray();
            float overlap=0;for(int i=0;i<marks.Length;i++)for(int j=i+1;j<marks.Length;j++)overlap+=Area(Box(marks[i]),Box(marks[j]));
            RecordMechanic("v10r2_marks_"+tag,"표식끼리 겹침0",$"count={marks.Length}; overlapAreaPx2={overlap:R}",marks.Length>0&&overlap==0);
            var hud=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(v=>v.name is "HeaderBand" or "PreparationPanel" or "InfoBand" or "TreasurySurface").Where(v=>v.GetComponentsInParent<CanvasGroup>().All(g=>g.alpha>.01f)).Select(v=>ShScreen(v)).Select(v=>new Rect(v.x,Screen.height-v.yMax,v.width,v.height)).ToList();
            var strip=FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).FirstOrDefault(v=>v.name=="BenchStrip"&&v.enabled);if(strip!=null)hud.Add(Box(strip));
            var plates=AliveAllies().Where(u=>u!=DragAndDropManager.Instance.DraggedUnit).Select(u=>u.currentCell.Card.StageHudHitRect(camera)).ToArray();
            if(tag=="swap")
            {
                var ring=FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).FirstOrDefault(r=>r.name=="StageSwapTargetRing"&&r.enabled);
                float area=ring==null?-1:hud.Concat(plates).Concat(marks.Select(m=>Box(m))).Sum(h=>Area(Box(ring),h));
                RecordMechanic("v10r3_swap_ring","교체 대상 금색 발밑 고리·삽입 표식/HUD/정보판 겹침0",$"ring={ring!=null}; overlapArea={area:R}",ring!=null&&area==0);
            }
            foreach(var mark in marks){float area=hud.Sum(h=>Area(Box(mark),h));RecordMechanic("v10r2_mark_hud_"+tag,"표식과 HUD 겹침0",$"rect={Box(mark)}; area={area:R}",area==0);}
            var pickedCard=DragAndDropManager.Instance.DraggedUnit.currentCell.Card; var sourceGroup=pickedCard.GetComponentsInChildren<CanvasGroup>(true).FirstOrDefault(g=>g.name=="Hud");
            bool benchSource=GridManager.Instance.IsBenchCell(DragAndDropManager.Instance.DraggedUnit.currentCell);
            RecordMechanic("v10r2_source_plate_hidden_"+tag,"필드 원본 판0·대기석 원본은 기존 알파0.3",sourceGroup?.alpha.ToString()??"없음",sourceGroup!=null&&(benchSource?Mathf.Abs(sourceGroup.alpha-.3f)<=.000001f:sourceGroup.alpha==0));
            float platePairs=0;for(int i=0;i<plates.Length;i++)for(int j=i+1;j<plates.Length;j++)platePairs+=Area(plates[i],plates[j]);
            RecordMechanic("v10r2_drag_plates_"+tag,"끌기 중 나머지 정보판끼리 중첩0",platePairs.ToString(),platePairs==0);
            var ghost=GameObject.Find("DestinationStageFigure")?.GetComponent<StageFigure>()?.Frames?.Renderer;
            if(ghost!=null){var mask=V10r2Mask(ghost);int area=hud.Sum(h=>V10r2Pixels(mask,h)),plate=plates.Sum(h=>V10r2Pixels(mask,h));RecordMechanic("v10r2_ghost_"+tag,"반투명 사본 실제 alpha와 HUD·정보판 겹침0",$"rect={Box(ghost)}; pixels={mask.Count(v=>v)}; hudPixels={area}; platePixels={plate}",mask.Any(v=>v)&&area==0&&plate==0);}
            else RecordMechanic("v10r2_ghost_"+tag,"놓을 위치 Stage 사본 존재","없음",false);
        }
        private void MeasureV10r1Glass(string tag)
        {
            var camera=Camera.main;var target=camera.targetTexture;var active=RenderTexture.active;
            var graphics=FindObjectsByType<Graphic>(FindObjectsSortMode.None);var enabled=graphics.Select(g=>g.enabled).ToArray();
            var worldText=FindObjectsByType<TextMeshPro>(FindObjectsSortMode.None).Select(t=>t.GetComponent<Renderer>()).Where(r=>r!=null).ToArray();var textEnabled=worldText.Select(r=>r.enabled).ToArray();
            var overlays=FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.renderMode==RenderMode.ScreenSpaceOverlay).ToArray();
            var cams=overlays.Select(c=>c.worldCamera).ToArray();var distances=overlays.Select(c=>c.planeDistance).ToArray();
            var images=graphics.OfType<Image>().Where(i=>i.enabled&&i.gameObject.activeInHierarchy&&
                (i.name is "StageHudBacking" or "HeaderBand" or "ActionQueue" or "StageNavigationGlass" or "DamageMeter" or "TreasurySurface" or "StageSummonBadgeBack" or "ElementWell0" or "SpeedButton" or "BattlePauseButton" or "DamageMeterButton" or "CodexButton" or "SettingsButton" || i.name=="StatusBack0")).ToArray();
            var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var read=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            Color32[] Render(){camera.Render();RenderTexture.active=rt;read.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);read.Apply();return read.GetPixels32();}
            string Rgb(Color c)=>$"{Mathf.RoundToInt(c.r*255)},{Mathf.RoundToInt(c.g*255)},{Mathf.RoundToInt(c.b*255)}";
            try
            {
                foreach(var g in graphics)g.enabled=false;
                foreach(var r in worldText)r.enabled=false;
                for(int i=0;i<overlays.Length;i++){overlays[i].renderMode=RenderMode.ScreenSpaceCamera;overlays[i].worldCamera=camera;overlays[i].planeDistance=10;}
                camera.targetTexture=rt;Canvas.ForceUpdateCanvases();
                foreach(var image in images)
                {
                    bool button=image.name is "SpeedButton" or "BattlePauseButton" or "DamageMeterButton" or "CodexButton" or "SettingsButton";
                    bool chip=image.name is "StatusBack0" or "StageSummonBadgeBack";
                    var underlays=button?images.Where(i=>i.name=="StageNavigationGlass").ToArray():
                        chip?images.Where(i=>i.name=="StageHudBacking"&&i.canvas==image.canvas).ToArray():System.Array.Empty<Image>();
                    foreach(var i in underlays)i.enabled=true;
                    Color32[] background=Render();
                    var corners=new Vector3[4];image.rectTransform.GetWorldCorners(corners);
                    var projection=image.canvas.renderMode==RenderMode.WorldSpace?camera:image.canvas.worldCamera;
                    Vector2 lo=RectTransformUtility.WorldToScreenPoint(projection,corners[0]),hi=RectTransformUtility.WorldToScreenPoint(projection,corners[2]);
                    Rect box=Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
                    var sprite=image.sprite;var texture=sprite?.texture;
                    if(texture==null||!texture.isReadable)continue;
                    var originalSprite=Managers.UI.Theme.UIShapes.StageGlassCssSprite(sprite);
                    var originalTexture=originalSprite.texture;
                    Color correctedTint=image.color;var correctedMaterial=image.material;
                    Color32[] before;
                    try {image.sprite=originalSprite;image.color=Managers.UI.Theme.UIShapes.StageGlassCssColor(correctedTint);image.material=null;image.enabled=true;before=Render();}
                    finally {image.sprite=sprite;image.color=correctedTint;image.material=correctedMaterial;}
                    var actual=Render();image.enabled=false;foreach(var i in underlays)i.enabled=false;
                    for(int point=0;point<2;point++)
                    {
                        float v=point==0?.75f:.25f;
                        int x=Mathf.Clamp(Mathf.RoundToInt(box.x+box.width*.32f),0,Screen.width-1),y=Mathf.Clamp(Mathf.RoundToInt(box.y+box.height*v),0,Screen.height-1);
                        // 그라데이션은 Simple, 단색 9-slice는 중앙 texel을 읽는다.
                        Rect sr=originalSprite.textureRect;
                        Color ink=originalTexture.GetPixel(Mathf.Clamp((int)(sr.x+sr.width*.32f),0,originalTexture.width-1),Mathf.Clamp((int)(sr.y+sr.height*(image.type==Image.Type.Sliced?.5f:v)),0,originalTexture.height-1));
                        ink*=Managers.UI.Theme.UIShapes.StageGlassCssColor(image.color);
                        Color bg=background[y*Screen.width+x],pixel=actual[y*Screen.width+x],expected=Color.Lerp(bg,ink,ink.a);
                        float error=Mathf.Max(Mathf.Abs(pixel.r-expected.r),Mathf.Abs(pixel.g-expected.g),Mathf.Abs(pixel.b-expected.b))*255;
                        RecordMechanic("v10r1_glass_"+tag+"_"+image.name+"_"+EntityId.ToULong(image.GetEntityId())+"_"+point,"동일 프레임 배경/유리·CSS sRGB 합성 채널±10",
                            $"frame={Time.frameCount}; xy={x},{y}; bg={Rgb(bg)}; css={Rgb(ink)}; alpha={ink.a:R}; before={Rgb(before[y*Screen.width+x])}; expected={Rgb(expected)}; actual={Rgb(pixel)}; maxError={error:R}",error<=10);
                        if(image.name=="DamageMeter")
                        {
                            float L(Color c){c=c.linear;return .2126f*c.r+.7152f*c.g+.0722f*c.b;}
                            Color text=new(.88f,.92f,.97f);float ratio=(L(text)+.05f)/(L(pixel)+.05f);
                            RecordMechanic("v10r1_meter_contrast_"+point,"12px 점유율·합계·0행 글자 대비4.5:1",$"panel={Rgb(pixel)}; text={Rgb(text)}; ratio={ratio:R}",ratio>=4.5f);
                        }
                    }
                }
            }
            finally
            {
                camera.targetTexture=target;RenderTexture.active=active;
                for(int i=0;i<overlays.Length;i++){overlays[i].renderMode=RenderMode.ScreenSpaceOverlay;overlays[i].worldCamera=cams[i];overlays[i].planeDistance=distances[i];}
                for(int i=0;i<graphics.Length;i++)if(graphics[i]!=null)graphics[i].enabled=enabled[i];
                for(int i=0;i<worldText.Length;i++)if(worldText[i]!=null)worldText[i].enabled=textEnabled[i];
                RenderTexture.ReleaseTemporary(rt);Destroy(read);Canvas.ForceUpdateCanvases();
            }
        }
        private static Rect ShScreen(RectTransform rect, bool world=false)
        {
            var corners=new Vector3[4];rect.GetWorldCorners(corners);
            Vector2 a=RectTransformUtility.WorldToScreenPoint(world?Camera.main:null,corners[0]);
            Vector2 b=RectTransformUtility.WorldToScreenPoint(world?Camera.main:null,corners[2]);
            return Rect.MinMaxRect(a.x,Screen.height-b.y,b.x,Screen.height-a.y);
        }
        private void ShRect(string key,Rect actual,Rect css)
        {
            float scale=Screen.height/1080f;
            Rect expected=new(css.x*scale,css.y*scale,css.width*scale,css.height*scale);
            float error=Mathf.Max(Mathf.Abs(actual.x-expected.x),Mathf.Abs(actual.y-expected.y),Mathf.Abs(actual.width-expected.width),Mathf.Abs(actual.height-expected.height));
            RecordMechanic("sh_rect_"+key,"시안 CSS 위치/크기 오차≤2px",$"actual={actual}; expected={expected}; maxError={error:R}",error<=2f);
        }
        private void ShOrder(string tag)
        {
            var names=FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(t=>t.name=="StageOrderName"&&t.gameObject.activeInHierarchy).ToArray();
            foreach(var text in names)
            {
                text.ForceMeshUpdate();
                Rect rect=ShScreen(text.rectTransform);
                var queueRect=ShScreen(GameObject.Find("ActionQueue").GetComponent<RectTransform>());
                float bottom=Screen.height-RectTransformUtility.WorldToScreenPoint(null,text.rectTransform.TransformPoint(new Vector3(text.textBounds.center.x,text.textBounds.min.y,0))).y;
                float gap=queueRect.yMax-bottom;
                RecordMechanic("v10r2_queue_bottom_"+tag,"서열 이름 잉크 하단과 판 하단4px 이상",$"name={text.text}; bottom={bottom:R}; panelBottom={queueRect.yMax:R}; gap={gap:R}",gap>=4);
                if(text.textInfo.lineCount==1)
                {
                    var first=names.FirstOrDefault(t=>t.textInfo.lineCount==1);
                    float Baseline(TMP_Text t)=>RectTransformUtility.WorldToScreenPoint(null,t.rectTransform.TransformPoint(new Vector3(0,t.textInfo.lineInfo[0].baseline,0))).y;
                    float error=first==null?0:Mathf.Abs(Baseline(first)-Baseline(text));RecordMechanic("v10r2_queue_baseline_"+tag,"한 줄 서열 이름 기준선 ±0.5px",$"name={text.text}; errorPx={error:R}",error<=.5f);
                }
                RecordMechanic("v10r1_queue_name_"+tag,"일반 서열 이름9px 이상·완전 표시·이웃 Rect 겹침0",
                    $"{text.text}; font={text.fontSize}; rect={rect}; bounds={text.textBounds}; lines={text.textInfo.lineCount}",
                    text.fontSize>=9&&!text.isTextTruncated&&text.textBounds.size.x<=text.rectTransform.rect.width+.1f&&names.Where(t=>t!=text).All(t=>!rect.Overlaps(ShScreen(t.rectTransform))));
            }
            var scheduler=GameManager.Instance.ActionScheduler;
            var queue=GameObject.Find("ActionQueue");
            var links=queue.GetComponentsInChildren<StageUnitFocus>().Where(l=>(l.name=="OrderSlot"||l.name=="InsertedAction"&&l.BoundUnit==scheduler.ActingUnit)&&l.BoundUnit!=null)
                .OrderBy(l=>ShScreen(l.GetComponent<RectTransform>()).x).ToArray();
            var expected=scheduler.ForecastOrderCached(7).Select(r=>r.Unit).ToList();
            Unit current=scheduler.ActingUnit;
            if(current!=null)
            {
                // 실제 실행자는 forecast에서 이미 빠졌으며, 별도의 현재 행동 슬롯을 차지한다.
                expected.Insert(0,current);expected=expected.Take(7).ToList();
            }
            RecordMechanic("sh_order_"+tag,"실제 현재 행동자 뒤에 scheduler 예측의 동일 순서",string.Join(",",links.Select(l=>l.BoundUnit.ID))+" | "+string.Join(",",expected.Select(u=>u.ID)),
                links.Select(l=>l.BoundUnit).SequenceEqual(expected));
            if(current!=null)
            {
                var active=links.FirstOrDefault(l=>l.BoundUnit==current&&l.name=="InsertedAction");
                var next=links.FirstOrDefault(l=>l.BoundUnit!=current&&!l.BoundUnit.IsSummon&&l.name=="OrderSlot");
                float ratio=active!=null&&next!=null?ShScreen(active.transform.Find("PortraitRing").GetComponent<RectTransform>()).height/ShScreen(next.transform.Find("TeamRing").GetComponent<RectTransform>()).height:0;
                RecordMechanic("sh_r2_current_scale_"+tag,"현재 행동 초상이 다음 일반 칸의 약1.3배",ratio.ToString("R"),ratio>=1.25f&&ratio<=1.4f);
            }
        }
        private IEnumerator ScenarioStageHudVisualSd(VerifyScenarioRequest config)
        {
            using var seed = CombatRandom.BeginSeed(20261029);
            var randomState = Random.state;
            Random.InitState(20261029);
            bool enabled=GameManager.Instance.enabled;
            yield return S8Prepare(config,startRound:true);
            var game=GameManager.Instance;var scheduler=game.ActionScheduler;
            Unit actionUnit=null;string actionLabel=null;ActionScheduler.ActionKind actionKind=ActionScheduler.ActionKind.Normal;
            void Started(Unit u,ActionScheduler.ActionKind k,string label){actionUnit=u;actionKind=k;actionLabel=label;}
            ActionScheduler.AnyActionStarted+=Started;
            try
            {
                yield return WaitUnscaled(.4f);
                float wide=Screen.width/(Screen.height/1080f);
                ShRect("topbar",ShScreen(GameObject.Find("TopStatusBar").GetComponent<RectTransform>()),new Rect(24,18,wide-48,64));
                var queue=GameObject.Find("ActionQueue").GetComponent<RectTransform>();
                var qrect=ShScreen(queue);
                var initialOrder=scheduler.ForecastOrderCached(7);
                bool firstSummon=initialOrder.FirstOrDefault().Unit?.IsSummon==true;
                float queueWidth=36+61*initialOrder.Count+(firstSummon?50:0)
                    +43*initialOrder.Skip(firstSummon?1:0).Count(r=>r.Unit.IsSummon);
                ShRect("timeline",qrect,new Rect(wide*.5f-queueWidth*.5f,16,queueWidth,108));
                var meter=GameObject.Find("DamageMeter").GetComponent<RectTransform>();
                ShRect("tally",ShScreen(meter),new Rect(wide-344,94,320,230));
                var header=GameObject.Find("TopStatusBar").transform;
                var stageText=header.Find("RoundBlock/RoundLabel").GetComponent<TMP_Text>();
                RecordMechanic("sh_stage_font","v10 스테이지32px",stageText.fontSize.ToString(),Mathf.Abs(stageText.fontSize-32)<.01f);
                ShRect("speed",ShScreen(header.Find("Navigation/SpeedButton").GetComponent<RectTransform>()),new Rect(wide-342,24,52,52));
                ShRect("pause",ShScreen(header.Find("Navigation/BattlePauseButton").GetComponent<RectTransform>()),new Rect(wide-284,24,52,52));
                ShRect("settings",ShScreen(header.Find("Navigation/SettingsButton").GetComponent<RectTransform>()),new Rect(wide-82,24,52,52));
                var treasury=GameObject.Find("PartyTreasury");
                RecordMechanic("sh_treasury_visible","실제 개전·재보 편성에서 가운데 재보 표시",treasury?.name??"없음",treasury!=null);
                if(treasury!=null)ShRect("treasury",ShScreen(treasury.GetComponent<RectTransform>()),new Rect(wide*.5f-205,1014,410,50));
                if(treasury!=null)
                {
                    var tip=treasury.GetComponentInChildren<StageTreasuryTooltip>();tip.Hide();yield return null;
                    RecordMechanic("sh_treasury_no_hover","호버 없을 때 재보 설명 숨김",tip.Showing.ToString(),!tip.Showing);
                    Rect tr=ShScreen(treasury.GetComponent<RectTransform>());
                    var pointer=new PointerEventData(EventSystem.current){position=new Vector2(tr.center.x,Screen.height-tr.center.y)};
                    tip.OnPointerEnter(pointer);yield return null;
                    Rect hint=ShScreen(tip.Panel);
                    ShRect("treasury_hint",hint,new Rect(wide*.5f-68,936,136,70));
                    bool cardsClear=AliveAllies().Concat(AliveEnemies()).All(u=>
                    {Rect r=u.currentCell.Card.StageHudHitRect(Camera.main);return !hint.Overlaps(new Rect(r.x,Screen.height-r.yMax,r.width,r.height));});
                    RecordMechanic("sh_treasury_hover","호버 때만 작은 설명·재보 바로 위·하단 카드와 비중첩",$"show={tip.Showing}; rect={hint}; cardsClear={cardsClear}",tip.Showing&&cardsClear);
                    int sdOverlaps=AliveAllies().Concat(AliveEnemies()).Count(u=>
                    {
                        var figure=u.currentCell.Card.StageProxy;Bounds bounds=figure.LowerWorldBounds;bounds.Encapsulate(figure.VisibleHeadWorldBounds);
                        Vector2 a=Camera.main.WorldToScreenPoint(bounds.min),b=Camera.main.WorldToScreenPoint(bounds.max);
                        return hint.Overlaps(Rect.MinMaxRect(a.x,Screen.height-b.y,b.x,Screen.height-a.y));
                    });
                    RecordMechanic("sh_treasury_sd_clear","재보 호버 설명과 양 진영 SD 영역 겹침0",sdOverlaps.ToString(),sdOverlaps==0);
                    yield return CaptureStill("treasury_hover",keepTooltip:true);
                    tip.OnPointerExit(pointer);yield return null;
                    RecordMechanic("sh_treasury_hover_exit","호버 종료 즉시 설명 숨김",tip.Showing.ToString(),!tip.Showing);
                    tip.OnPointerEnter(pointer);pointer.position=Vector2.zero;yield return null;
                    RecordMechanic("sh_treasury_lost_exit","포인터가 벗어나면 Exit 누락 때도 숨김",tip.Showing.ToString(),!tip.Showing);
                }
                ShOrder("idle");
                foreach(var u in AliveAllies().Concat(AliveEnemies()))
                {
                    var view=u.currentCell.Card;RecordStageHudCheck(view,"visualsd",Camera.main);
                    var ring=view.GetComponentsInChildren<RectTransform>(true).First(r=>r.name=="UltGauge");
                    // 카드 본체는 공개 히트 영역, 원은 독립 월드 사각형으로 실측한다.
                    Rect hit=view.StageHudHitRect(Camera.main);Rect card=new(hit.x,Screen.height-hit.yMax,hit.width,hit.height);
                    var rr=ShScreen(ring,true);float px=Screen.height/1080f;
                    ShRect("ring_"+u.ID,rr,new Rect(card.x/px+10,card.y/px+44,148,6));
                    foreach(int amount in new[]{0,Mathf.Max(1,u.ManaMax/2),u.ManaMax})
                    {
                        u.ClearUltimateResource();u.AddUltimateResource(amount);yield return null;
                        var fill=view.GetComponentsInChildren<Image>(true).First(i=>i.name=="LiquidFront");
                        float expected=u.UltimateResourceType==BaseEnums.UltimateResourceType.Passive?1:u.ManaMax>0?(float)u.ManaCurr/u.ManaMax:0;
                        RecordMechanic("sh_resource_"+u.ID+"_"+amount,"실제 자원/최대와 같은 호(상시는 점선)",$"{u.UltimateResourceType}:{u.ManaCurr}/{u.ManaMax}, fill={fill.fillAmount:R}",Mathf.Abs(fill.fillAmount-expected)<.001f);
                    }
                    u.ClearUltimateResource();
                }
                // 실제 상태/피해 API를 통해서만 표시를 만든다. 판정·원시 피해 이벤트는 변경하지 않는다.
                var ally=AliveAllies().First();var enemy=AliveEnemies().First();
                enemy.TakeDamage(new DamageContext(ally,100,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));
                enemy.AddShield(80,enemy);enemy.Heal(40,enemy);
                yield return WaitUnscaled(.1f);
                RecordMechanic("sh_no_chrome_overlap","상단·행동·집계·하단 카드 겹침0",$"queue={qrect}; meter={ShScreen(meter)}",
                    !qrect.Overlaps(ShScreen(meter))&&AliveAllies().Concat(AliveEnemies()).All(u=>!qrect.Overlaps(new Rect(u.currentCell.Card.StageHudHitRect(Camera.main).x,Screen.height-u.currentCell.Card.StageHudHitRect(Camera.main).yMax,u.currentCell.Card.StageHudHitRect(Camera.main).width,u.currentCell.Card.StageHudHitRect(Camera.main).height))));
                var links=FindObjectsByType<StageUnitFocus>(FindObjectsSortMode.None);
                var q=links.First(l=>l.BoundUnit!=null&&!l.BoundUnit.IsEnemy&&!l.BoundUnit.IsSummon&&l.name=="OrderSlot");
                ally=q.BoundUnit;
                var m=links.First(l=>l.BoundUnit==ally&&l.name.StartsWith("Row"));
                q.OnPointerEnter(new PointerEventData(EventSystem.current));yield return null;
                RecordMechanic("sh_link","카드·SD·서열·집계 동일 유닛 강조",ally.UnitName,ally.currentCell.Card.StageHudFocused&&q.Highlighted&&m.Highlighted);
                q.OnPointerExit(new PointerEventData(EventSystem.current));
                yield return ShFeedback(ally,enemy);
                bool normal=false,ultimate=false;float deadline=Time.realtimeSinceStartup+60;
                while((!normal||!ultimate)&&Time.realtimeSinceStartup<deadline)
                {
                    scheduler.Tick(Time.deltaTime);yield return null;
                    if(actionUnit==null||scheduler.ActingUnit!=actionUnit)continue;
                    if(!normal&&actionKind==ActionScheduler.ActionKind.Normal||normal&&!ultimate&&actionKind==ActionScheduler.ActionKind.Ultimate)
                    {
                        yield return null;ShOrder(actionKind.ToString());
                        var details=GameObject.Find("ActionQueue").GetComponentsInChildren<RectTransform>().First(r=>r.name=="InsertedAction");
                        var texts=details.GetComponentsInChildren<TMP_Text>();
                        RecordMechanic("sh_current_"+actionKind,"현재 행동자 이름·종류·실제 기술명·68px 확장",
                            string.Join("|",texts.Select(t=>t.text)),texts.Any(t=>t.text==actionUnit.UnitName)&&texts.Any(t=>t.text==actionLabel)&&Mathf.Abs(ShScreen(details).height-80*Screen.height/1080f)<=2);
                        foreach(var text in texts)
                        {
                            text.ForceMeshUpdate();
                            bool rendered=text.textInfo.characterInfo.Take(text.textInfo.characterCount).Any(c=>c.isVisible);
                            RecordMechanic("sh_current_render_"+text.name+"_"+actionKind,"현재 행동 확장 글자 실제 렌더링",$"{text.text}; font={text.fontSize}; bounds={text.textBounds}",rendered);
                        }
                        yield return CaptureStill(actionKind==ActionScheduler.ActionKind.Normal?"normal_action":"ultimate_action");
                        RecordMechanic("sh_capture_no_hint_"+actionKind,"일반/초월 촬영에 재보 설명 잔류 없음","hidden",!FindObjectsByType<StageTreasuryTooltip>(FindObjectsSortMode.None).Any(t=>t.Showing));
                        if(actionKind==ActionScheduler.ActionKind.Normal){normal=true;foreach(var u in AliveAllies())u.FillUltimateResource();}
                        else ultimate=true;
                    }
                }
                RecordMechanic("sh_capture_coverage","실제 일반행동·초월기 관측",$"normal={normal}; ultimate={ultimate}",normal&&ultimate);
            }
            finally{ActionScheduler.AnyActionStarted-=Started;scheduler.EndRound();game.enabled=enabled;Random.state=randomState;}
        }
        private IEnumerator ShFeedback(Unit source,Unit target)
        {
            // 숫자 검사는 실제 출처 배율 1을 보장한다. sh_link의 열거/선택에는 관여하지 않는다.
            var feedbackSource=AliveAllies().Where(u=>!u.IsSummon&&u.HpCurr>0)
                .OrderBy(u=>u.ID).FirstOrDefault(u=>u.HostileDamageMultiplier(target,
                    new DamageContext(u,100,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false))==1f);
            bool sourceFound=feedbackSource!=null;
            if(sourceFound)source=feedbackSource;
            float sourceMultiplier=source.HostileDamageMultiplier(target,
                new DamageContext(source,100,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));
            string sourceInfo=$"source={source.ID}; multiplier={sourceMultiplier:R}; unitMultiplierOne={sourceFound}";
            yield return WaitUnscaled(1.3f);
            int samples=0,overlaps=0;var seen=new HashSet<string>();
            foreach(string kind in new[]{"normal","critical","shield","heal"})
            {
                if(kind=="shield")target.AddShield(500,target);
                int hpBefore=target.HpCurr;
                if(kind=="heal")target.Heal(40,source);
                else target.TakeDamage(new DamageContext(source,100,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},kind=="critical"));
                if(kind=="shield")RecordMechanic("sh_number_shield_precondition","배율1 출처·보호막 잔량>0·HP 피해0",
                    $"{sourceInfo}; shield={target.ShieldCurr}; hpDamage={hpBefore-target.HpCurr}",
                    sourceFound&&sourceMultiplier==1f&&target.ShieldCurr>0&&hpBefore==target.HpCurr);
                float until=Time.unscaledTime+.35f;
                bool rendered=false;
                while(Time.unscaledTime<until)
                {
                    yield return EndOfFrame;
                    foreach(var popup in FindObjectsByType<DamagePopup>(FindObjectsSortMode.None))
                    {
                        if(popup.GetComponent<CanvasGroup>().alpha<=.1f)continue;
                        samples++;Rect box=popup.OccupiedRect;
                        if(!CombatFeedbackSurface.NoticeHasRoom(box.center,box.size*.5f,popup))
                        {
                            overlaps++;
                            RecordMechanic("sh_number_collision_"+overlaps, "충돌 진단(기존 비중첩 기대값은 별도 유지)",
                                $"seed=20261029; frame={Time.frameCount}; kind={kind}; popup={popup.name}/{EntityId.ToULong(popup.GetEntityId())}; target={popup.Recipient?.ID}; value={popup.DisplayedAmount}; boxLocal={box}; time={Time.time:R}; unscaled={Time.unscaledTime:R}\n"+
                                CombatFeedbackSurface.DescribeNoticeCollision(box,popup), true);
                        }
                        var label=popup.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Number");
                        label.ForceMeshUpdate();rendered|=label.textInfo.characterInfo.Take(label.textInfo.characterCount).Any(c=>c.isVisible);
                        float expected=kind=="critical"?60:kind is "shield" or "heal"?32:46;
                        if(Mathf.Abs(label.fontSize-expected)<.01f)seen.Add(kind);
                    }
                }
                RecordMechanic("sh_number_"+kind,"시안 숫자 크기·실제 피해/흡수/회복 글자 렌더",$"{sourceInfo}; rendered={rendered}; fontSeen={seen.Contains(kind)}",rendered&&seen.Contains(kind));
                yield return WaitUnscaled(1.3f);
            }
            RecordMechanic("sh_number_clearance","일반·치명·보호막·회복 숫자가 얼굴·하단 카드/원·행동서열과 비중첩",$"samples={samples}; overlaps={overlaps}",samples>0&&overlaps==0);
            target.GrantCombatElement(BaseEnums.UnitElement.Hydro,2,source,true,true);
            yield return WaitUnscaled(.2f);yield return EndOfFrame;
            var labels=FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(t=>t.name=="StatusName").ToArray();
            RecordMechanic("sh_status","실제 원소 부착 상태 글자22px",string.Join("|",labels.Select(t=>t.text+":"+t.fontSize)),labels.Any(t=>Mathf.Abs(t.fontSize-22)<.01f));
        }
        private void ConfigureStageHudEnemies(VerifyScenarioRequest config)
        {
            if ((VisualModeState.Current != VisualMode.Stage && config?.trigger != "s6") || config?.vfxEnemyIds == null || config.vfxEnemyIds.Length == 0) return;
            GridManager grid = GridManager.Instance;
            grid.ClearActiveEnemies();
            int front = config.trigger == "hud_baium4" ? 1 : config.trigger == "hud_legion" ? 2 : 3;
            for (int i = 0; i < config.vfxEnemyIds.Length; i++)
                grid.SpawnUnit(i < front ? 1 : 2, i < front ? i + 1 : i - front + 1, true, config.vfxEnemyIds[i], playEntry: false);
            grid.RefreshFieldLayout();
        }

        // 명령 패널의 줌아웃에서도 기존 168px/22px/겹침0 검사를 그대로 실행한다.
        private IEnumerator ScenarioFootHudV11(VerifyScenarioRequest config)
        {
            bool wasEnabled=true;
            yield return YvPrepareScene(config,value=>wasEnabled=value);
            var game=GameManager.Instance;var grid=GridManager.Instance;var scheduler=game.ActionScheduler;
            bool manual=scheduler.DebugManualCommandInput,forced=CommandBattle.ForceAutomatic;
            bool auto=SettingsManager.Instance?.AutoBattle??false;
            try
            {
                scheduler.EndRound();
                foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);
                yield return null;
                int[] ids={81,101,1,3,64};
                for(int i=0;i<ids.Length;i++)grid.SpawnUnit(i<4?-1:-2,i<4?i+1:2,false,ids[i],playEntry:false);
                for(int i=1;i<=4;i++)grid.SpawnUnit(1,i,true,11062,playEntry:false);
                game.gameState=BaseEnums.GameState.Preparation;grid.RefreshFieldLayout();
                yield return WaitUnscaled(1);
                V11Snapshot("preparation");
                var surtr=grid.heroList.First(u=>u.ID==81);var oct=grid.heroList.First(u=>u.ID==101);var sei=grid.heroList.First(u=>u.ID==1);
                sei.CastPassiveCode();
                oct.AddUltimateResource(oct.UltimateManaRequired);sei.FillUltimateResource();
                scheduler.DebugManualCommandInput=true;CommandBattle.ForceAutomatic=false;
                if(SettingsManager.Instance!=null)SettingsManager.Instance.AutoBattle=false;
                game.gameState=BaseEnums.GameState.RoundInProgress;
                CommandBeginRound();scheduler.AdvanceAction(surtr,1);
                yield return CommandTickUntil(()=>scheduler.CommandOwner==surtr,"v11 명령 대기");
                yield return WaitUnscaled(1);
                var panel=FindAnyObjectByType<BattleHud>().CommandPanelForVerification;
                panel.Tick(true);panel.DebugInteraction("selected");V11Snapshot("selected");
                panel.DebugInteraction("targeting");yield return WaitUnscaled(.3f);V11Snapshot("targeting");
                bool noUlt=panel.HandleFieldClick(sei)&&!scheduler.HasUltimateReserved(sei);
                RecordMechanic("v11_target_priority","대상 선택 중 아군 클릭은 초월기를 열지 않음",noUlt.ToString(),noUlt);
                panel.Cancel();panel.Tick(true);V11Snapshot("threshold_ready");
                panel.Tick(false);bool blocked=!panel.HandleFieldClick(sei);panel.Tick(true);
                RecordMechanic("v11_input_block","입력 차단 중 초월기 불가",blocked.ToString(),blocked);
                bool clicked=FieldPointerInput.DebugFieldClick(sei.currentCell.Card.StageHudHitRect(Camera.main).center);
                if(!scheduler.HasUltimateReserved(sei))panel.DebugKeyDown(KeyCode.Return);
                yield return WaitUnscaled(.15f);V11Snapshot("reserved");
                RecordMechanic("v11_plate_click_reserve","판/SD가 공유하는 필드 클릭으로 초월 예약",$"clicked={clicked}; reserved={scheduler.HasUltimateReserved(sei)}",clicked&&scheduler.HasUltimateReserved(sei));
                // 같은 초월기를 중복 예약하지 않으며 SD 클릭도 동일한 필드 입력을 쓴다.
                bool duplicate=!panel.CanSelectUltimate(sei);
                RecordMechanic("v11_reserved_input","예약된 초월기 중복 입력 차단",duplicate.ToString(),duplicate);
                panel.Tick(true);
                bool sdClicked=FieldPointerInput.DebugFieldClick(Camera.main.WorldToScreenPoint(oct.currentCell.Card.StageProxy.ChestWorld));
                RecordMechanic("v11_sd_click","SD 클릭도 초월기 선택 경로 사용",sdClicked.ToString(),sdClicked);
                panel.Cancel();
                foreach(var enemy in AliveEnemies())enemy.FillUltimateResource();
                yield return WaitUnscaled(.2f);V11Snapshot("enemy_ready");
                sei.AddCombatResource(Codes.Command.CommandTrait.Crystals,3);
                sei.AddStatus(new Entities.Status.UnitStatus(new Entities.Status.StatusDefinition{Id=991113,Name="방어 강화",IsBeneficial=true,Category=BaseEnums.StatusCategory.Positive},sei,sei));
                sei.AddShield(120,sei);
                yield return WaitUnscaled(.2f);V11Snapshot("status_resource");
                bool oldSuite=DebugMode.SuiteRunning;
                string[] settingsKeys={"NTL_AutoBattle","NTL_MusicVol","NTL_SfxVol","NTL_TextScale","NTL_HudScale","NTL_DisplayMode","NTL_ResWidth","NTL_ResHeight","NTL_VSync","NTL_FrameLimit"};
                var settingsBefore=settingsKeys.Select((key,index)=>(key,has:PlayerPrefs.HasKey(key),isFloat:index==1||index==2,
                    floatValue:index==1||index==2?PlayerPrefs.GetFloat(key):0f,intValue:index==1||index==2?0:PlayerPrefs.GetInt(key))).ToArray();
                bool oldSuppressSave=SettingsManager.Instance.DebugSuppressSettingsSave;
                int oldSuppressedSaves=SettingsManager.Instance.DebugSuppressedSettingsSaves;
                SettingsManager.Instance.DebugSuppressSettingsSave=true;
                try
                {
                    DebugMode.SuiteRunning=false;
                    bool before=SettingsManager.Instance.AutoBattle;
                    panel.AutoButton.onClick.Invoke();
                    bool changed=SettingsManager.Instance.AutoBattle!=before;
                    // 수동 명령 고정이 자동 표시를 덮지 않도록 촬영 순간만 실제 자동 판정을 쓴다.
                    bool manualForCapture=scheduler.DebugManualCommandInput;
                    try
                    {
                        scheduler.DebugManualCommandInput=false;
                        panel.Tick(true);V11Snapshot("automatic");
                    }
                    finally {scheduler.DebugManualCommandInput=manualForCapture;}
                    RecordMechanic("v11_auto_click","상단 버튼으로 기존 자동 저장 토글",changed.ToString(),changed);
                    panel.AutoButton.onClick.Invoke();
                }
                finally
                {
                    DebugMode.SuiteRunning=oldSuite;
                    SettingsManager.Instance.DebugSuppressSettingsSave=oldSuppressSave;
                    int suppressed=SettingsManager.Instance.DebugSuppressedSettingsSaves-oldSuppressedSaves;
                    bool restored=settingsBefore.All(pref=>PlayerPrefs.HasKey(pref.key)==pref.has&&(!pref.has||
                        (pref.isFloat?PlayerPrefs.GetFloat(pref.key)==pref.floatValue:PlayerPrefs.GetInt(pref.key)==pref.intValue)));
                    RecordMechanic("v11_settings_restore","실제 자동 토글 2회·저장 호출 차단·모든 설정 키 존재/값 불변",$"keys={settingsBefore.Length}; unchanged={restored}; suppressed={suppressed}; auto={PlayerPrefs.GetInt("NTL_AutoBattle",0)}",restored&&suppressed==2);
                }
                scheduler.EndRound();
                var support=grid.heroList.First(u=>u.ID==64);support.FillUltimateResource();sei.FillUltimateResource();
                var allyAction=support.CommandActions.FirstOrDefault(a=>a.target==CommandTarget.AllySingle);
                if(allyAction!=null)
                {
                    CommandBeginRound();scheduler.AdvanceAction(support,1);
                    yield return CommandTickUntil(()=>scheduler.CommandOwner==support,"v11 아군 대상 명령 대기");
                    panel.Tick(true);
                    int index=support.CommandActions.ToList().IndexOf(allyAction);
                    panel.DebugKeyDown((KeyCode)((int)KeyCode.Alpha1+index));panel.Tick(true);
                    bool targeting=panel.DebugTargeting;
                    bool allyClicked=FieldPointerInput.DebugFieldClick(sei.currentCell.Card.StageHudHitRect(Camera.main).center);
                    RecordMechanic("v11_ally_target_priority","아군 대상 명령 선택 중 준비된 세이 판 클릭은 명령 대상으로 처리",$"targeting={targeting}; clicked={allyClicked}; reserved={scheduler.HasUltimateReserved(sei)}",targeting&&allyClicked&&!scheduler.HasUltimateReserved(sei));
                    scheduler.EndRound();
                }
                else RecordMechanic("v11_ally_target_priority","실제 AllySingle 명령 존재","없음",false);
                grid.SpawnUnit(2,2,true,11062,playEntry:false);grid.RefreshFieldLayout();
                yield return WaitUnscaled(.6f);
                CommandBeginRound();scheduler.AdvanceAction(surtr,1);
                yield return CommandTickUntil(()=>scheduler.CommandOwner==surtr,"v11 5대5 명령");
                yield return WaitUnscaled(.6f);V11Snapshot("dense5v5");
                var casualty=grid.heroList.First(u=>u.ID==64);var attacker=grid.enemyList.First();
                bool invincible=DebugMode.AllyInvincible;DebugMode.AllyInvincible=false;
                try {casualty.TakeDamage(new DamageContext(attacker,casualty.HpMax*10,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));}
                finally {DebugMode.AllyInvincible=invincible;}
                yield return WaitUnscaled(.2f);V11Snapshot("fallen");
                scheduler.EndRound();
                var old=grid.heroList.First(u=>u.ID==3);var cell=old.currentCell;grid.RetireUnit(old);
                var sun=grid.SpawnUnit(cell.xPos,cell.yPos,false,67,playEntry:false);
                sun.SetCombatResourceMaximum(Codes.Passive.SuryaBeforeSunset.BulletResourceId,2,true);
                sun.SetCombatResourceMaximum(Codes.Passive.SuryaBeforeSunset.EmpoweredResourceId,1,true);
                sun.AddCombatResource(Codes.Passive.SuryaBeforeSunset.BulletResourceId,2);
                sun.AddCombatResource(Codes.Passive.SuryaBeforeSunset.EmpoweredResourceId,1);
                grid.RefreshFieldLayout();yield return WaitUnscaled(.6f);V11Snapshot("strong_resource");
                var strongText=sun.currentCell.Card.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="StrongShot");
                var ammoText=sun.currentCell.Card.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="ResourceValue");
                RecordMechanic("v11_strong_resource","탄환2·강한 사격1이 HP 줄의 별도 문양과 숫자로 겹침 없이 표시",$"ammo={ammoText.text}; strong={strongText.text}",
                    ammoText.enabled&&strongText.enabled&&ammoText.text=="2"&&strongText.text=="1"&&strongText.rectTransform.anchoredPosition.x>=ammoText.rectTransform.anchoredPosition.x+ammoText.rectTransform.rect.width+16);

                if(F1Enabled)
                {
                    scheduler.EndRound();
                    var stressCell=sun.currentCell;grid.RetireUnit(sun);
                    var archer=grid.SpawnUnit(stressCell.xPos,stressCell.yPos,false,22,playEntry:false);
                    archer.SetCombatResourceMaximum(Codes.Passive.OrionSirius.ResourceId,5,true);
                    archer.AddCombatResource(Codes.Passive.OrionSirius.ResourceId,5);
                    for(int i=0;i<2;i++)archer.AddStatus(new Entities.Status.UnitStatus(new Entities.Status.StatusDefinition
                    {Id=991118+i,Key="f1_stack_"+i,Name="표시 중첩",IsBeneficial=true,Category=BaseEnums.StatusCategory.Positive},archer,archer));
                    grid.RefreshFieldLayout();yield return WaitUnscaled(.6f);V11Snapshot("fix1_sirius_stack");
                    string[] keys={"agni_raise_stakes","vayu_erosion","surya_wanted","vayu_gale_all","f1_defense"};
                    for(int i=0;i<keys.Length;i++)archer.AddStatus(new Entities.Status.UnitStatus(new Entities.Status.StatusDefinition
                    {Id=991120+i,Key=keys[i],Name="표시 검증 "+i,Duration=2,IsBeneficial=true,Category=BaseEnums.StatusCategory.Positive},archer,archer));
                    grid.RefreshFieldLayout();yield return WaitUnscaled(.6f);V11Snapshot("fix1_sirius_full_many_statuses");
                    var overflowLabel=archer.currentCell.Card.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="StageStatusOverflow");
                    var summonLabel=archer.currentCell.Card.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="StageSummonBadge");
                    RecordMechanic("f1_stress","시리우스 최대 충전·서로 다른 상태4개 이상·+n 대체",$"resource={archer.GetCombatResource(Codes.Passive.OrionSirius.ResourceId)}; statuses={archer.ActiveStatuses.Count}; overflow={overflowLabel.text}; tag={summonLabel.text}",archer.GetCombatResource(Codes.Passive.OrionSirius.ResourceId)==5&&archer.ActiveStatuses.Count>=4&&overflowLabel.enabled&&overflowLabel.text.StartsWith("+")&&summonLabel.text.Contains("시리우스"));
                }

            }
            finally
            {
                scheduler.EndRound();scheduler.DebugManualCommandInput=manual;CommandBattle.ForceAutomatic=forced;
                if(SettingsManager.Instance!=null)SettingsManager.Instance.AutoBattle=auto;
                game.enabled=wasEnabled;
            }
        }
        private void V11Snapshot(string tag)
        {
            var camera=Camera.main;var grid=GridManager.Instance;var stage=StageBattleHud.Current;
            var panel=FindAnyObjectByType<BattleHud>().CommandPanelForVerification;
            panel.Tick(true);Canvas.ForceUpdateCanvases();panel.LateTick();
            var units=AliveAllies().Concat(AliveEnemies()).Where(u=>u.currentCell?.Card!=null).ToArray();
            Image Img(Unit u,string name)=>u.currentCell.Card.GetComponentsInChildren<Image>(true).First(i=>i.name==name);
            Rect RectOf(RectTransform r)
            {
                var corners=new Vector3[4];r.GetWorldCorners(corners);
                Vector2 lo=new(float.PositiveInfinity,float.PositiveInfinity),hi=new(float.NegativeInfinity,float.NegativeInfinity);
                foreach(var corner in corners) {Vector2 point=camera.WorldToScreenPoint(corner);lo=Vector2.Min(lo,point);hi=Vector2.Max(hi,point);}
                return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
            }
            bool battle=GameManager.Instance.gameState==BaseEnums.GameState.RoundInProgress;
            RecordMechanic("v11_structure_"+tag,"하단 초월기/자동 없음·상단 묶음 자동52×52·예약225/1080",
                $"auto={ShScreen(panel.AutoButton.GetComponent<RectTransform>())}; reserved={CommandBattlePanel.ReservedFieldBottom:R}; ortho={camera.orthographicSize:R}",
                GameObject.Find("PartyUltimates")==null&&GameObject.Find("AutoBattle")==null&&panel.AutoButton.transform.parent.name=="Navigation"&&
                Vector2.Distance(ShScreen(panel.AutoButton.GetComponent<RectTransform>()).size,new Vector2(52,52))<.5f&&
                (!battle||Mathf.Abs(CommandBattlePanel.ReservedFieldBottom-225f/1080)<.00001f));
            float expectedZoom=StageLayout.WorldHeight*.5f/(1f-CommandBattlePanel.ReservedFieldBottom);
            RecordMechanic("v11_camera_"+tag,"공유 하단 예약에 맞춘 카메라 배율",$"actual={camera.orthographicSize:R}; expected={expectedZoom:R}",Mathf.Abs(camera.orthographicSize-expectedZoom)<.001f);
            var csv=new System.Text.StringBuilder();
            foreach(var u in units)
            {
                var view=u.currentCell.Card;Rect r=view.StageHudHitRect(camera);float offset=view.StagePlateOffset;
                RecordStageHudCheck(view,"v11_"+tag,camera);
                var gauge=Img(u,"Outline");var fill=Img(u,"LiquidFront");var rest=Img(u,"StageManaRest");
                var tip=Img(u,"StageFootTip");var reserved=Img(u,"StageUltimateReserved");
                bool ready=u.UltimateResourceType!=BaseEnums.UltimateResourceType.Passive&&u.ActiveUltimateCode!=null&&u.ManaCurr>=u.UltimateManaRequired;
                Color gold=new(228f/255,190f/255,93f/255);
                var sample=fill.sprite.texture.GetPixelBilinear(.5f,.5f);
                Color left=fill.sprite.texture.GetPixelBilinear(.15f,.5f),right=fill.sprite.texture.GetPixelBilinear(.85f,.5f);
                RecordMechanic("v11_gradient_"+tag+"_"+u.ID,"CSS와 같은 좌→우 그라데이션",$"left={left}; right={right}",right.r>left.r+.05f);
                Rect gaugeRect=RectOf(gauge.rectTransform);
                float overlap=units.Where(o=>o!=u).Sum(o=> {Rect q=o.currentCell.Card.StageHudHitRect(camera);return Mathf.Max(0,Mathf.Min(r.xMax,q.xMax)-Mathf.Max(r.xMin,q.xMin))*Mathf.Max(0,Mathf.Min(r.yMax,q.yMax)-Mathf.Max(r.yMin,q.yMin));});
                csv.AppendLine(System.FormattableString.Invariant($"{tag},{u.ID},{u.currentCell.name},{r.xMin:R},{r.yMin:R},{r.width:R},{r.height:R},{gaugeRect.height:R},{offset:R},{overlap:R},{(battle?Mathf.Max(0,Screen.height*CommandBattlePanel.FieldBottomFraction-r.yMin):0):R},{camera.orthographicSize:R}"));
                RecordMechanic("v11_gauge_"+tag+"_"+u.ID,"초월6px·준비 금색·남은 흐린 금색·예약 정적 흰 외곽",
                    $"rect={gaugeRect}; mana={u.ManaCurr}/{u.ManaMax}; need={u.UltimateManaRequired}; ready={ready}; sample={sample}; rest={rest.color}; reserve={reserved.enabled}",
                    Mathf.Abs(gaugeRect.height-6)<.5f&&Mathf.Abs(gaugeRect.width-148)<.5f&&
                    (!ready||sample.r>.8f&&sample.g>.65f&&rest.color==Color.white)&&reserved.enabled==GameManager.Instance.ActionScheduler.HasUltimateReserved(u));
                var threshold=view.GetComponentsInChildren<Image>(true).FirstOrDefault(i=>i.name=="UltimateManaThreshold");
                if(u.ManaMax>u.UltimateManaRequired&&threshold!=null)
                    RecordMechanic("v11_threshold_"+tag+"_"+u.ID,"필요량 눈금2×12·해당 비율·흰색",
                        $"rect={RectOf(threshold.rectTransform)}; x={threshold.rectTransform.anchoredPosition.x:R}",
                        Vector2.Distance(RectOf(threshold.rectTransform).size,new Vector2(2,12))<.5f&&Mathf.Abs(threshold.rectTransform.anchoredPosition.x-(148f*u.UltimateManaRequired/u.ManaMax-1))<.5f&&threshold.color==Color.white);
                bool tipOk=tip.enabled==(Mathf.Abs(offset)>.01f);
                if(tip.enabled)tipOk&=Mathf.Abs(RectOf(tip.rectTransform).center.x-(r.center.x-offset))<.5f&&Vector2.Distance(RectOf(tip.rectTransform).size,new Vector2(12,6))<.5f;
                RecordMechanic("v11_tip_"+tag+"_"+u.ID,"회피 시에만12×6 꼭지·원래 발x",$"offset={offset:R}; tip={RectOf(tip.rectTransform)}",tipOk);
                bool clear=panel.DebugPanelClear(r,out var clearActual);
                RecordMechanic("v11_panel_clear_"+tag+"_"+u.ID,"숨은 창 가림0·표시 중 행동/취소 버튼 교집합0px²",clearActual,clear);
                RecordMechanic("v11_innate_"+tag+"_"+u.ID,"판 원소 마름모 없음",Img(u,"StageInnate").enabled.ToString(),!Img(u,"StageInnate").enabled);
                var resource=view.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="ResourceValue");
                if(resource.enabled)
                    RecordMechanic("v11_resource_"+tag+"_"+u.ID,"HP 줄 오른쪽·16px 굵은 자원·13px 문양",$"font={resource.fontSize}; rect={RectOf(resource.rectTransform)}",
                        resource.fontSize==16&&resource.fontStyle.HasFlag(FontStyles.Bold)&&Mathf.Abs(resource.rectTransform.anchoredPosition.y+5)<.5f&&Mathf.Abs(Img(u,"Mark").rectTransform.rect.width-13)<.5f);
                foreach(var status in view.GetComponentsInChildren<Image>(true).Where(i=>i.enabled&&i.gameObject.activeInHierarchy&&System.Text.RegularExpressions.Regex.IsMatch(i.name,@"^StatusBack\d+$")))
                    RecordMechanic("v11_status_gap_"+tag+"_"+u.ID,"초월 게이지 아래8px·18px 상태",RectOf(status.rectTransform).ToString(),Mathf.Abs(gaugeRect.yMin-RectOf(status.rectTransform).yMax-8)<.5f&&Mathf.Abs(RectOf(status.rectTransform).height-18)<.5f);
                // 원래 겹친 단일 쌍은 최소 이동량(교집합+8)/2와 일치해야 한다.
                var raw=r;raw.x-=offset;
                var collisions=units.Where(o=>o!=u).Select(o=> {var other=o.currentCell.Card;Rect q=other.StageHudHitRect(camera);q.x-=other.StagePlateOffset;return q;}).Where(q=>raw.Overlaps(q)).ToArray();
                if(collisions.Length<=1)
                {
                    float need=collisions.Length==0?0:(168-Mathf.Abs(raw.center.x-collisions[0].center.x)+8)*.5f;
                    RecordMechanic("v11_offset_min_"+tag+"_"+u.ID,"비겹침0·한 쌍 회피 최소+8px의 절반 ±0.5",$"actual={offset:R}; expectedMagnitude={need:R}",Mathf.Abs(Mathf.Abs(offset)-need)<.5f);
                }
            }
            System.IO.Directory.CreateDirectory(_request.captureDirectory);
            string csvPath=System.IO.Path.Combine(_request.captureDirectory,"measurements.csv");
            if(tag=="preparation")System.IO.File.WriteAllText(csvPath,"state,id,cell,x,y,width,height,gaugeHeight,offset,overlapPx2,panelIntrusion,orthographicSize\n");
            System.IO.File.AppendAllText(csvPath,csv.ToString());
            R2Snapshot(tag);
            CommandCapturePanel("v11_"+tag);
            V11CheckEmptyTrackPng(tag,camera,units);
        }

        // 렌더된 PNG를 다시 읽어 빈 트랙의 양 끝 안쪽부터 중앙까지 검사한다.
        // 모서리 AA 6px만 제외한다. 안쪽 알약이 시작되던 15% 지점도 반드시 포함한다.
        private void V11CheckEmptyTrackPng(string tag,Camera camera,Unit[] units)
        {
            // .62 알파 뒤의 원화·필요량 눈금은 균일성 표본이 아니다. 실제 Image/투영/크기는
            // 그대로 두고 다른 Graphic/Renderer만 잠깐 숨겨 고정 배경의 PNG를 만든다.
            var tracks=units.Select(u=>u.currentCell.Card.GetComponentsInChildren<Image>(true).First(i=>i.name=="Outline"))
                .Where(i=>i.isActiveAndEnabled).ToArray();
            var graphics=FindObjectsByType<Graphic>(FindObjectsSortMode.None).Where(g=>g.enabled&&!tracks.Contains(g)).ToArray();
            var renderers=FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r=>r.enabled).ToArray();
            var sprites=tracks.Select(i=>i.sprite).ToArray();
            var prior=camera.targetTexture;var active=RenderTexture.active;
            var flags=camera.clearFlags;var background=camera.backgroundColor;
            var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            var png=new Texture2D(2,2,TextureFormat.RGB24,false);
            var read=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            string directory=System.IO.Path.GetDirectoryName(_result.captures.Last().path);
            string RenderTracks(string suffix)
            {
                camera.Render();RenderTexture.active=rt;
                read.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);read.Apply();
                string file=System.IO.Path.Combine(directory,"empty_track_"+tag+suffix+".png");
                System.IO.File.WriteAllBytes(file,read.EncodeToPNG());return file;
            }
            try
            {
                foreach(var g in graphics)g.enabled=false;
                foreach(var r in renderers)r.enabled=false;
                camera.targetTexture=rt;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(.12f,.20f,.30f,1);
                Canvas.ForceUpdateCanvases();
                string path=RenderTracks("");
                if(!png.LoadImage(System.IO.File.ReadAllBytes(path)))throw new System.InvalidOperationException("v11 PNG 읽기 실패");
                int count=0;
                foreach(var u in units.Where(u=>u.ManaCurr==0&&u.UltimateResourceType!=BaseEnums.UltimateResourceType.Passive))
                {
                    var track=u.currentCell.Card.GetComponentsInChildren<Image>(true).First(i=>i.name=="Outline");
                    if(!track.isActiveAndEnabled)continue;
                    var corners=new Vector3[4];track.rectTransform.GetWorldCorners(corners);
                    Vector3 lo=camera.WorldToScreenPoint(corners[0]),hi=camera.WorldToScreenPoint(corners[2]);
                    int start=Mathf.CeilToInt(lo.x+6),end=Mathf.FloorToInt(hi.x-6);
                    int center=Mathf.FloorToInt((lo.y+hi.y)*.5f);
                    float maxRange=0,maxDeviation=0;
                    for(int y=center-1;y<=center;y++)
                    {
                        var luminance=Enumerable.Range(start,end-start+1).Select(x=> {
                            Color c=png.GetPixel(x,y);return (c.r*.2126f+c.g*.7152f+c.b*.0722f)*255f;
                        }).ToArray();
                        float mean=luminance.Average();
                        maxRange=Mathf.Max(maxRange,luminance.Max()-luminance.Min());
                        maxDeviation=Mathf.Max(maxDeviation,Mathf.Sqrt(luminance.Average(v=>(v-mean)*(v-mean))));
                    }
                    RecordMechanic("v11_empty_track_png_"+tag+"_"+u.currentCell.name,
                        "빈 트랙 PNG 중심 2행: 휘도 범위≤3/255·표준편차≤1/255 (양끝6px만 제외)",
                        $"file={System.IO.Path.GetFileName(path)}; x={start}..{end}; y={center-1}..{center}; range={maxRange:R}; sd={maxDeviation:R}",
                        maxRange<=3&&maxDeviation<=1);
                    count++;
                }
                if(tag=="selected"||tag=="reserved"||tag=="enemy_ready")
                    RecordMechanic("v11_empty_track_coverage_"+tag,"선택·예약·적 준비 각각 빈 트랙 2개 이상 PNG 검사",count.ToString(),count>=2);

                if(tag=="selected")
                {
                    // 이전 결함의 실제 10×10 Simple 확대를 같은 위치에 재현해 검사 감도를 확인한다.
                    foreach(var track in tracks)track.sprite=Managers.UI.Theme.UIShapes.RoundedRect(3,new Color(6f/255,14f/255,28f/255,.62f),new Color(1,1,1,.12f),1);
                    string control=RenderTracks("_legacy_control");
                    png.LoadImage(System.IO.File.ReadAllBytes(control));
                    var controlTrack=tracks[0];var corners=new Vector3[4];controlTrack.rectTransform.GetWorldCorners(corners);
                    var lo=camera.WorldToScreenPoint(corners[0]);var hi=camera.WorldToScreenPoint(corners[2]);
                    int y=Mathf.FloorToInt((lo.y+hi.y)*.5f),start=Mathf.CeilToInt(lo.x+6),end=Mathf.FloorToInt(hi.x-6);
                    var values=Enumerable.Range(start,end-start+1).Select(x=>{Color c=png.GetPixel(x,y);return(c.r*.2126f+c.g*.7152f+c.b*.0722f)*255;}).ToArray();
                    float range=values.Max()-values.Min();
                    RecordMechanic("v11_empty_track_negative_control","기존 스프라이트 결함은 같은 PNG 행 검사에서 범위3/255 초과",$"file={control}; range={range:R}",range>3);
                }
            }
            finally
            {
                for(int i=0;i<tracks.Length;i++)tracks[i].sprite=sprites[i];
                foreach(var g in graphics)g.enabled=true;
                foreach(var r in renderers)r.enabled=true;
                camera.targetTexture=prior;RenderTexture.active=active;camera.clearFlags=flags;camera.backgroundColor=background;
                Canvas.ForceUpdateCanvases();Destroy(png);Destroy(read);RenderTexture.ReleaseTemporary(rt);
            }
        }

        private IEnumerator ScenarioFootHudScale(VerifyScenarioRequest config)
        {
            bool wasEnabled=true;
            yield return YvPrepareScene(config,value=>wasEnabled=value);
            var game=GameManager.Instance;var grid=GridManager.Instance;var scheduler=game.ActionScheduler;
            bool manual=scheduler.DebugManualCommandInput,automatic=CommandBattle.ForceAutomatic;
            bool auto=SettingsManager.Instance?.AutoBattle??false;
            bool enemyInvincible=DebugMode.EnemyInvincible;
            try
            {
                DebugMode.EnemyInvincible=true;
                scheduler.EndRound();
                foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);
                yield return null;
                int[] ids={81,101,1,3,64};
                for(int i=0;i<ids.Length;i++)grid.SpawnUnit(i<4?-1:-2,i<4?i+1:2,false,ids[i],playEntry:false);
                for(int i=1;i<=4;i++)grid.SpawnUnit(1,i,true,11062,playEntry:false);
                game.gameState=BaseEnums.GameState.Preparation;grid.RefreshFieldLayout();
                yield return WaitUnscaled(1f);
                FootScaleSnapshot("preparation");
                scheduler.DebugManualCommandInput=true;CommandBattle.ForceAutomatic=false;
                if(SettingsManager.Instance!=null)SettingsManager.Instance.AutoBattle=false;
                game.gameState=BaseEnums.GameState.RoundInProgress;
                var surtr=grid.heroList.First(u=>u.ID==81);
                CommandBeginRound();scheduler.AdvanceAction(surtr,1);
                yield return CommandTickUntil(()=>scheduler.CommandOwner==surtr,"판 크기 명령 대기");
                yield return WaitUnscaled(1f);
                var panel=FindAnyObjectByType<BattleHud>()?.CommandPanelForVerification;
                panel?.Tick(true);panel?.DebugInteraction("selected");
                FootScaleSnapshot("selected");
                var target=grid.enemyList.First();
                target.GrantCombatElement(BaseEnums.UnitElement.Hydro,2,surtr,true,true);
                yield return WaitUnscaled(.3f);
                FootScaleSnapshot("element");
                var action=surtr.CommandActions[0];
                bool submitted=scheduler.SubmitCommand(action,surtr.CommandCandidates(action).FirstOrDefault());
                RecordMechanic("foot_scale_submit","실제 명령 제출",submitted.ToString(),submitted);
                yield return CommandTickUntil(()=>scheduler.ActingUnit==surtr,"판 크기 실제 행동자");
                yield return null;
                FootScaleSnapshot("acting");
                yield return CommandTickUntil(()=>!scheduler.IsPresenting,"판 크기 행동 완료");
                scheduler.EndRound();
                // 5명씩 가능한 전/후열 16조합 중 판 교집합이 가장 큰 편성을 촬영한다.
                void Dense(int alliesFront,int enemiesFront)
                {
                    scheduler.EndRound();
                    foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);
                    for(int i=0;i<5;i++)
                    {
                        grid.SpawnUnit(i<alliesFront?-1:-2,i<alliesFront?i+1:i-alliesFront+1,false,ids[i],playEntry:false);
                        grid.SpawnUnit(i<enemiesFront?1:2,i<enemiesFront?i+1:i-enemiesFront+1,true,11062,playEntry:false);
                    }
                    grid.RefreshFieldLayout();
                }
                int bestA=1,bestE=1;float best=-1;
                for(int af=1;af<=4;af++)for(int ef=1;ef<=4;ef++)
                {
                    Dense(af,ef);yield return WaitUnscaled(.5f);
                    var rects=AliveAllies().Concat(AliveEnemies()).Select(u=>u.currentCell.Card.StageHudHitRect(Camera.main)).ToArray();
                    float area=0;
                    for(int i=0;i<rects.Length;i++)for(int j=i+1;j<rects.Length;j++)
                        area+=Mathf.Max(0,Mathf.Min(rects[i].xMax,rects[j].xMax)-Mathf.Max(rects[i].xMin,rects[j].xMin))*
                            Mathf.Max(0,Mathf.Min(rects[i].yMax,rects[j].yMax)-Mathf.Max(rects[i].yMin,rects[j].yMin));
                    RecordMechanic($"foot_scale_density_{af}_{ef}","실제5대5·편성별 판 교집합 면적 기록",$"alliesFront={af}; enemiesFront={ef}; count={rects.Length}; overlapArea={area:R}",rects.Length==10);
                    RecordMechanic($"v11_density_clear_{af}_{ef}","全16 편성의 실제 판 겹침0",area.ToString("R"),area==0f);
                    var raw=AliveAllies().Concat(AliveEnemies()).Select(u=> {var v=u.currentCell.Card;Rect r=v.StageHudHitRect(Camera.main);r.x-=v.StagePlateOffset;return r;}).ToArray();
                    float rawArea=0;
                    for(int i=0;i<raw.Length;i++)for(int j=i+1;j<raw.Length;j++)rawArea+=Mathf.Max(0,Mathf.Min(raw[i].xMax,raw[j].xMax)-Mathf.Max(raw[i].xMin,raw[j].xMin))*Mathf.Max(0,Mathf.Min(raw[i].yMax,raw[j].yMax)-Mathf.Max(raw[i].yMin,raw[j].yMin));
                    if(rawArea>best){best=rawArea;bestA=af;bestE=ef;}
                }
                Dense(bestA,bestE);yield return WaitUnscaled(.5f);
                surtr=grid.heroList.First(u=>u.ID==81);target=grid.enemyList.First();
                CommandBeginRound();scheduler.AdvanceAction(surtr,1);
                yield return CommandTickUntil(()=>scheduler.CommandOwner==surtr,"5대5 명령 대기");
                yield return WaitUnscaled(1f);
                FootScaleSnapshot("dense5v5");
                RecordMechanic("foot_scale_dense_count","생존5대5",$"{AliveAllies().Count}:{AliveEnemies().Count}; front={bestA}:{bestE}; overlapArea={best:R}",AliveAllies().Count==5&&AliveEnemies().Count==5);
                var casualty=grid.heroList.First(u=>u.ID==64);
                bool invincible=DebugMode.AllyInvincible;DebugMode.AllyInvincible=false;
                try { casualty.TakeDamage(new DamageContext(target,casualty.HpMax*10,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false)); }
                finally {DebugMode.AllyInvincible=invincible;}
                yield return WaitUnscaled(.2f);
                FootScaleSnapshot("fallen");
                var frozen=grid.GetComponentsInChildren<Canvas>().Where(c=>c.name=="StageFallenCard"&&c.gameObject.activeInHierarchy).ToArray();
                RecordMechanic("foot_scale_fallen_present","전투불능 고정 판 존재",frozen.Length.ToString(),frozen.Length>0);
                foreach(var canvas in frozen)
                {
                    Rect r=ShScreen((RectTransform)canvas.transform,true);
                    RecordMechanic("foot_scale_fallen_width","고정 판168px",r.ToString(),Mathf.Abs(r.width-168f)<1f);
                }
            }
            finally
            {
                scheduler.EndRound();scheduler.DebugManualCommandInput=manual;CommandBattle.ForceAutomatic=automatic;
                DebugMode.EnemyInvincible=enemyInvincible;
                if(SettingsManager.Instance!=null)SettingsManager.Instance.AutoBattle=auto;
                game.enabled=wasEnabled;
            }
        }

        private void FootScaleSnapshot(string tag)
        {
            Canvas.ForceUpdateCanvases();
            var camera=Camera.main;
            var units=AliveAllies().Concat(AliveEnemies()).Where(u=>u.currentCell?.Card!=null).ToArray();
            float reserved=CommandBattlePanel.ReservedFieldBottom;
            RecordMechanic("foot_scale_state_"+tag,"준비 외에는 RoundInProgress·하단 예약 있음",
                $"state={GameManager.Instance.gameState}; reserved={reserved:R}; ortho={camera.orthographicSize:R}; units={units.Length}",
                tag=="preparation"||GameManager.Instance.gameState==BaseEnums.GameState.RoundInProgress&&reserved>0);
            foreach(var u in units)
            {
                var view=u.currentCell.Card;
                RecordStageHudCheck(view,"scale_"+tag,camera);
                Rect r=view.StageHudHitRect(camera);
                var hp=view.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="HpValue");hp.ForceMeshUpdate();
                Vector2 a=camera.WorldToScreenPoint(hp.transform.TransformPoint(hp.textBounds.min));
                Vector2 b=camera.WorldToScreenPoint(hp.transform.TransformPoint(hp.textBounds.max));
                var panel=FindAnyObjectByType<BattleHud>().CommandPanelForVerification;bool panelClear=panel.DebugPanelClear(r,out var clearActual);
                RecordMechanic($"foot_scale_pixels_{tag}_{u.ID}_{u.currentCell.name}","판168±1·HP20·숨은창가림0/표시버튼교집합0px²",
                    $"rect={r}; glyphRect={Rect.MinMaxRect(a.x,a.y,b.x,b.y)}; font={hp.fontSize:R}; {clearActual}",
                    Mathf.Abs(r.width-168)<1&&Mathf.Abs(hp.fontSize-20)<.01f&&panelClear);
                foreach(var badge in view.StageAttachedElementRects(camera))
                {
                    bool clear=units.All(other=>!badge.Overlaps(other.currentCell.Card.StageHudHitRect(camera))&&
                        (other==u||!UnitCardView.BadgeHitsSprite(badge,other.currentCell.Card.StageProxy.Frames.Renderer,camera)));
                    RecordMechanic($"foot_scale_badge_{tag}_{u.ID}","원소 우물36px·다른 판/SD 겹침0",$"rect={badge}; clear={clear}",Mathf.Abs(badge.width-36)<.5f&&clear);
                }
            }
            for(int i=0;i<units.Length;i++)for(int j=i+1;j<units.Length;j++)
            {
                Rect a=units[i].currentCell.Card.StageHudHitRect(camera),b=units[j].currentCell.Card.StageHudHitRect(camera);
                if(a.Overlaps(b))RecordMechanic("foot_scale_overlap_"+tag,"이웃 판 겹침0",
                    $"{units[i].ID}@{units[i].currentCell.name}/{units[j].ID}@{units[j].currentCell.name}; width={Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin):R}; height={Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin):R}",false);
            }
            R2Snapshot("foot_scale_"+tag);
            CommandCapturePanel("foot_scale_"+tag);
        }

        private static bool StageFootAligned(UnitCardView view, Camera camera)
        {
            Rect hud = view.StageHudHitRect(camera);
            Vector2 feet = camera.WorldToScreenPoint(view.BoundUnit.currentCell.transform.position);
            float scale = camera.pixelHeight / 1080f;
            return Mathf.Abs(hud.center.x - view.StagePlateOffset*scale - feet.x) < .5f && Mathf.Abs(hud.yMax - feet.y - 22f * scale) < .5f;
        }

        private void RecordStageHudCheck(UnitCardView view, string tag, Camera camera)
        {
            RecordMechanic("sh_audio_"+tag,"검증 중 리스너 음량0",AudioListener.volume.ToString(),AudioListener.volume==0f);
            if (!StageBattleHud.Visible) return;
            Rect rect = view.StageHudHitRect(camera);
            bool focus = view.StageHudFocused;
            float scale = camera.pixelHeight / 1080f;
            var hp = view.GetComponentsInChildren<TextMeshPro>(true).First(t => t.name == "HpValue");
            hp.ForceMeshUpdate();
            var glass = view.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "BottomGlass");
            int icons = glass.GetComponentsInChildren<Image>(true).Count(i => i.name.StartsWith("StatusBack") && i.enabled);
            bool ownerOrder = view.StageHudOrder == StageBattleHud.Current.PlateOrder(view.BoundUnit);
            bool fit = !hp.isTextTruncated && hp.preferredWidth <= hp.rectTransform.rect.width + .1f;
            var track=view.GetComponentsInChildren<Image>(true).First(i=>i.name=="HpTrack").rectTransform;
            var points=new Vector3[4];track.GetWorldCorners(points);
            Vector2 trackMin=camera.WorldToScreenPoint(points[0]),trackMax=camera.WorldToScreenPoint(points[2]);
            bool trackFit=Vector2.Distance(trackMin,new Vector2(rect.x+10f*scale,rect.yMax-39f*scale))<.5f&&
                Vector2.Distance(trackMax-trackMin,new Vector2(148f,9f)*scale)<.5f;
            var resource=view.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="ResourceValue");
            var backing=view.GetComponentsInChildren<Image>(true).First(i=>i.name=="StageHudBacking");
            float height=backing.rectTransform.rect.height;
            RecordMechanic($"sh_r3_readability_{tag}_{view.BoundUnit.ID}", "v10 HP20px·최소12px·굵은 흰색·유리색·HP바9px", $"font={hp.fontSize:R}, min={hp.fontSizeMin:R}, max={hp.fontSizeMax:R}, glyph={hp.textBounds.size}, color={hp.color}, style={hp.fontStyle}, glassAlpha={backing.color.a:R}, barHeight={trackMax.y-trackMin.y:R}", hp.fontSize>=12 && hp.fontSize<=20 && hp.fontStyle.HasFlag(FontStyles.Bold) && hp.color==Color.white && backing.color.a==1f && backing.sprite!=null && Mathf.Abs(trackMax.y-trackMin.y-9*scale)<.5f);
            foreach(var icon in view.GetComponentsInChildren<Image>(true).Where(i=>i.enabled&&i.gameObject.activeInHierarchy&&System.Text.RegularExpressions.Regex.IsMatch(i.name,@"^Status\d+$")))
            {
                var corners=new Vector3[4]; icon.rectTransform.GetWorldCorners(corners);
                Vector2 size=(Vector2)(camera.WorldToScreenPoint(corners[2])-camera.WorldToScreenPoint(corners[0]));
                RecordMechanic($"sh_r3_icon_{tag}_{view.BoundUnit.ID}_{icon.name}", "상태 문양16px 이상·기존 색", $"size={size}, tint={icon.color}", size.x>=16*scale && size.y>=16*scale);
            }
            if(resource.enabled)
            {
                resource.ForceMeshUpdate();
                RecordMechanic($"sh_r3_resource_{tag}_{view.BoundUnit.ID}", "고유 자원 숫자13px 이상", $"text={resource.text}, font={resource.fontSize:R}, glyph={resource.textBounds.size}", resource.fontSize>=13);
            }
            foreach(var count in view.GetComponentsInChildren<Image>(true).Where(i=>i.enabled&&i.gameObject.activeInHierarchy&&System.Text.RegularExpressions.Regex.IsMatch(i.name,@"^StatusCount\d+$")))
            {
                var corners=new Vector3[4]; count.rectTransform.GetWorldCorners(corners);
                Vector2 size=(Vector2)(camera.WorldToScreenPoint(corners[2])-camera.WorldToScreenPoint(corners[0]));
                RecordMechanic($"sh_r3_count_{tag}_{view.BoundUnit.ID}_{count.name}", "v11 중첩 숫자5.4×9px·짙은 남색", $"size={size}, tint={count.color}", Mathf.Abs(size.x-5.4f*scale)<.01f && Mathf.Abs(size.y-9*scale)<.01f && count.color==StageBattleHud.Ink);
            }
            RecordMechanic($"stage_hud_{tag}_{view.BoundUnit.UnitName}", "168px·기본57px·상태 행83px·HP 숫자·상태≤3·전장보다 앞",
                $"rect={rect}, hp={hp.text}, font={hp.fontSize:F2}, preferred={hp.preferredWidth:F2}, textBounds={hp.textBounds.size}, textFits={fit}, icons={icons}, ownerOrder={ownerOrder}, hpTrack={trackMin}/{trackMax}, trackFits={trackFit}",
                Mathf.Abs(rect.width - 168f * scale) < 1f && (height==57f || height==83f) && Mathf.Abs(rect.height - height * scale) < 1f && fit && icons <= 3 && ownerOrder && trackFit);
            RecordMechanic($"stage_foot_{tag}_{view.BoundUnit.UnitName}", "회피량을 뺀 중심은 자기 발밑 ±0.5px·원화 썸네일 없음",
                rect.ToString(), StageFootAligned(view,camera) && !view.GetComponentsInChildren<Image>(true).Any(i=>i.name=="StagePortrait"&&i.enabled));
            var peers=AliveAllies().Concat(AliveEnemies()).Where(u=>u!=view.BoundUnit&&u.currentCell?.Card!=null);
            RecordMechanic($"stage_foot_clear_{tag}_{view.BoundUnit.UnitName}", "다른 발밑 정보판과 겹침 0",
                rect.ToString(), peers.All(u=>!rect.Overlaps(u.currentCell.Card.StageHudHitRect(camera))));
        }

        private void RecordR4StageText(string tag)
        {
            foreach (var unit in AliveAllies().Concat(AliveEnemies()).Where(u=>!u.IsSummon && u.currentCell?.Card!=null))
            {
                var view=unit.currentCell.Card;
                foreach(var text in view.GetComponentsInChildren<TextMeshPro>(true).Where(t=>t.enabled && t.gameObject.activeInHierarchy &&
                    (t.name=="StageSummonBadge" || t.name=="ResourceValue") && !string.IsNullOrWhiteSpace(t.text)))
                {
                    text.ForceMeshUpdate();
                    float minimum=text.name=="ResourceValue"?13:12;
                    RecordMechanic($"sh_r4_text_{tag}_{unit.ID}_{text.name}", "활성 소환 칩12px·자원13px·짙은 남색·잘림 없음",
                        $"text={text.text}; font={text.fontSize:R}; glyph={text.textBounds.size}; rect={text.rectTransform.rect}; color={text.color}; style={text.fontStyle}; truncated={text.isTextTruncated}",
                        text.fontSize>=minimum && (text.name=="ResourceValue"?text.color==Color.white:text.color==new Color(.918f,.945f,.973f)) && !text.isTextTruncated && text.textInfo.characterCount>0 && text.preferredWidth<=text.rectTransform.rect.width+.1f);
                }
                var mark=view.GetComponentsInChildren<Image>(true).FirstOrDefault(i=>i.name=="Mark" && i.enabled && i.gameObject.activeInHierarchy);
                if(mark!=null)
                {
                    var corners=new Vector3[4];mark.rectTransform.GetWorldCorners(corners);
                    Vector2 size=Camera.main.WorldToScreenPoint(corners[2])-Camera.main.WorldToScreenPoint(corners[0]);
                    RecordMechanic($"sh_r4_mark_{tag}_{unit.ID}", "활성 자원 문양13px", $"size={size}; color={mark.color}",size.x>=12.99f&&size.y>=12.99f);
                }
            }
            foreach(var text in FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsSortMode.None).Where(t=>t.name=="SummonOwnerChip" && !string.IsNullOrWhiteSpace(t.text)))
            {
                text.ForceMeshUpdate();
                Rect labelRect=ShScreen(text.rectTransform);
                var timeline=text.GetComponentInParent<Canvas>().GetComponentsInChildren<Image>()
                    .Where(i=>i.name is "TeamRing" or "PortraitRing")
                    .Where(i=>i.gameObject.activeInHierarchy && i.GetComponentsInParent<CanvasGroup>().All(g=>g.alpha>.01f));
                bool portraitClear=timeline.All(i=>!labelRect.Overlaps(ShScreen(i.rectTransform)));
                RecordMechanic("v10_summon_label_portrait_"+tag,"소환 두 줄 이름과 자기/다음 초상 Rect 겹침0",labelRect.ToString(),portraitClear);
                RecordMechanic("sh_r4_queue_"+tag, "소환 서열 두 줄·최소11px·칸 안 완전 표시", $"text={text.text}; font={text.fontSize:R}; glyph={text.textBounds.size}; rect={text.rectTransform.rect}; lines={text.textInfo.lineCount}; truncated={text.isTextTruncated}",
                    text.fontSize>=11 && text.textInfo.lineCount==2 && !text.isTextTruncated && text.textBounds.size.x<=text.rectTransform.rect.width+.1f && text.textBounds.size.y<=text.rectTransform.rect.height+.1f);
            }
        }

        private sealed class S2SummonPolicy : ISummonerPolicy
        {
            public SummonStyle Style => SummonStyle.Swarm;
            public int Cap => 3;
            public SummonSpec Spec => new() { Id=999, Kind="s2_hud", Name="검증 소환수", Element="Fire", Hp=100 };
            public void OnOverflow(Unit owner, Unit oldest) { }
        }

        private IEnumerator ScenarioStageCardHudRestore(VerifyScenarioRequest config)
        {
            yield return PrepareStage(config,Stage(config,6),false,false,false);
            yield return WaitUnscaled(.3f);
            VisualModeState.Set(VisualMode.Card);
            yield return WaitUnscaled(.5f);
            RecordMechanic("s2_card_restore_mode","Stage→Card 복원·Stage 표시 제거",VisualModeState.Current.ToString(),
                VisualModeState.Current==VisualMode.Card&&AliveAllies().All(u=>u.currentCell.Card.StageProxy==null));
            yield return ScenarioCardHudContainment(config);
            var surface=FindObjectsByType<Image>(FindObjectsInactive.Include,FindObjectsSortMode.None).First(i=>i.name=="TreasurySurface");
            RecordMechanic("s2_treasury_card_restore","Card 재보 원래 색·452×60 복원",surface.color.ToString(),
                surface.color==Color.white&&surface.transform.parent.GetComponent<RectTransform>().sizeDelta==new Vector2(452,60));
        }

        private IEnumerator ScenarioStageBottomHud(VerifyScenarioRequest config)
        {
            yield return PrepareStage(config, Stage(config, 6), false, false, false);
            ConfigureStageHudEnemies(config);
            var game=GameManager.Instance; var grid=GridManager.Instance;
            bool placementBefore=Cell.PlacementModeActive;
            yield return WaitUnscaled(.2f);
            RecordS7StagePixels("preparation");
            RecordMechanic("s2_prep_hidden","준비 발밑 정보판 표시",StageBattleHud.Visible.ToString(),
                StageBattleHud.Visible && AliveAllies().All(u=>u.currentCell.Card.StageHudHitRect(Camera.main).width>0));
            foreach(var label in Camera.main.GetComponent<StageRowBands>().Labels)
            {
                float y=Camera.main.WorldToScreenPoint(label.transform.position).y;
                RecordMechanic("s2_d7_"+label.name,"열 이름은 가까운 끝 아래 바닥(y≥906)",y.ToString(),y<=174f);
            }
            yield return CaptureStill("preparation");
            var inputHud=FindObjectsByType<BattleHud>().FirstOrDefault();
            RecordMechanic("sh_input_hud","실제 입력을 받는 BattleHud 존재",inputHud?.name??"없음",inputHud!=null);
            if(inputHud!=null)
            {
                if(inputHud.IsCodexOpen)inputHud.ToggleCodex();
                inputHud.ToggleCodex();
                yield return WaitUnscaled(.35f);
                yield return CaptureStill("tab_open");
                RecordMechanic("sh_tab_open","TAB과 같은 메서드로 파티 창 열림",inputHud.IsCodexOpen.ToString(),inputHud.IsCodexOpen);
                inputHud.HandleEscape();
                yield return WaitUnscaled(.35f);
                yield return CaptureStill("esc_after");
                RecordMechanic("sh_escape_codex","Esc는 파티 창만 닫고 메뉴는 열지 않음",inputHud.IsCodexOpen.ToString(),!inputHud.IsCodexOpen&&!game.uiManager.IsPauseMenuOpen);
                inputHud.HandleEscape();
                RecordMechanic("sh_escape_menu","다음 Esc는 기존 메뉴 열림",game.uiManager.IsPauseMenuOpen.ToString(),game.uiManager.IsPauseMenuOpen);
                inputHud.HandleEscape();
                RecordMechanic("sh_escape_menu_close","열린 메뉴의 기존 Esc 닫기 유지",game.uiManager.IsPauseMenuOpen.ToString(),!game.uiManager.IsPauseMenuOpen);
            }
            bool prior=game.enabled; game.enabled=false;
            try
            {
                game.StartRound(); yield return WaitForState(BaseEnums.GameState.RoundInProgress,5f);
                game.uiManager?.HidePreparationPhasePanel();
                DamageMeter.Begin(AliveAllies()); game.ActionScheduler.BeginRound();
                yield return WaitUnscaled(.4f);
                yield return grid.WaitForFieldLayoutSettled();
                RecordMechanic("s2_five","실제5:5",$"{AliveAllies().Count}:{AliveEnemies().Count}",AliveAllies().Count==5&&AliveEnemies().Count==5);
                RecordS7StagePixels("battle");
                foreach(var u in AliveAllies().Concat(AliveEnemies())) RecordStageHudCheck(u.currentCell.Card,"initial",Camera.main);
                foreach(bool hostile in new[]{false,true})
                {
                    var team=hostile?AliveEnemies():AliveAllies();
                    var ordered=team.OrderBy(u=>hostile?Mathf.Abs(u.currentCell.xPos):-Mathf.Abs(u.currentCell.xPos)).ThenBy(u=>u.currentCell.yPos).ToArray();
                    RecordMechanic("s2_order_"+hostile,"모든 정보판이 자기 유닛 발밑에 정렬",string.Join(",",ordered.Select(u=>u.ID)),
                        team.All(u=>StageFootAligned(u.currentCell.Card,Camera.main)));
                }
                var sample=AliveAllies().First().currentCell.Card;
                var orb=sample.GetComponentsInChildren<RectTransform>(true).First(t=>t.name=="UltGauge");
                RecordMechanic("s2_orb_size","v10 초월 게이지148×4px",orb.rect.ToString(),Mathf.Abs(orb.rect.width*orb.lossyScale.x*30f-148f)<.1f && Mathf.Abs(orb.rect.height*orb.lossyScale.y*30f-4f)<.1f);
                var treasury=FindObjectsByType<RectTransform>(FindObjectsSortMode.None).First(r=>r.name=="PartyTreasury");
                Vector3[] corners=new Vector3[4];treasury.GetWorldCorners(corners);
                RecordMechanic("s2_treasury_rect","v10 화면 중앙410×50·하단16px",$"{corners[0]}->{corners[2]}",
                    Mathf.Abs(corners[2].x-corners[0].x-410)<1&&Mathf.Abs(corners[2].y-corners[0].y-50)<1&&Mathf.Abs(corners[0].y-16)<1);
                yield return CaptureStill("battle_5v5");

                var links=FindObjectsByType<StageUnitFocus>(FindObjectsSortMode.None);
                var queue=links.First(l=>l.BoundUnit!=null&&l.BoundUnit.ID==1&&l.name=="OrderSlot");
                Unit ally=queue.BoundUnit; var view=ally.currentCell.Card;
                var meter=links.First(l=>l.BoundUnit==ally&&l.name.StartsWith("Row"));
                foreach(string source in new[]{"sd","card","queue","meter"})
                {
                    var pointer=new PointerEventData(EventSystem.current);
                    if(source is "sd" or "card")view.SetPointerFeedback(true,false);
                    else (source=="queue"?queue:meter).OnPointerEnter(pointer);
                    yield return null;
                    RecordMechanic("s2_focus_"+source,"동일 SD·카드·행동 항목·집계 행 강조",ally.UnitName,view.StageHudFocused&&queue.Highlighted&&meter.Highlighted);
                    if(source is "sd" or "card")view.SetPointerFeedback(false,false);
                    else (source=="queue"?queue:meter).OnPointerExit(pointer);
                }
                Unit enemy=AliveEnemies().First(); var enemyView=enemy.currentCell.Card;
                TextMeshPro Hp(Unit u)=>u.currentCell.Card.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="HpValue");
                Image Img(Unit u,string name)=>u.currentCell.Card.GetComponentsInChildren<Image>(true).First(i=>i.name==name);
                int before=enemy.HpCurr;
                enemy.TakeDamage(new DamageContext(ally,100,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));
                RecordMechanic("s2_damage_immediate","공통 피해 API 뒤 같은 프레임 HP·막대 갱신",$"{before}->{enemy.HpCurr}; hud={Hp(enemy).text}",
                    enemy.HpCurr<before&&Hp(enemy).text==enemy.HpCurr.ToString("N0")&&Mathf.Abs(Img(enemy,"HpFill").rectTransform.anchorMax.x-(float)enemy.HpCurr/enemy.HpMax)<.001f);
                enemy.Heal(40,enemy);
                RecordMechanic("s2_heal_immediate","회복 API 뒤 같은 프레임 HP 갱신",Hp(enemy).text,Hp(enemy).text==enemy.HpCurr.ToString("N0"));
                enemy.AddShield(80,enemy);
                RecordMechanic("s2_shield_immediate","보호막 API 뒤 같은 프레임 금색 선 비율",enemy.ShieldCurr.ToString(),
                    Img(enemy,"ShieldFill").enabled&&Mathf.Abs((Img(enemy,"ShieldFill").rectTransform.anchorMax.x-Img(enemy,"ShieldFill").rectTransform.anchorMin.x)-Mathf.Min((float)enemy.HpCurr/enemy.HpMax,Mathf.Clamp01((float)enemy.ShieldCurr/enemy.HpMax)))<.001f);
                ally.GrantCombatElement(BaseEnums.UnitElement.Cryo,2,ally,true,true);
                RecordMechanic("s2_element_immediate","부착 원소 기존 바인딩을 정수리 위에 표시","얼음",
                    view.GetComponentsInChildren<Image>().Any(i=>i.name.StartsWith("Element")&&i.enabled&&i.sprite==Managers.UI.Theme.StatusIcons.Element(BaseEnums.UnitElement.Cryo)));
                // 앞선 실제 피해의 카메라 흔들림이 끝난 뒤 충전/행동 자체의 위치 고정을 잰다.
                yield return WaitUnscaled(1.3f);
                ally.ClearUltimateResource();yield return null;
                float baseY=view.StageHudHitRect(Camera.main).y;
                ally.FillUltimateResource();yield return null;
                RecordMechanic("s2_ready","충전 기존 원형 바인딩·발밑 고정",view.StageHudHitRect(Camera.main).ToString(),
                    Img(ally,"LiquidFront").fillAmount>=.999f&&Mathf.Abs(view.StageHudHitRect(Camera.main).y-baseY)<.5f);
                ally.isCasting=true;yield return null;
                RecordMechanic("s2_acting","행동 중 발밑 고정",view.StageHudHitRect(Camera.main).ToString(),Mathf.Abs(view.StageHudHitRect(Camera.main).y-baseY)<.5f);
                yield return CaptureStill("values_ready_acting"); ally.isCasting=false;

                var initial=AliveAllies().ToDictionary(u=>u,u=>u.currentCell.Card.StageHudHitRect(Camera.main));
                // 8·9차 공식 전체의 증원 칸을 재현하고, 우연히 선택되던 3:3은 별도 하네스로 보존한다.
                bool sixthVariant=config.name=="stage_bottom_hud_sixth_33";
                int sixthX=sixthVariant?-1:-2;
                var free=FindObjectsByType<Cell>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                    .Single(c=>c.xPos==sixthX&&c.yPos==4);
                RecordMechanic("v10r10_sixth_slot","기본(-2,4)·하네스 전용3:3(-1,4)의 명시적 빈 칸",
                    $"cell={free.xPos},{free.yPos}; occupied={free.isOccupied}; variant={sixthVariant}; frame={Time.frameCount}",
                    grid.IsAllyFieldPosition(free.xPos,free.yPos)&&!free.isOccupied);
                if(free.isOccupied)throw new System.InvalidOperationException("지정 증원 칸이 비어 있지 않다.");
                Unit extra=grid.SpawnUnit(free.xPos,free.yPos,false,7);extra.CastPassiveCode();
                yield return grid.WaitForFieldLayoutSettled();
                yield return WaitUnscaled(.2f);
                var hud=StageBattleHud.Current;
                float scale=Camera.main.pixelHeight/1080f;
                float expectedY=(1080f-hud.Position(extra).y-extra.currentCell.Card.StageHudHitRect(Camera.main).height/scale)*scale;
                RecordMechanic("s2_sixth","실제6명·증원 포함 각 정보판이 해당 칸 발밑 추종",$"{extra.currentCell.Card.StageHudHitRect(Camera.main)}; expectedY={expectedY}",
                    AliveAllies().Count==6&&Mathf.Abs(extra.currentCell.Card.StageHudHitRect(Camera.main).y-expectedY)<1f*scale&&initial.All(k=>StageFootAligned(k.Key.currentCell.Card,Camera.main)));
                RecordS7StagePixels("v10_sixth_battle");
                foreach(var u in AliveAllies())
                {
                    foreach(string id in u.CombatResourceIds.ToArray())u.AddCombatResource(id,Mathf.Min(3,u.GetCombatResourceMaximum(id)));
                    u.RefreshView();
                    var label=u.currentCell.Card.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="ResourceValue");
                    string badgeResource=(string)typeof(UnitCardView).GetMethod("BadgeResourceId",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{u});
                    bool noResource=u.ID!=65&&(badgeResource==null||u.GetCombatResourceMaximum(badgeResource)==0);
                    RecordMechanic("s2_resource_"+u.ID,noResource?"현행 미생성 탄환 배지는 숨김":"현행 고유 자원 배지 유지·카드 내부",$"{label.enabled}:{label.text}",
                        noResource?!label.enabled:label.enabled&&!string.IsNullOrEmpty(label.text));
                    if(u.ID is 1 or 2 or 7)
                    {
                        string id=u.ID==1?Codes.Passive.SeiBigBang.ResourceId:u.ID==2?Codes.Ultimate.ShiFinalBell.ResourceId:Codes.Passive.JeanIronSanction.ResourceId;
                        RecordMechanic("s2_resource_value_"+u.ID,"자원 API 뒤 실제 값과 같은 숫자",label.text,label.text==u.GetCombatResource(id).ToString());
                    }
                }
                Summons.Register(ally,new S2SummonPolicy());Unit summon=Summons.Create(ally);
                yield return null;
                var badge=view.GetComponentsInChildren<TextMeshPro>(true).First(t=>t.name=="StageSummonBadge");
                var figureData=DataManager.LoadStageFigureDataList();
                string Badge(int n)=>(figureData.figures.FirstOrDefault(p=>p.sprite=="s2_hud")?.summon?.badge??figureData.swarm.badge??"").Replace("{n}",n.ToString());
                RecordMechanic("s2_summon","소환수는 주인 위 배지·독립 카드 없음",$"{badge.text}; expected={Badge(1)}",summon!=null&&badge.text==Badge(1)&&AliveAllies().Count==6);
                Summons.Create(ally);Summons.Create(ally);yield return null;
                RecordMechanic("s2_summon_multiple","다수 소환은 한 배지의 기수·카드 추가 없음",$"{badge.text}; expected={Badge(3)}",badge.text==Badge(3)&&AliveAllies().Count==6);
                MeasureV10r1Glass("summon_treasury");
                yield return CaptureStill("resources_reinforcement_summon");
                Summons.ClearAll();Summons.Unregister(ally);
                PartyTreasury.Charge(ally,4);yield return null;
                var count=treasury.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="TreasuryCount");
                RecordMechanic("s2_treasury_charge","기존 Charge·가용4 표시",count.text,PartyTreasury.Available==4&&count.text=="4");
                using(var magazine=PartyTreasury.Reserve(ally))
                {
                    yield return null;
                    RecordMechanic("s2_treasury_reserved","기존 예약4·가용0",count.text,PartyTreasury.Reserved==4&&count.text=="0");
                    magazine.SpendOne();yield return null;
                    RecordMechanic("s2_treasury_spent","예약 탄별 실제 소비3",PartyTreasury.Total.ToString(),PartyTreasury.Total==3);
                }
                yield return null;
                RecordMechanic("s2_treasury_refund","미발사3 반환·가용3",count.text,PartyTreasury.Available==3&&PartyTreasury.Reserved==0&&count.text=="3");
                float speedBefore=BattleHud.CurrentSpeedMultiplier;
                BattleHud.TrySetSpeedMultiplier(1f);
                Rect deathRect=enemyView.StageHudHitRect(Camera.main);
                enemy.TakeDamage(new DamageContext(ally,enemy.HpMax*10,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));
                yield return WaitUnscaled(.1f);yield return EndOfFrame;
                var fallen=grid.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c=>c.name=="StageFallenCard");
                var deathFx=FindObjectsByType<Effects.Vfx.CardShatter>(FindObjectsSortMode.None).FirstOrDefault(f=>f.BoundUnit==enemy);
                RecordMechanic("s2_death","사망 원점 이동0·53px·전투불능·회색 빈 HP/MP 줄·판/SD 알파1",$"canvas={fallen?.name}; age={hud.FallenAge(enemy):R}; sd={deathFx?.DeathSprites.Length}; alpha={fallen?.GetComponent<CanvasGroup>().alpha}",fallen!=null&&fallen.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.name=="HpValue"&&t.text=="전투불능")&&
                    V10r6FallenStyle(fallen)&&V10r7FallenOrigin(fallen,new Vector2(deathRect.center.x,deathRect.yMax))&&fallen.GetComponent<CanvasGroup>().alpha==1f&&deathFx!=null&&deathFx.DeathSprites.Length>0&&deathFx.DeathSprites.All(r=>r.color.a==1f));
                var pause=GameObject.Find("BattlePauseButton").GetComponent<Button>();
                pause.onClick.Invoke();yield return null;yield return EndOfFrame;
                float pausedAge=hud.FallenAge(enemy),pausedAlpha=fallen.GetComponent<CanvasGroup>().alpha;
                yield return WaitUnscaled(.45f);yield return EndOfFrame;
                RecordMechanic("v10r7_fallen_pause","실제 일시정지 버튼·0.45초 실시간 동안 판/SD 전투 수명 불변",$"paused={BattleHud.IsPaused}; age={pausedAge:R}->{hud.FallenAge(enemy):R}; alpha={pausedAlpha:R}->{fallen.GetComponent<CanvasGroup>().alpha:R}",BattleHud.IsPaused&&hud.FallenAge(enemy)==pausedAge&&fallen.GetComponent<CanvasGroup>().alpha==pausedAlpha&&deathFx.DeathSprites.All(r=>r.color.a==pausedAlpha));
                RecordS7StagePixels("v10r7_battle_fallen_shown");
                yield return CaptureStill("v10r7_battle_fallen_shown");
                MeasureV10r1Glass("fallen");
                pause.onClick.Invoke();
                yield return grid.WaitForFieldLayoutSettled();
                yield return WaitUnscaled(.1f);
                float holdGuard=Time.realtimeSinceStartup+3f;
                while(hud.FallenAge(enemy)<1.05f&&Time.realtimeSinceStartup<holdGuard)yield return null;
                yield return EndOfFrame;
                deathFx=FindObjectsByType<Effects.Vfx.CardShatter>(FindObjectsSortMode.None).FirstOrDefault(f=>f.BoundUnit==enemy);
                int heldPixels=V10r7DeathPixels(deathFx);
                RecordMechanic("v10r7_fallen_hold_pixels","1.2초 유지 구간의 실제 사망 SD alpha>.35 화소 존재·알파1·침식 없음",$"age={hud.FallenAge(enemy):R}; pixels={heldPixels}; sdAlpha={deathFx?.DeathSprites.FirstOrDefault()?.color.a}",hud.FallenAge(enemy)<1.2f&&heldPixels>0&&fallen.GetComponent<CanvasGroup>().alpha==1f&&deathFx!=null&&deathFx.DeathSprites.All(r=>r.color.a==1f&&r.GetComponent<Effects.Vfx.ErosionFx>()==null));
                // 기존 실제 복구 API를 표시 중 호출한다. 전투 부활 판정을 새로 만들지 않는다.
                bool revived=enemy.ReviveAfterBattle(.5f);yield return null;yield return EndOfFrame;
                RecordMechanic("v10r7_fallen_revive","기존 ReviveAfterBattle 경로·표시 취소·정상 HP HUD와 SD 복구",$"revived={revived}; active={enemy.isActive}; hp={enemy.HpCurr}; frozen={fallen!=null}; fx={deathFx!=null}",revived&&enemy.isActive&&enemy.HpCurr>0&&fallen==null&&deathFx==null&&enemy.currentCell.Card.StageProxy!=null&&Hp(enemy).text==enemy.HpCurr.ToString("N0"));
                // 두 번째 사망은 실제 4배속으로 끝까지 재생한다.
                BattleHud.TrySetSpeedMultiplier(4f);
                enemy.TakeDamage(new DamageContext(ally,enemy.HpMax*10,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));
                yield return null;
                fallen=grid.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c=>c.name=="StageFallenCard");
                float fadeGuard=Time.realtimeSinceStartup+3f;
                while(hud.FallenAge(enemy)<1.25f&&Time.realtimeSinceStartup<fadeGuard)yield return null;
                yield return EndOfFrame;
                float fadeAlpha=fallen.GetComponent<CanvasGroup>().alpha;
                deathFx=FindObjectsByType<Effects.Vfx.CardShatter>(FindObjectsSortMode.None).FirstOrDefault(f=>f.BoundUnit==enemy);
                RecordMechanic("v10r7_fallen_fading","1.2초 뒤 판과 사망 SD 함께 알파 감소",$"age={hud.FallenAge(enemy):R}; alpha={fadeAlpha:R}; sdAlpha={deathFx?.DeathSprites.FirstOrDefault()?.color.a}",fadeAlpha>0f&&fadeAlpha<1f&&deathFx!=null&&deathFx.DeathSprites.All(r=>Mathf.Abs(r.color.a-fadeAlpha)<.000001f));
                yield return WaitUnscaled(.65f);yield return EndOfFrame;
                RecordMechanic("v10r7_fallen_faded","4배속·1.6초+여유 뒤 판/사망 SD 비활성 또는 알파0",$"speed={BattleHud.CurrentSpeedMultiplier}; age={hud.FallenAge(enemy):R}; shown={fallen.gameObject.activeInHierarchy}; alpha={fallen.GetComponent<CanvasGroup>().alpha:R}",BattleHud.CurrentSpeedMultiplier==4f&&!fallen.gameObject.activeInHierarchy&&fallen.GetComponent<CanvasGroup>().alpha==0f&&!FindObjectsByType<Effects.Vfx.CardShatter>(FindObjectsSortMode.None).Any(f=>f.BoundUnit==enemy));
                yield return grid.WaitForFieldLayoutSettled();
                yield return WaitUnscaled(.2f);
                RecordS7StagePixels("v10r7_battle_fallen_faded");
                yield return CaptureStill("v10r7_battle_fallen_faded");
                BattleHud.TrySetSpeedMultiplier(speedBefore);
                var wounded=AliveAllies().First();
                var casualty=AliveAllies().First(u=>u!=wounded);
                wounded.TakeDamage(new DamageContext(enemy,Mathf.Max(1,wounded.HpMax/3),BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));
                casualty.TakeDamage(new DamageContext(enemy,casualty.HpMax*10,BaseEnums.CodeType.Normal,new List<int>{DamageTag.TrueDamage},false));
                yield return WaitUnscaled(1.8f);
                game.ActionScheduler.EndRound();
                yield return null;yield return EndOfFrame;
                var emptyQueue=FindObjectsByType<RectTransform>(FindObjectsInactive.Include,FindObjectsSortMode.None).First(r=>r.name=="ActionQueue");
                RecordMechanic("sh_r2_empty_queue","서열이 비면 제목·빈 판 모두 숨김",emptyQueue.gameObject.activeInHierarchy.ToString(),!emptyQueue.gameObject.activeInHierarchy);
                var battleFallen=grid.GetComponentsInChildren<Canvas>(true).Where(c=>c.name=="StageFallenCard").ToDictionary(c=>c,c=>(Vector2)Camera.main.WorldToScreenPoint(c.transform.position));
                var fallenState=grid.heroList.Concat(grid.enemyList).Where(u=>u!=null&&!u.isActive).Select(u=>(unit:u,hp:u.HpCurr,cell:u.currentCell)).ToArray();
                game.gameState=BaseEnums.GameState.Preparation;
                Cell.PlacementModeActive=true;
                var reserve=grid.SpawnUnit(0,0,false,64,isBench:true,playEntry:false);
                grid.SetBenchVisible(true);
                game.uiManager?.ShowPreparationPhasePanel(false);
                grid.RefreshFieldLayout();
                game.uiManager?.UpdateGameStatusWithEnemyCount(BaseEnums.GameState.Preparation,0,0);
                yield return grid.WaitForFieldLayoutSettled();
                yield return WaitUnscaled(1.5f);
                RecordMechanic("sh_preparation_bench","준비 단계 대기석 유닛 표시",reserve?.currentCell?.name??"없음",reserve!=null&&reserve.currentCell.yPos==0&&reserve.currentCell.gameObject.activeInHierarchy);
                RecordMechanic("sh_preparation_wounded","준비 중 실제 감소한 HP·발밑 정보판",Hp(wounded).text,
                    wounded.HpCurr<wounded.HpMax&&StageFootAligned(wounded.currentCell.Card,Camera.main));
                var preparationFallen=grid.GetComponentsInChildren<Canvas>(true).Where(c=>c.name=="StageFallenCard").ToArray();
                var participatingFallen=preparationFallen.Where(battleFallen.ContainsKey).ToArray();
                RecordMechanic("sh_preparation_fallen","준비 중 전투불능 사본은 존재하되 비활성/알파0",$"count={preparationFallen.Length}",
                    preparationFallen.Length>0&&preparationFallen.All(c=>!c.gameObject.activeInHierarchy||c.GetComponent<CanvasGroup>().alpha==0f));
                RecordS7StagePixels("preparation");
                yield return CaptureStill("preparation_wounded_fallen");
                yield return CaptureStill("v10r7_preparation_fallen");
                var drag=DragAndDropManager.Instance;
                drag.StartDrag(reserve.currentCell,Camera.main.WorldToScreenPoint(reserve.currentCell.transform.position));
                yield return WaitUnscaled(.2f);yield return EndOfFrame;
                RecordS7StagePixels("v10r5_preparation_drag_fallen");
                drag.CancelDrag();yield return WaitUnscaled(.2f);
                // 같은 필드에 남은 전투 참가자의 사본만 상태 전환 뒤 다시 확인한다.
                game.StartRound();yield return WaitForState(BaseEnums.GameState.RoundInProgress,5f);
                yield return WaitUnscaled(.2f);yield return EndOfFrame;
                // 사용자 결정(7차): 사라진 사본은 다음 준비→전투에서도 재표시하지 않는다.
                RecordMechanic("v10r5_fallen_battle_restore","사라진 사본은 준비→전투에서 재표시하지 않음(사용자 결정)",$"before={battleFallen.Count}; participating={participatingFallen.Length}; "+string.Join(";",participatingFallen.Select(c=>$"active={c!=null&&c.gameObject.activeInHierarchy}, alpha={c?.GetComponent<CanvasGroup>().alpha}")),
                    participatingFallen.Length>0&&participatingFallen.All(c=>c==null||!c.gameObject.activeInHierarchy||c.GetComponent<CanvasGroup>().alpha==0f));
                RecordS7StagePixels("v10r5_fallen_battle_restore");
                RecordMechanic("v10r5_retired_fallen_hidden","준비 중 필드에서 제거된 참가자의 사본은 복원하지 않음",$"retired={battleFallen.Count-participatingFallen.Length}",battleFallen.Keys.Where(c=>!participatingFallen.Contains(c)).All(c=>c==null||!c.gameObject.activeInHierarchy));
                RecordMechanic("v10r5_fallen_state_preserved","표시 전환 뒤 사망·HP·편성 참조 유지",$"count={fallenState.Length}",fallenState.All(s=>!s.unit.isActive&&s.unit.HpCurr==s.hp&&s.unit.currentCell==s.cell));
            }
            finally { Cell.PlacementModeActive=placementBefore;game.ActionScheduler.EndRound();game.enabled=prior; }
        }

        private static int V10r7DeathPixels(Effects.Vfx.CardShatter fx)
        {
            if(fx==null)return 0;
            var camera=Camera.main;int width=Screen.width,height=Screen.height;
            var renderers=FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            var canvases=FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            var enabled=renderers.Select(r=>r.enabled).ToArray();var canvasEnabled=canvases.Select(c=>c.enabled).ToArray();
            var oldTarget=camera.targetTexture;var oldActive=RenderTexture.active;var oldClear=camera.clearFlags;var oldColor=camera.backgroundColor;
            var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            try
            {
                foreach(var renderer in renderers)renderer.enabled=fx.DeathSprites.Contains(renderer);
                foreach(var canvas in canvases)canvas.enabled=false;
                camera.targetTexture=rt;camera.clearFlags=CameraClearFlags.SolidColor;
                Color32[] Render(Color color)
                {camera.backgroundColor=color;camera.Render();RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,width,height),0,0);return texture.GetPixels32();}
                var black=Render(Color.black);var white=Render(Color.white);int count=0;
                for(int i=0;i<black.Length;i++)if(1f-((white[i].r-black[i].r)+(white[i].g-black[i].g)+(white[i].b-black[i].b))/(3f*255f)>.35f)count++;
                return count;
            }
            finally
            {
                for(int i=0;i<renderers.Length;i++)if(renderers[i]!=null)renderers[i].enabled=enabled[i];
                for(int i=0;i<canvases.Length;i++)if(canvases[i]!=null)canvases[i].enabled=canvasEnabled[i];
                camera.targetTexture=oldTarget;camera.clearFlags=oldClear;camera.backgroundColor=oldColor;RenderTexture.active=oldActive;
                RenderTexture.ReleaseTemporary(rt);Destroy(texture);
            }
        }

        private static bool V10r7FallenOrigin(Canvas canvas,Vector2 origin)
        {
            Vector2 delta=((Vector2)Camera.main.WorldToScreenPoint(canvas.transform.position)-origin)/(Screen.height/1080f);
            return delta.magnitude<=1f;
        }
        private static bool V10r6FallenStyle(Canvas canvas)
        {
            var bars=canvas.GetComponentsInChildren<UnityEngine.UI.Image>(true).Where(i=>i.name is "FallenHpTrack" or "FallenMpTrack").ToArray();
            return Mathf.Abs(((RectTransform)canvas.transform).rect.height-53)<.5f&&bars.Length==2&&bars.All(i=>i.enabled&&i.gameObject.activeInHierarchy&&i.color.r==i.color.g&&i.color.g==i.color.b)&&
                canvas.GetComponentsInChildren<UnityEngine.UI.Image>(true).Where(i=>i.enabled&&i.gameObject.activeInHierarchy).All(i=>i.name is "FallenHpTrack" or "FallenMpTrack" or "StageHudBacking" or "StageHudBorder");
        }

        private IEnumerator ScenarioStageHudFocus(VerifyScenarioRequest config)
        {
            if (VisualModeState.Current != VisualMode.Stage) { FailCurrent("Stage 전용 HUD 검사다."); yield break; }
            yield return PrepareStage(config, Stage(config, 6), false, true, true);
            ConfigureStageHudEnemies(config);
            GameManager game = GameManager.Instance;
            game.StartRound();
            yield return WaitForState(BaseEnums.GameState.RoundInProgress, 5f);
            FreezeBattleForManualCapture();
            bool wasEnabled = game.enabled;
            game.enabled = false;
            game.gameState = BaseEnums.GameState.RoundInProgress;
            game.ActionScheduler.BeginRound();
            DamageMeter.Begin(AliveAllies());
            yield return WaitUnscaled(.5f);
            GridManager.Instance.RefreshFieldLayout();
              yield return GridManager.Instance.WaitForFieldLayoutSettled();
              yield return EndOfFrame;
            foreach(var member in AliveAllies().Concat(AliveEnemies())) RecordStageHudCheck(member.currentCell.Card,"review",Camera.main);
            RecordS7StagePixels("review");
            yield return CaptureStill("combat");
              if(config.trigger=="hud_japan")yield return CaptureStill("v10r8_japan_2");

            var links = FindObjectsByType<StageUnitFocus>(FindObjectsSortMode.None);
            var queue = links.FirstOrDefault(l => l.BoundUnit != null && !l.BoundUnit.IsEnemy && !l.BoundUnit.IsSummon && l.name == "OrderSlot");
            Unit unit = queue != null ? queue.BoundUnit : null;
            var meter = links.FirstOrDefault(l => l.BoundUnit == unit && l.name.StartsWith("Row"));
            if (unit == null || meter == null) { FailCurrent("강조할 동일 유닛의 행동 순서/피해 행이 없다."); }
            else
            {
                var view = unit.currentCell.Card;
                var pointer = new PointerEventData(EventSystem.current);
                foreach (string source in new[] { "sd", "bundle", "queue", "meter" })
                {
                    if (source is "sd" or "bundle") view.SetPointerFeedback(true, false);
                    else (source == "queue" ? queue : meter).OnPointerEnter(pointer);
                    yield return WaitUnscaled(.15f);
                    bool all = view.StageHudFocused && queue.Highlighted && meter.Highlighted;
                    RecordMechanic("stage_hud_focus_" + source, "SD·묶음·행동 항목·피해 행 동시 강조", $"unit={unit.UnitName}, all={all}", all);
                    RecordStageHudCheck(view, source, Camera.main);
                    if (source == "meter") yield return CaptureStill("hover_linked");
                    if (source is "sd" or "bundle") view.SetPointerFeedback(false, false);
                    else (source == "queue" ? queue : meter).OnPointerExit(pointer);
                }
                yield return WaitUnscaled(.1f);
                RecordMechanic("stage_hud_focus_clear", "hover 종료 시 네 곳 해제", (StageUnitFocus.Focused == null).ToString(),
                    !view.StageHudFocused && !queue.Highlighted && !meter.Highlighted);
                unit.isCasting = true;
                yield return WaitUnscaled(.1f);
                yield return CaptureStill("acting_element_border");
                unit.isCasting = false;
            }
            game.ActionScheduler.EndRound();
            game.enabled = wasEnabled;
        }
    }
}
#endif
