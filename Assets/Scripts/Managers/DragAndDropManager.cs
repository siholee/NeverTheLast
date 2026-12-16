using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Entities;
using Entities.View;
using BaseClasses;
using static BaseClasses.BaseEnums;
using Managers.Stage;

namespace Managers
{
    public class DragAndDropManager : MonoBehaviour
    {
        public static DragAndDropManager Instance { get; private set; }
        
        [Header("Drag & Drop Settings")]
        public LayerMask cellLayerMask = -1; // 모든 레이어
        
        [Header("Visual Feedback")]
        public float dragAlpha = 0.6f; // 드래그 중인 스프라이트 투명도
        
        private bool isDragging = false;
        private Unit draggedUnit = null;
        private Cell sourceCell = null;
        private Camera mainCamera;
        
        // 드래그 중인 유닛의 시각적 표현
        private GameObject dragPreview = null;
        private SpriteRenderer dragPreviewRenderer = null;
        private Vector2 dragScreenPosition;
        private Vector3 previewGrabOffset;
        private bool hasExternalPointer;
        private Cell hoveredDropCell;
        public Unit DraggedUnit => draggedUnit;
        public bool CanDropOn(Cell cell) => isDragging && IsValidDropTarget(cell);
        
        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                
                // 셀·카메라 참조는 Game 씬과 함께 수명을 끝낸다.
                
                // 드래그 프리뷰를 미리 생성 (비활성화 상태로)
                CreateDragPreview();
            }
            else
            {
                Destroy(gameObject);
                return;
            }
            
            mainCamera = Camera.main;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ReleaseSourceRing();
        }
        
        public void StartDrag(Cell cell)
        {
            StartDrag(cell, default, false);
        }

        /// <summary>터치 등 외부 포인터의 현재 화면 좌표로 드래그를 시작한다.</summary>
        public void StartDrag(Cell cell, Vector2 screenPosition)
        {
            StartDrag(cell, screenPosition, true);
        }

        private void StartDrag(Cell cell, Vector2 screenPosition, bool externalPointer)
        {
            if (cell == null || !cell.isOccupied || cell.unit == null) return;
            
            Unit unit = cell.unit.GetComponent<Unit>();
            if (unit == null || !unit.isActive) return;
            
            // 라운드 진행 중에는 벤치에 있는 유닛만 드래그 가능
            if (GameManager.Instance != null && GameManager.Instance.gameState == GameState.RoundInProgress)
            {
                // GridManager를 통해 벤치 셀인지 확인
                if (!GridManager.Instance.IsBenchCell(cell))
                {
                    Debug.Log($"라운드 진행 중에는 벤치에 있는 유닛만 이동할 수 있습니다.");
                    return;
                }
            }
            
            Managers.UI.Core.UITooltip.HideAny();
            isDragging = true;
            draggedUnit = unit;
            sourceCell = cell;
            hasExternalPointer = externalPointer;
            if (externalPointer) dragScreenPosition = screenPosition;

            // 기본 준비 화면은 실제 점유 카드만 보여 빈 칸 콜라이더가 꺼져 있다. 드래그가 시작된
            // 그 프레임에 배치판을 펼쳐야 빠르게 끌어 놓는 입력도 빈 칸을 정상 대상으로 찾는다.
            RefreshDragLayout();
            
            // 드래그 프리뷰 설정 및 활성화
            SetupDragPreview(unit);
            if (Managers.Stage.VisualModeState.Current == Managers.Stage.VisualMode.Stage)
                StartCoroutine(RefreshStagePreview(unit));
            
            // 원본 유닛을 반투명하게 만들기
            SetUnitAlpha(unit, .30f);
            MoveDragPreview(CurrentPointerPosition());
            BeginFormationDrag();
        }

        private IEnumerator RefreshStagePreview(Unit unit)
        {
            // 배치 전환 직후에는 같은 칸의 SD 렌더러가 이전 바인딩을 보여 줄 수 있다.
            yield return null;
            if (!isDragging || draggedUnit != unit) yield break;
            SetupDragPreview(unit);
            MoveDragPreview(CurrentPointerPosition());
        }
        
        public void EndDrag()
        {
            EndDrag(CurrentPointerPosition());
        }

        public void EndDrag(Vector2 screenPosition)
        {
            if (!isDragging || draggedUnit == null) return;

            dragScreenPosition = screenPosition;
            UpdateDropTarget(screenPosition);
            if (formationColumn!=0) CommitFormationInsert();
            else if (hoveredDropCell != null) HandleDrop(hoveredDropCell);
            
            FinishDrag();
        }

        /// <summary>OS가 터치를 취소했거나 모달 UI 위에서 놓았을 때 이동 없이 원상 복구한다.</summary>
        public void CancelDrag()
        {
            if (!isDragging) return;
            FinishDrag();
        }

        public void UpdateDragPointer(Vector2 screenPosition)
        {
            if (!isDragging) return;
            hasExternalPointer = true;
            dragScreenPosition = screenPosition;
            MoveDragPreview(screenPosition);
            UpdateDropTarget(screenPosition);
        }

        private void FinishDrag()
        {
            EndFormationDrag();
            Managers.UI.Core.TooltipTrigger.SuppressAfterDrop(CurrentPointerPosition());
            SetHoveredDropCell(null);
            // 드래그 프리뷰 숨기기 및 원본 유닛 복원
            HideDragPreview();
            if (draggedUnit != null)
            {
                SetUnitAlpha(draggedUnit, 1.0f);
            }
            
            // 드래그 상태 초기화
            isDragging = false;
            draggedUnit = null;
            sourceCell = null;
            hasExternalPointer = false;
            RefreshDragLayout();
        }
        
        public bool HandlePointerCancel(bool pressed)
        {
            if(!isDragging || !pressed)return false;
            CancelDrag();return true;
        }
        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if(HandlePointerCancel(UnityEngine.InputSystem.Mouse.current?.rightButton.wasPressedThisFrame==true))return;
#else
            if(HandlePointerCancel(Input.GetMouseButtonDown(1)))return;
#endif
            // 드래그 중일 때 프리뷰를 마우스 위치로 이동
            if (isDragging && dragPreview != null)
            {
                Vector2 pointer = CurrentPointerPosition();
                MoveDragPreview(pointer);
                UpdateDropTarget(pointer);
                AdvanceFormationPreview();
            }
        }

        private void MoveDragPreview(Vector2 screenPosition)
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null || dragPreview == null) return;
            Vector3 point = new(screenPosition.x, screenPosition.y, -mainCamera.transform.position.z);
            dragPreview.transform.position = mainCamera.ScreenToWorldPoint(point)+previewGrabOffset;
            UpdateDestinationPreview();
        }

        /// <summary>
        /// 확대된 카드·바닥 콜라이더가 겹쳐도 포인터와 가장 가까운 실제 셀을 고른다.
        /// 단일 Raycast의 첫 결과만 쓰면 자식 콜라이더나 원래 칸이 먼저 맞아 드롭이 조용히 취소됐다.
        /// </summary>
        private void UpdateDropTarget(Vector2 screenPosition)
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null)
            {
                SetHoveredDropCell(null);
                return;
            }

            Vector3 point = new(screenPosition.x, screenPosition.y, -mainCamera.transform.position.z);
            Vector3 world = mainCamera.ScreenToWorldPoint(point);
            if (UpdateFormationTarget(screenPosition)) return;
            Collider2D[] hits = Physics2D.OverlapPointAll(world, cellLayerMask);
            Cell best = null;
            float bestDistance = float.PositiveInfinity;

            foreach (Collider2D hit in hits)
            {
                Cell cell = hit.GetComponent<Cell>();
                if (cell == null) cell = hit.GetComponentInParent<Cell>();
                if (cell == null || !cell.gameObject.activeInHierarchy) continue;

                float distance = ((Vector2)cell.transform.position - (Vector2)world).sqrMagnitude;
                bool valid = IsValidDropTarget(cell);
                bool bestValid = best != null && IsValidDropTarget(best);
                if ((valid && !bestValid) || (valid == bestValid && distance < bestDistance))
                {
                    best = cell;
                    bestDistance = distance;
                }
            }

            if(FormationDrag)
            {
                var hitUnit=FormationRow(-1).Concat(FormationRow(-2)).Where(u=>u!=draggedUnit).FirstOrDefault(u=>
                {
                    var renderer=u.currentCell.Card?.StageProxy?.Frames?.Renderer;if(renderer==null)return false;
                    var bounds=renderer.bounds;bounds.center+=formationOrigins.GetValueOrDefault(u,u.currentCell.transform.position)-u.currentCell.transform.position;Vector2 a=mainCamera.WorldToScreenPoint(bounds.min),b=mainCamera.WorldToScreenPoint(bounds.max);
                    return Rect.MinMaxRect(a.x,a.y,b.x,b.y).Contains(screenPosition);
                });
                if(hitUnit!=null)best=hitUnit.currentCell;
            }
            SetHoveredDropCell(best);
            PreviewFormationSwap(best);
        }

        private void SetHoveredDropCell(Cell cell)
        {
            if (hoveredDropCell == cell)
            {
                if (cell != null) cell.SetDropTargetFeedback(true, IsValidDropTarget(cell));
                return;
            }

            if (hoveredDropCell != null) hoveredDropCell.SetDropTargetFeedback(false, false);
            hoveredDropCell = cell;
            if (hoveredDropCell != null)
                hoveredDropCell.SetDropTargetFeedback(true, IsValidDropTarget(hoveredDropCell));
            UpdateDestinationPreview();
        }

        private Vector2 CurrentPointerPosition()
        {
            if (hasExternalPointer) return dragScreenPosition;
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
#else
            return Input.mousePosition;
#endif
        }
        
        private void HandleDrop(Cell targetCell)
        {
            // 유효한 이동인지 확인 (라운드 진행 중에는 벤치만, 다른 상태에서는 벤치 또는 필드)
            bool isValidMove = IsValidDropTarget(targetCell);
            
            if (!isValidMove)
            {
                if (GameManager.Instance != null && GameManager.Instance.gameState == GameState.RoundInProgress)
                {
                    Debug.Log("라운드 진행 중에는 벤치에서 벤치로만 유닛을 이동할 수 있습니다.");
                }
                else
                {
                    Debug.Log("유효하지 않은 이동 위치입니다.");
                }
                return;
            }
            
            // 같은 셀에 드롭한 경우
            if (targetCell == sourceCell)
            {
                Debug.Log("같은 위치로 이동했습니다.");
                return;
            }
            
            // 대상 셀에 다른 유닛이 있는 경우 위치 교환
            if (targetCell.isOccupied && targetCell.unit != null)
            {
                SwapUnits(sourceCell, targetCell);
            }
            else
            {
                // 단순 이동
                MoveUnit(sourceCell, targetCell);
            }
        }
        
        private bool IsValidDropTarget(Cell targetCell)
        {
            if (targetCell == null || GridManager.Instance == null) return false;
            // 라운드 진행 중에는 벤치만 유효한 드롭 대상
            if (GameManager.Instance != null && GameManager.Instance.gameState == GameState.RoundInProgress)
            {
                return IsBenchCell(targetCell);
            }
            
            // 다른 상태에서는 기존 로직 유지 (필드의 x좌표가 음수인 셀이거나 벤치의 셀)
            bool isNegativeXField = targetCell.xPos < 0;
            bool isBenchCell = IsBenchCell(targetCell);
            
            return (isNegativeXField || isBenchCell) && GridManager.Instance.CanRelocateAlly(draggedUnit, targetCell);
        }
        
        private bool IsBenchCell(Cell cell)
        {
            // GridManager의 IsBenchCell 메서드 사용
            return GridManager.Instance != null && GridManager.Instance.IsBenchCell(cell);
        }
        
        // 이동과 교환은 같은 Unit 오브젝트를 옮긴다. 예전처럼 끄고 새로 스폰하면
        // 레벨 · 현재 체력이 데이터 초기값으로 돌아갔다(GridManager.RelocateUnit).
        private void SwapUnits(Cell sourceCell, Cell targetCell)
        {
            Unit sourceUnit = sourceCell.unit.GetComponent<Unit>();
            if (sourceUnit == null || targetCell.unit.GetComponent<Unit>() == null) return;
            // 끄는 동안 흐리게 만든 초상화는 원래 칸의 렌더러다. 옮기기 전에 되돌려야 그 칸에 남지 않는다.
            SetUnitAlpha(sourceUnit, 1f);
            GridManager.Instance.RelocateUnit(sourceUnit, targetCell);
        }

        private void MoveUnit(Cell sourceCell, Cell targetCell)
        {
            Unit unit = sourceCell.unit.GetComponent<Unit>();
            if (unit == null) return;
            SetUnitAlpha(unit, 1f);
            GridManager.Instance.RelocateUnit(unit, targetCell);
        }

        private void CreateDragPreview()
        {
            // 드래그 프리뷰 오브젝트 생성
            dragPreview = new GameObject("DragPreview");
            dragPreviewRenderer = dragPreview.AddComponent<SpriteRenderer>();
            
            // 비활성화 상태로 시작
            dragPreview.SetActive(false);
        }
        
        private void SetupDragPreview(Unit unit)
        {
            SetupDestinationPreview(unit);
        }

        private bool previewIsStage;
        private bool previewReady;
        private Entities.View.StageFigure previewFigure;

        private void SetupDestinationPreview(Unit unit)
        {
            previewReady = false;
            UpdateDestinationPreview();
            bool bench = IsBenchCell(sourceCell);
            var stage = Effects.Vfx.CardMotion.ViewOf(unit)?.StageProxy;
            Vector3 feet = stage?.Frames != null ? stage.Frames.FeetWorld : sourceCell.transform.position +
                (bench || VisualModeState.Current != VisualMode.Stage ? Vector3.down * Cell.CardSize * .5f * sourceCell.transform.lossyScale.y : Vector3.zero);
            ShowSourceRing(feet, stage != null);
        }

        private void UpdateDestinationPreview()
        {
            if (draggedUnit == null || dragPreview == null) return;
            Cell destination = hoveredDropCell != null ? hoveredDropCell : sourceCell;
            bool stage = VisualModeState.Current == VisualMode.Stage && (FormationDrag || formationGhost.HasValue || !IsBenchCell(destination));
            if (!previewReady || previewIsStage != stage)
            {
                foreach (Transform child in dragPreview.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
                previewFigure = null;
                dragPreview.transform.localScale = Vector3.one;
                dragPreviewRenderer.sprite = null;
                if (stage)
                {
                    var root = new GameObject("DestinationStageFigure");
                    root.transform.SetParent(dragPreview.transform, false);
                    previewFigure = root.AddComponent<Entities.View.StageFigure>();
                    Sprite portrait = Helpers.SpriteResource.LoadPortrait(draggedUnit.PortraitPath);
                    Sprite standing = Helpers.SpriteResource.LoadStanding(portrait.name.Replace("_PORTRAIT", "_STANDING")) ?? portrait;
                    previewFigure.Configure(standing, draggedUnit, root.transform);
                    previewFigure.ApplyDepth(500, sourceCell.DepthLayerId);
                    previewFigure.ApplyAppearance(new Color(1f,1f,1f,.70f),0f,false,Color.clear);
                }
                else
                {
                    dragPreviewRenderer.sprite = sourceCell.portraitRenderer.sprite;
                    dragPreviewRenderer.color = new Color(1f,1f,1f,.70f);
                    dragPreviewRenderer.sortingLayerID = sourceCell.DepthLayerId;
                    dragPreviewRenderer.sortingOrder = 500;
                }
                previewIsStage = stage;
                previewReady = true;
            }
            dragPreview.SetActive(true);
            previewGrabOffset = Vector3.zero;
            dragPreview.transform.position = destination.transform.position;
            if (stage)
            {
                float scale = formationGhostScale>0?formationGhostScale:destination.transform.lossyScale.y;
                dragPreview.transform.localScale = Vector3.one * scale;
                if(formationGhost.HasValue) dragPreview.transform.position=formationGhost.Value;
            }
            else
            {
                Vector3 size = dragPreviewRenderer.sprite.bounds.size;
                float fit = Mathf.Min(Cell.CellSize*.80f/size.x,Cell.CellSize*.80f/size.y);
                dragPreview.transform.localScale = Vector3.one * fit * destination.transform.lossyScale.x;
            }
        }

        // 논리 칸은 놓을 때만 바꾼다. 미리보기는 셀의 표시 위치만 보간한다.
        private sealed class FormationMark { public int Column, Index; public Vector3 Point; public SpriteRenderer Renderer; }
        private readonly List<FormationMark> formationMarks = new();
        private readonly Dictionary<Unit,Vector3> formationOrigins = new(), formationTargets = new();
        private readonly Dictionary<Unit,float> formationScales = new(), formationScaleOrigins = new();
        private readonly Dictionary<Unit,Vector3> formationTweenFrom = new();
        private readonly Dictionary<Unit,float> formationTweenScales = new();
        private float formationTweenAt;
        private int formationColumn, formationIndex;
        public string FormationTargetDescription => $"column={formationColumn}; index={formationIndex}; source={sourceCell?.name}; ghost={formationGhost}";
        private Vector3? formationGhost;
        private float formationGhostScale;
        private bool FormationDrag => isDragging && VisualModeState.Current==VisualMode.Stage &&
            GameManager.Instance?.gameState==GameState.Preparation && draggedUnit!=null && !draggedUnit.IsEnemy;
        public IReadOnlyList<Vector3> FormationInsertionPoints(int column) => formationMarks.Where(m=>m.Column==column).Select(m=>m.Point).ToArray();
        private List<Unit> FormationRow(int column) => GridManager.Instance.heroList.Where(u=>u!=null&&u.isActive&&u.currentCell!=null&&u.currentCell.yPos>0&&u.currentCell.xPos==column).OrderBy(u=>u.currentCell.yPos).ToList();
        private void RefreshDragLayout()
        {
            if(VisualModeState.Current==VisualMode.Stage)GridManager.Instance?.RefreshFieldLayout();
            else GridManager.Instance?.TransitionPlacementLayout();
        }
        private void BeginFormationDrag()
        {
            if(!FormationDrag)return;
            foreach(var u in GridManager.Instance.heroList.Where(u=>u!=null&&u.currentCell?.yPos>0)) {formationOrigins[u]=u.currentCell.transform.position;formationScaleOrigins[u]=u.currentCell.transform.localScale.y;}
            foreach(int col in new[]{-1,-2})
            {
                var row=FormationRow(col); row.Remove(draggedUnit);
                if(row.Count>=4)continue;
                int other=FormationRow(col==-1?-2:-1).Count(u=>u!=draggedUnit);
                if(sourceCell.yPos==0&&GridManager.Instance.ActiveAllyFieldCount>=CharacterSelectionManager.MaxSelection)continue;
                for(int k=0;k<=row.Count;k++)
                {
                    int display=col==-2&&other==0?0:-col-1;
                    var slot=StageLayout.ForBattle(-1,display,k,row.Count+1,other);
                    var candidateRows=new Dictionary<int,List<Unit>>{{-1,FormationRow(-1)},{-2,FormationRow(-2)}};
                    candidateRows[-1].Remove(draggedUnit);candidateRows[-2].Remove(draggedUnit);candidateRows[col].Insert(k,draggedUnit);
                    var adjusted=GridManager.Instance.StageFormationPreview(candidateRows,draggedUnit,previewFigure?.Frames);
                    if(adjusted.TryGetValue(draggedUnit,out var corrected))slot=corrected;
                    var go=new GameObject("StageInsertionMark");go.transform.SetParent(transform,false);
                    var renderer=go.AddComponent<SpriteRenderer>();renderer.sprite=Cell.StageInsertionMarkSprite(false);
                    renderer.color=Color.white;renderer.sortingOrder=-500;
                    go.transform.position=StageLayout.PixelToWorld(slot.Pixel,Camera.main);
                    // 발끝을 덮는 정보판 아래 바닥에 표식을 둔다. 삽입 대상/미리보기 좌표는 원래 slot을 쓴다.
                    Vector3 screen=Camera.main.WorldToScreenPoint(go.transform.position);screen.y=Mathf.Max(32f,screen.y-70f);
                    go.transform.position=Camera.main.ScreenToWorldPoint(screen);
                    go.transform.localScale=Vector3.one*(Camera.main.orthographicSize*2f/Screen.height*50f);
                    formationMarks.Add(new FormationMark{Column=col,Index=k,Point=go.transform.position,Renderer=renderer});
                }
            }
        }
        private bool UpdateFormationTarget(Vector2 screen)
        {
            if(!FormationDrag)return false;
            foreach(var m in formationMarks){m.Renderer.sprite=Cell.StageInsertionMarkSprite(false);m.Renderer.transform.localScale=Vector3.one*(Camera.main.orthographicSize*2f/Screen.height*50f);}
            if(formationSwapRing!=null)formationSwapRing.enabled=false;
            // 직접 유닛 위는 교체다. 발 표식은 삽입이다.
            var mark=formationMarks.OrderBy(m=>Vector2.Distance(Camera.main.WorldToScreenPoint(m.Point),screen)).FirstOrDefault();
            if(mark!=null)
            {
                Vector2 p=Camera.main.WorldToScreenPoint(mark.Point);
                if(Mathf.Abs(screen.x-p.x)<=45f&&Mathf.Abs(screen.y-p.y)<=15f)
                {
                    mark.Renderer.sprite=Cell.StageInsertionMarkSprite(true);mark.Renderer.transform.localScale*=1.1f;
                    if(formationColumn!=mark.Column||formationIndex!=mark.Index)
                    {
                        formationColumn=mark.Column;formationIndex=mark.Index;SetHoveredDropCell(null);
                        var rows=new Dictionary<int,List<Unit>>{{-1,FormationRow(-1)},{-2,FormationRow(-2)}};
                        rows[-1].Remove(draggedUnit);rows[-2].Remove(draggedUnit);rows[mark.Column].Insert(mark.Index,draggedUnit);
                        SetFormationTargets(rows);
                    }
                    return true;
                }
            }
            if(formationColumn!=0){formationColumn=0;ResetFormationTargets();}
            return false;
        }
        private void PreviewFormationSwap(Cell target)
        {
            if(!FormationDrag||formationColumn!=0)return;
            if(target==null||target==sourceCell||!target.isOccupied||target.yPos==0||!IsValidDropTarget(target)){ResetFormationTargets();return;}
            var other=target.unit.GetComponent<Unit>();
            if(formationSwapRing==null){var ring=new GameObject("StageSwapTargetRing");ring.transform.SetParent(transform,false);formationSwapRing=ring.AddComponent<SpriteRenderer>();formationSwapRing.sprite=Cell.StageInsertionMarkSprite(true,true);formationSwapRing.sortingOrder=-450;}
            formationSwapUnit=other;
            formationSwapRing.transform.position=target.transform.position;
            formationSwapRing.transform.localScale=Vector3.one*(Camera.main.orthographicSize*2f/Screen.height*50f);
            formationSwapRing.enabled=true;
            var rows=new Dictionary<int,List<Unit>>{{-1,FormationRow(-1)},{-2,FormationRow(-2)}};
            foreach(var row in rows.Values)for(int i=0;i<row.Count;i++)row[i]=row[i]==draggedUnit?other:row[i]==other?draggedUnit:row[i];
            SetFormationTargets(rows);
        }
        private void SetFormationTargets(Dictionary<int,List<Unit>> rows)
        {
            var points=new Dictionary<Unit,Vector3>();var scales=new Dictionary<Unit,float>();
            var adjusted=GridManager.Instance.StageFormationPreview(rows,draggedUnit,previewFigure?.Frames);
            formationGhost=null;formationGhostScale=0;
            foreach(int col in new[]{-1,-2})for(int i=0;i<rows[col].Count;i++)
            {
                var u=rows[col][i];int other=rows[col==-1?-2:-1].Count;
                var slot=StageLayout.ForBattle(-1,col==-2&&other==0?0:-col-1,i,rows[col].Count,other);
                if(adjusted.TryGetValue(u,out var corrected))slot=corrected;
                var point=StageLayout.PixelToWorld(slot.Pixel,Camera.main);
                if(u==draggedUnit){formationGhost=point;formationGhostScale=slot.Scale;}
                else {points[u]=point;scales[u]=slot.Scale;}
            }
            AssignFormationTargets(points,scales);
        }
        private void AssignFormationTargets(Dictionary<Unit,Vector3> points,Dictionary<Unit,float> scales)
        {
            if(points.Count==formationTargets.Count&&points.All(p=>formationTargets.TryGetValue(p.Key,out var old)&&old==p.Value&&formationScales[p.Key]==scales[p.Key]))return;
            formationTargets.Clear();formationScales.Clear();formationTweenFrom.Clear();formationTweenScales.Clear();
            foreach(var pair in points)
            {
                formationTargets[pair.Key]=pair.Value;formationScales[pair.Key]=scales[pair.Key];
                formationTweenFrom[pair.Key]=pair.Key.currentCell.transform.position;
                formationTweenScales[pair.Key]=pair.Key.currentCell.transform.localScale.y;
            }
            formationTweenAt=Time.unscaledTime;
        }
        private void ResetFormationTargets()
        {
            AssignFormationTargets(new Dictionary<Unit,Vector3>(formationOrigins),new Dictionary<Unit,float>(formationScaleOrigins));
            formationGhost=null;formationGhostScale=0;
        }
        private void AdvanceFormationPreview()
        {
            if(!FormationDrag)return;
            float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-formationTweenAt)/.12f));
            foreach(var pair in formationTargets)
            {
                if(pair.Key==null||pair.Key.currentCell==null||pair.Key==draggedUnit)continue;
                var cell=pair.Key.currentCell;
                cell.transform.position=Vector3.Lerp(formationTweenFrom[pair.Key],pair.Value,t);
                pair.Key.transform.position=cell.transform.position;
                cell.transform.localScale=Vector3.one*Mathf.Lerp(formationTweenScales[pair.Key],formationScales[pair.Key],t);
            }
            UpdateDestinationPreview();
            if(formationSwapRing!=null&&formationSwapRing.enabled&&formationSwapUnit?.currentCell!=null)
            {
                var camera=Camera.main;var point=camera.WorldToScreenPoint(formationSwapUnit.currentCell.transform.position);
                Rect Box(SpriteRenderer r){Vector2 a=camera.WorldToScreenPoint(r.bounds.min),b=camera.WorldToScreenPoint(r.bounds.max);return Rect.MinMaxRect(a.x,a.y,b.x,b.y);}
                var avoid=formationMarks.Select(m=>Box(m.Renderer)).ToList();
                avoid.AddRange(UnitCardView.ActiveCards.Where(v=>v.BoundUnit?.IsOnField==true&&v.BoundUnit!=draggedUnit).Select(v=>v.StageHudHitRect(camera)));
                foreach(var rect in FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(r=>r.name is "PreparationPanel" or "TreasurySurface" or "InfoBand").Where(r=>r.GetComponentsInParent<CanvasGroup>().All(g=>g.alpha>.01f)))
                {var corners=new Vector3[4];rect.GetWorldCorners(corners);Vector2 a=RectTransformUtility.WorldToScreenPoint(null,corners[0]),b=RectTransformUtility.WorldToScreenPoint(null,corners[2]);avoid.Add(Rect.MinMaxRect(a.x,a.y,b.x,b.y));}
                foreach(var offset in new[]{new Vector2(0,-85),new Vector2(0,-125),new Vector2(160,-20),new Vector2(-160,-20),new Vector2(160,-85),new Vector2(-160,-85)})
                {
                    Vector3 center=point+(Vector3)offset;var box=new Rect(center.x-67.5f,center.y-22.5f,135,45);
                    if(box.xMin<16||box.yMin<16||box.xMax>Screen.width-16||box.yMax>Screen.height-16||avoid.Any(r=>r.Overlaps(box)))continue;
                    formationSwapRing.transform.position=camera.ScreenToWorldPoint(center);break;
                }
            }
        }
        private void CommitFormationInsert()
        {
            var grid=GridManager.Instance;var row=FormationRow(formationColumn);row.Remove(draggedUnit);
            if(row.Count>=4)return;
            row.Insert(Mathf.Clamp(formationIndex,0,row.Count),draggedUnit);
            var ys=row.Where(u=>u!=draggedUnit||sourceCell.yPos>0&&sourceCell.xPos==formationColumn).Select(u=>u.currentCell.yPos).ToList();
            if(ys.Count<row.Count)ys.Add(Enumerable.Range(grid.yMin,grid.yMax-grid.yMin+1).First(y=>!ys.Contains(y)));
            ys.Sort();SetUnitAlpha(draggedUnit,1f);
            for(int i=0;i<row.Count;i++)
            {
                var target=grid.GetFieldCell(formationColumn,ys[i]);
                if(row[i].currentCell!=target)grid.RelocateUnit(row[i],target);
            }
        }
        private void EndFormationDrag()
        {
            if(formationSwapRing!=null)formationSwapRing.enabled=false;
            formationSwapUnit=null;
            foreach(var m in formationMarks)if(m.Renderer!=null){m.Renderer.gameObject.SetActive(false);Destroy(m.Renderer.gameObject);}
            formationTweenFrom.Clear();formationTweenScales.Clear();formationScales.Clear();formationScaleOrigins.Clear();formationMarks.Clear();formationOrigins.Clear();formationTargets.Clear();formationColumn=0;formationGhost=null;formationGhostScale=0;
        }

        private SpriteRenderer sourceRing;
        private SpriteRenderer formationSwapRing;
        private Unit formationSwapUnit;
        private void ShowSourceRing(Vector3 feet, bool stage)
        {
            if (sourceRing == null)
            {
                var ring = new GameObject("PickedSourceRing");
                ring.transform.SetParent(transform, false);
                sourceRing = ring.AddComponent<SpriteRenderer>();
            }
            ReleaseSourceRing();
            bool bench = IsBenchCell(sourceCell);
            float px = Camera.main.orthographicSize*2f/Screen.height;
            int card = Mathf.RoundToInt(Cell.CardSize * sourceCell.transform.lossyScale.x / px);
            int w = bench ? card + 24 : stage ? 194 : 140, h = bench ? card + 24 : stage ? 70 : 48;
            bool cardBench = bench && Managers.Stage.VisualModeState.Current == Managers.Stage.VisualMode.Card;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                Vector2 p = new(x-(w-1)*.5f,y-(h-1)*.5f);
                Vector2 r = new((w-24)*.5f,(h-24)*.5f);
                Vector2 q = new(p.x/r.x,p.y/r.y);
                float distance = (q.magnitude-1f) / Mathf.Max(.001f,new Vector2(q.x/r.x,q.y/r.y).magnitude);
                if (bench)
                {
                    float radius = 18f*5f*sourceCell.transform.lossyScale.x/(100f*px);
                    Vector2 d = new(Mathf.Abs(p.x)-r.x+radius,Mathf.Abs(p.y)-r.y+radius);
                    distance = Vector2.Max(d,Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x,d.y),0f)-radius;
                }
                float edge = Mathf.Clamp01(1.5f-Mathf.Abs(distance));
                float glow = distance > 1f && distance < 11f ? .85f*Mathf.Pow(1f-(distance-1f)/10f,2f) : 0f;
                texture.SetPixel(x,y,new Color(201f/255f,168f/255f,90f/255f,Mathf.Max(edge,glow)));
            }
            texture.Apply();
            sourceRing.sprite = Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),100f);
            sourceRing.transform.position=bench ? sourceCell.transform.position : feet;
            sourceRing.transform.localScale=Vector3.one*(100f*px);
            sourceRing.sortingLayerID=sourceCell.DepthLayerId;
            // 닫힌 틀은 원화 뒤, 원소 원·NEW 아래에 둔다. 발밑 링의 기존 순서는 유지한다.
            sourceRing.sortingOrder=cardBench ? sourceCell.DepthOrder+1 : 1000;
            sourceRing.enabled=true;
        }

        private void ReleaseSourceRing()
        {
            if (sourceRing == null || sourceRing.sprite == null) return;
            var sprite = sourceRing.sprite;
            sourceRing.sprite = null;
            Destroy(sprite.texture);
            Destroy(sprite);
        }

        private void HideDragPreview()
        {
            if (sourceRing != null) sourceRing.enabled = false;
            if (dragPreview != null)
            {
                dragPreview.SetActive(false);
            }
        }
        
        private void SetUnitAlpha(Unit unit, float alpha)
        {
            if (unit == null) return;
            
            SpriteRenderer renderer = unit.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                Color color = renderer.color;
                color.a = alpha;
                renderer.color = color;
            }
            
            // Cell의 portrait 렌더러도 함께 변경
            if (unit.currentCell != null && unit.currentCell.portraitRenderer != null)
            {
                Color portraitColor = unit.currentCell.portraitRenderer.color;
                portraitColor.a = alpha;
                unit.currentCell.portraitRenderer.color = portraitColor;
            }
        }
        
        public bool IsDragging()
        {
            return isDragging;
        }
    }
}
