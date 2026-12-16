using System;
using System.Collections.Generic;
using System.Linq;
using Entities;
using Entities.View;
using UnityEngine;

namespace Managers.Stage
{
    /// <summary>VisualSD 진형 시안의 ROW·rowDist·place·slotPos. 위가 0인 1920×1080 픽셀 좌표다.</summary>
    public static class StageLayout
    {
        public const float WidthPx = 1920f, HeightPx = 1080f;
        // 30px를 월드 1로 잡는다. 인원·화면비와 무관한 무대 높이다.
        public const float WorldHeight = 36f;
        // 화면 고정 HUD는 보간 중인 카메라의 현재 줌을 매 갱신 반영한다.
        public static float ScreenPixelWorldSize(Camera camera) => 2f * camera.orthographicSize / HeightPx;
        public const float CenterX = 960f, FarY = 380f, NearY = 990f, BodyHeightPx = 250f;

        public readonly struct Slot
        {
            public readonly Vector2 Pixel;
            public readonly float Depth01, Scale;

            public Slot(Vector2 pixel, float depth01, float scale)
            {
                Pixel = pixel;
                Depth01 = depth01;
                Scale = scale;
            }
        }

        // 전열 공석 시 후열의 표시 column을 0으로 고르는 것은 호출부의 몫이다.
        public static Slot ForBattle(int side, int column, int index, int count, int otherCount)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            if (index < 0 || index >= count) throw new ArgumentOutOfRangeException(nameof(index));
            if (count > 4 || otherCount < 0 || otherCount > 4)
                throw new ArgumentOutOfRangeException(nameof(otherCount));
            if (side != -1 && side != 1) throw new ArgumentOutOfRangeException(nameof(side));
            float t = 0.5f + (index - (count - 1) * 0.5f) / 3f;
            if(column==1&&count==1&&otherCount==4)t=.4f;
            float d = BattleDistance(column, t, count, otherCount);
            return new Slot(new Vector2(CenterX + side * d, FarY + (BattleNearY(column,count,otherCount) - FarY) * t), t, DepthScale(t));
        }

        public static float BattleNearY(int column,int count,int otherCount)
        {
            int front=column==0?count:otherCount,rear=column==1?count:otherCount;
            if((front,rear)==(2,4))return column==0?1214f:1006f;
            if((front,rear)==(3,3))return column==0?1078f:1014f;
            if((front,rear)==(4,2))return column==0?1006f:774f;
            if(count==2&&otherCount==0)return 1006f;
            return (front,rear) is (1,4) or (4,1) or (2,4) or (4,2)?1006f:(front,rear)==(2,3)?998f:NearY;
        }

        public static float BattleSlope(int column,int count,int otherCount)
        {
            int front=column==0?count:otherCount,rear=column==1?count:otherCount;
            if(otherCount==0&&count==2)return 600f;
            if(front==1&&rear==4&&column==1)return 580f;
            if(front==4&&rear==1&&column==0)return 580f;
            if(front==2&&rear==3&&column==1)return 540f;
            if((front,rear)==(2,4))return column==0?520f:580f;
            if((front,rear)==(3,3))return column==0?400f:520f;
            if((front,rear)==(4,2))return column==0?504f:520f;
            return 520f;
        }

        public static float BattleDistance(int column, float t, int count, int otherCount)
        {
            if (column < 0 || column > 1) throw new ArgumentOutOfRangeException(nameof(column));
            int front = column == 0 ? count : otherCount, rear = column == 1 ? count : otherCount;
            (float f, float r) = (front, rear) switch
            {
                (_, 0) => (100f, 280f), (0, _) => (100f, 280f),
                (1, 1) => (100f, 280f), (1, 2) => (8f, 292f),
                (1, 3) => (-70f, 280f), (1, 4) => (-168f, 156f),
                (2, 1) => (-32f, 331f), (2, 2) => (-88f, 307f),
                (2, 3) => (-59f, 294f), (3, 1) => (-2f, 397f),
                (3, 2) => (15f, 404f), (4, 1) => (100f, 540f),
                (3, 3) => (18f, 300f), (2, 4) => (-86f, 152f), (4, 2) => (90f, 402f),
                (4, _) => (100f, 540f), (_, 4) => (-160f, 280f), _ => (20f, 460f)
            };
            return (column == 0 ? f : r) + BattleSlope(column,count,otherCount) * t;
        }

        public static float DepthScale(float t) => 0.84f + 0.22f * t;

        /// <summary>기준 픽셀을 직교 카메라의 월드 원점 깊이에 투영한다.</summary>
        public static Vector3 PixelToWorld(Vector2 pixel, Camera camera, bool fieldCoordinates = false)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            if (!camera.orthographic) throw new ArgumentException("직교 카메라가 필요합니다.", nameof(camera));
            float depth = camera.WorldToViewportPoint(Vector3.zero).z;
            float viewWidthPx = HeightPx * camera.aspect;
            // 진형의 기준 좌표만 예약 영역에 맞춘다. 이미 화면에서 측정한 카드 HUD·배지는 재축소하지 않는다.
            float bottom = fieldCoordinates ? UI.HUD.CommandBattlePanel.ReservedFieldBottom : 0f;
            float fieldScale = 1f - bottom;
            return camera.ViewportToWorldPoint(new Vector3(
                0.5f + (pixel.x - CenterX) / viewWidthPx * fieldScale,
                bottom + (1f - pixel.y / HeightPx) * fieldScale - (fieldCoordinates && bottom > 0 ? 80f / HeightPx : 0), depth));
        }
    }

    /// <summary>논리 칸과 깊이는 보존하고, IDLE 렌더 알파의 행 경계로 표시 위치만 보정한다.</summary>
    internal static class StageLocalSpacing
    {
        internal sealed class Entry
        {
            public Unit Unit;
            public int Side, Column, Index, Count, Other;
            public StageLayout.Slot Slot;
            public Vector2 Base, Offset;
            internal SdFrameRig RigOverride;
            internal float SourceScale;
            internal string FrameSet;
            internal SdFrameRig Rig => RigOverride != null ? RigOverride : Unit?.currentCell?.Card?.StageProxy?.Frames;
            internal Shape Body;
            internal Vector2 Crown;
            internal float Along, Outward;
            internal Vector2 Direction => new Vector2(Side * StageLayout.BattleSlope(Column, Count, Other),
                StageLayout.BattleNearY(Column, Count, Other) - StageLayout.FarY).normalized;
            internal Vector2 Move => Direction * Along + new Vector2(Side * Outward, 0);
        }
        internal sealed class Shape { public Rect Bounds; public Rect[] Rows; }
        private static readonly Dictionary<string, Shape> Shapes = new();
        private static readonly Dictionary<string, Vector2[]> Solutions = new();
        private static readonly Dictionary<Unit, Vector2> Applied = new();
        private static readonly Dictionary<(Shape, float, Rect, float), float> Hits = new();
        private static float _guard;
        private static readonly Rect[] Hud = {
            new(92,97,526,70), new(470,990,980,72), new(24,18,510,64), new(728.5f,16,463,108),
            new(10,1018,120,36), new(1790,1018,120,36), new(815,934,120,36), new(985,934,120,36),
            new(755,1014,410,50), new(755,850,410,50) };
        internal static Vector2 Offset(Unit unit) => unit != null && Applied.TryGetValue(unit, out var p) ? p : Vector2.zero;
        internal static int SolveCount { get; private set; }
        internal static string LastSearch { get; private set; } = "";

        internal static bool Resolve(List<Entry> entries, bool capture = true, bool publish = true)
        {
            if (entries.Count == 0) return true;
            if (entries.Any(e => e.Rig?.Ready != true)) return false;
            string key = string.Join(";", entries.Select(e => $"{e.Unit.ID},{e.Side},{e.Column},{e.Index},{e.Count},{e.Other},{e.Rig.FramePrefix},{e.Base}"));
            if (!Solutions.TryGetValue(key, out var offsets))
            {
                if (!capture) { if(publish)foreach (var e in entries) Applied[e.Unit] = Vector2.zero; return false; }
                // 포즈가 재생되는 동안 새 편성이 들어오면 IDLE로 돌아온 뒤 한 번 계산한다.
                if (entries.Any(e => e.Rig.CurrentPose != SdFrameRig.Pose.IDLE)) return false;
                foreach (var e in entries)
                {
                    var rig = e.Rig;
                    float parentScale = e.SourceScale>0?e.SourceScale:e.Unit.currentCell.transform.lossyScale.y;
                    e.Body = Capture(rig.Renderer, parentScale);
                    var delta = rig.CrownWorld - rig.FeetWorld;
                    e.Crown = new Vector2(delta.x, -delta.y) * (30f * e.Slot.Scale / parentScale);
                }
                SolveCount++;
                Hits.Clear(); _guard=0;
                // 먼저 사선만 쓴다. 남은 충돌에 한해서 바깥 수평 이동을 추가한다.
                if(Score(entries)>0)
                {
                    _guard=6;
                    Improve(entries, false);
                    if (Score(entries) > 0) Improve(entries, true);
                    if (Score(entries) > 0) ImproveJoint(entries);
                    if (Score(entries) > 0) ImprovePairs(entries);
                }
                offsets = entries.Select(e => e.Move).ToArray();
                LastSearch=$"score={Score(entries):R}; "+string.Join(" | ",entries.Select(e=>$"id={e.Unit.ID},side={e.Side},index={e.Index},along={e.Along:R},outward={e.Outward:R},crown={e.Crown},plate={Plate(e)},badgeCost={BadgeScore(e,entries):R}"));
                Solutions[key] = offsets;
            }
            if(publish) foreach(var dead in Applied.Keys.Where(u=>u==null).ToArray())Applied.Remove(dead);
            for (int i = 0; i < entries.Count; i++) { entries[i].Offset = offsets[i]; entries[i].FrameSet=entries[i].Rig.FramePrefix;
                if(publish)Applied[entries[i].Unit] = offsets[i]; }
            return true;
        }

        private static Shape Capture(SpriteRenderer source, float parentScale)
        {
            var sprite = source.sprite;
            Vector3 size = source.transform.lossyScale / parentScale;
            var rig = source.GetComponentInParent<SdFrameRig>();
            Vector3 delta = (source.transform.position - rig.FeetWorld) / parentScale;
            string key = $"{EntityId.ToULong(sprite.GetEntityId())}/{size}/{delta}/{source.flipX}/{source.flipY}";
            if (Shapes.TryGetValue(key, out var cached)) return cached;
            const int n = 768;
            var go = new GameObject("StageSpacingAlphaCache");
            var camera = go.AddComponent<Camera>(); camera.enabled = false; camera.orthographic = true;
            camera.orthographicSize = n / 60f; camera.aspect = 1; camera.cullingMask = 1 << 31;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.transform.position = new Vector3(0, 0, -100);
            var figure = new GameObject("StageSpacingPose") { layer = 31 };
            var renderer = figure.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
            renderer.sharedMaterial = source.sharedMaterial; renderer.flipX = source.flipX; renderer.flipY = source.flipY;
            renderer.color = Color.white; figure.transform.position = delta + new Vector3(0, -7.2f, 0);
            figure.transform.localScale = size;
            var prior = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(n, n, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var read = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            try
            {
                camera.targetTexture = rt;
                Color32[] Render(Color color) { camera.backgroundColor = color; camera.Render(); RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, n, n), 0, 0); return read.GetPixels32(); }
                var black = Render(Color.black); var white = Render(Color.white);
                var rows = new List<Rect>(); float left = n, top = n, right = 0, bottom = 0;
                for (int y = 0; y < n; y++)
                {
                    bool Opaque(int x) { int p=y*n+x;return 1f-((white[p].r-black[p].r)+(white[p].g-black[p].g)+(white[p].b-black[p].b))/765f>.35f; }
                    for(int x=0;x<n;x++)
                    {
                        if(!Opaque(x))continue;
                        int start=x;while(x+1<n&&Opaque(x+1))x++;
                        var row = new Rect(start - 384, n - y - 601, x-start+1, 1);
                        rows.Add(row); left = Mathf.Min(left, row.xMin); right = Mathf.Max(right, row.xMax);
                        top = Mathf.Min(top, row.yMin); bottom = Mathf.Max(bottom, row.yMax);
                    }
                }
                cached = new Shape { Rows = rows.OrderBy(r=>r.yMin).ToArray(), Bounds = Rect.MinMaxRect(left, top, right, bottom) };
                Shapes[key] = cached; return cached;
            }
            finally { figure.SetActive(false); RenderTexture.active = prior; RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(read); UnityEngine.Object.Destroy(go); UnityEngine.Object.Destroy(figure); }
        }

        private static Rect Shift(Rect r, Vector2 p, float scale = 1) => new(p + r.position * scale, r.size * scale);
        private static Rect Guard(Rect r) => Rect.MinMaxRect(r.xMin-_guard,r.yMin-_guard,r.xMax+_guard,r.yMax+_guard);
        private static Rect BodyGuard(Rect r)
        {float margin=_guard>0?2:0;return Rect.MinMaxRect(r.xMin-margin,r.yMin-margin,r.xMax+margin,r.yMax+margin);}
        private static Rect Plate(Entry e) => new(e.Base + e.Move + new Vector2(-84, -22), new Vector2(168, 77));
        private static Rect Bounds(Entry e) => Shift(Guard(e.Body.Bounds), e.Base + e.Move, e.Slot.Scale);
        private static float Area(Rect a, Rect b) => Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)) *
            Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
        private static float Hit(Rect rect, Entry e)
        {
            if (!rect.Overlaps(Bounds(e))) return 0;
            Rect local=new((rect.position-e.Base-e.Move)/e.Slot.Scale,rect.size/e.Slot.Scale);
            var key=(e.Body,e.Slot.Scale,local,_guard);
            if(Hits.TryGetValue(key,out float cached))return cached;
            float sum = 0;
            int lo=0,hi=e.Body.Rows.Length;
            while(lo<hi){int mid=(lo+hi)/2;if(e.Body.Rows[mid].yMax+_guard<=local.yMin)lo=mid+1;else hi=mid;}
            for(int i=lo;i<e.Body.Rows.Length;i++)
            {
                var row=Guard(e.Body.Rows[i]);if(row.yMin>=local.yMax)break;
                sum+=Area(local,row);
            }
            return Hits[key]=sum*e.Slot.Scale*e.Slot.Scale;
        }
        private static float BadgeScore(Entry e, List<Entry> all)
        {
            // 각 유닛에 원소 1개의 공간을 미리 예약한다. 부착 전후/준비 전투의 몸 좌표는 같다.
            Vector2 center = e.Base + e.Move + e.Crown;
            float Cost(Vector2 d)
            {
                var r = new Rect(center + new Vector2(-18, -46) + d, new Vector2(36, 36));
                r=Rect.MinMaxRect(r.xMin-1,r.yMin-1,r.xMax+1,r.yMax+1);
                float cost = Edge(r);
                foreach(var hud in Hud)cost+=Area(r,hud);
                foreach (var other in all) { cost += Area(r, Plate(other)); if (other != e) cost += Hit(r, other); }
                return cost;
            }
            float best = Cost(Vector2.zero); if (best == 0) return 0;
            for (int direction = 0; direction < 2; direction++) for (int x = 1; x <= 40; x++)
            { best = Mathf.Min(best, Cost(new Vector2(e.Side * (direction == 0 ? x : -x), 0))); if (best == 0) return 0; }
            for (int y = 1; y <= 16; y++) { best = Mathf.Min(best, Cost(new Vector2(0, y))); if (best == 0) return 0; }
            return best;
        }
        private static float Edge(Rect r) => 1000 * (Mathf.Max(0, 16 - r.xMin) + Mathf.Max(0, 16 - r.yMin) +
            Mathf.Max(0, r.xMax - 1904) + Mathf.Max(0, r.yMax - 1064));
        private static float Score(List<Entry> all)
        {
            float result = 0;
            foreach (var e in all)
            {
                result += Edge(Plate(e)) + Edge(Bounds(e));
                // 준비에서도 유지해야 할 대기석/하단 명령 바 공간.
                foreach (var hud in Hud)
                    result += Area(Plate(e), hud) + Hit(hud, e);
                result += BadgeScore(e, all);
            }
            for (int i = 0; i < all.Count; i++) for (int j = i + 1; j < all.Count; j++)
            {
                var a = all[i]; var b = all[j];
                result += Area(Plate(a), Plate(b)) + Hit(Plate(a), b) + Hit(Plate(b), a);
                Rect ba = Bounds(a), bb = Bounds(b);
                // 실제 행 교집합의 최소 축. bounds 전체의 교집합으로 대체하지 않는다.
                if (ba.Overlaps(bb) && Mathf.Min(Mathf.Min(ba.xMax,bb.xMax)-Mathf.Max(ba.xMin,bb.xMin),
                    Mathf.Min(ba.yMax,bb.yMax)-Mathf.Max(ba.yMin,bb.yMin)) > 29)
                {
                    float l = 1920, r = 0, t = 1080, d = 0;
                    int firstRow = 0;
                    foreach (var ar in a.Body.Rows)
                    {
                        Rect ra = Shift(BodyGuard(ar), a.Base + a.Move, a.Slot.Scale);
                        if (!ra.Overlaps(bb)) continue;
                        while (firstRow < b.Body.Rows.Length && Shift(BodyGuard(b.Body.Rows[firstRow]), b.Base+b.Move,b.Slot.Scale).yMax <= ra.yMin) firstRow++;
                        for (int row = firstRow; row < b.Body.Rows.Length; row++)
                        {
                            var br=b.Body.Rows[row];
                            Rect rb = Shift(BodyGuard(br), b.Base + b.Move, b.Slot.Scale);
                            if(rb.yMin>=ra.yMax)break;
                            if (!ra.Overlaps(rb)) continue;
                            l = Mathf.Min(l, Mathf.Max(ra.xMin, rb.xMin)); r = Mathf.Max(r, Mathf.Min(ra.xMax, rb.xMax));
                            t = Mathf.Min(t, Mathf.Max(ra.yMin, rb.yMin)); d = Mathf.Max(d, Mathf.Min(ra.yMax, rb.yMax));
                        }
                    }
                    result += Mathf.Max(0, Mathf.Min(r - l, d - t) - 29) * 100;
                }
                if (a.Side == b.Side && a.Column == b.Column && a.Index < b.Index)
                    result += Mathf.Max(0, a.Base.y + a.Move.y + 1 - b.Base.y - b.Move.y) * 10000;
            }
            return result;
        }
        private static void Improve(List<Entry> all, bool horizontal)
        {
            for (int pass = 0; pass < 5; pass++)
            {
                float initial = Score(all); if (initial == 0) return;
                foreach (var e in all.OrderByDescending(e=>e.Body.Bounds.width))
                {
                    float old = horizontal ? e.Outward : e.Along, chosen = old, best = Score(all);
                    int min = horizontal ? 0 : -48, max = horizontal ? 40 : 48;
                    for (int amount = min; amount <= max; amount += 2)
                    {
                        if (horizontal) e.Outward = amount; else e.Along = amount;
                        float score = Score(all);
                        if (score < best - .001f || Mathf.Abs(score - best) < .001f && Mathf.Abs(amount) < Mathf.Abs(chosen))
                        { best = score; chosen = amount; }
                    }
                    if (horizontal) e.Outward = chosen; else e.Along = chosen;
                }
                if (Score(all) >= initial - .001f) break;
            }
        }
        private static void ImproveJoint(List<Entry> all)
        {
            // 단일 축의 국소 최솟값에 멈췄을 때만, 같은 한도 안의 사선+바깥 후보를 함께 비교한다.
            for(int pass=0;pass<3;pass++)
            {
                float initial=Score(all);if(initial==0)return;
                foreach(var e in all.OrderByDescending(e=>e.Body.Bounds.width))
                {
                    float best=Score(all),along=e.Along,outward=e.Outward;
                    for(int a=-48;a<=48;a+=4)for(int x=0;x<=40;x+=4)
                    {
                        e.Along=a;e.Outward=x;float score=Score(all);
                        if(score<best-.001f){best=score;along=a;outward=x;}
                    }
                    e.Along=along;e.Outward=outward;
                }
                if(Score(all)>=initial-.001f)break;
            }
        }
        private static void ImprovePairs(List<Entry> all)
        {
            for(int pass=0;pass<2;pass++)
            {
                float initial=Score(all);if(initial==0)return;
                for(int i=0;i<all.Count;i++)for(int j=i+1;j<all.Count;j++)
                {
                    var a=all[i];var b=all[j];if(a.Side!=b.Side)continue;
                    float best=Score(all),aa=a.Along,ax=a.Outward,ba=b.Along,bx=b.Outward;
                    float oldAA=aa,oldAX=ax,oldBA=ba,oldBX=bx;
                    void Try(float da,float dx,float db,float dy)
                    {
                        a.Along=Mathf.Clamp(da,-48,48);a.Outward=Mathf.Clamp(dx,0,40);
                        b.Along=Mathf.Clamp(db,-48,48);b.Outward=Mathf.Clamp(dy,0,40);
                        float score=Score(all);if(score<best-.001f){best=score;aa=a.Along;ax=a.Outward;ba=b.Along;bx=b.Outward;}
                    }
                    // 한쪽을 열 사선으로 벌리면서 다른 쪽의 바깥 이동을 되돌리는 후보도 포함한다.
                    for(int d=-16;d<=16;d+=4)for(int x=0;x<=40;x+=4)
                    {Try(oldAA+d,oldAX,oldBA,x);Try(oldAA,x,oldBA+d,oldBX);}
                    for(int d=-16;d<=16;d+=4)for(int e=-16;e<=16;e+=4)Try(oldAA+d,oldAX,oldBA+e,oldBX);
                    for(int x=0;x<=40;x+=4)for(int y=0;y<=40;y+=4)Try(oldAA,x,oldBA,y);
                    a.Along=aa;a.Outward=ax;b.Along=ba;b.Outward=bx;
                    if(best==0)return;
                }
                if(Score(all)>=initial-.001f)break;
            }
        }
    }
}
