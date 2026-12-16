using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Entities;
using Effects.Vfx.Presets;
using Managers;
using UnityEngine;

namespace Effects.Vfx
{
    /// <summary>구매 Handpaint 시트 + 매 프레임 갱신하는 48분할 검기/꽃잎. 판정은 정점에서 한 번만 연다.</summary>
    public static class NordFx
    {
        private static readonly Color Ember = new(1f, .58f, .42f, 1f);
        private static readonly Color Gold = new(1f, .91f, .71f, 1f);
        private static readonly Color Mint = new(.40f, .79f, .63f, 1f);
        private static readonly Color EmberEdge = new(.67f, .29f, .32f, 1f);
        private static readonly Color LeafEdge = new(.22f, .48f, .42f, 1f);
        private static readonly Color Spring = new(.95f, .96f, .75f, 1f);
        private static HandpaintSheet Slow(HandpaintSheet sheet, float duration)
            => new(sheet.Name, sheet.Columns, sheet.Rows, sheet.Columns * sheet.Rows / duration, sheet.Pivot);

        public static IEnumerator SurtrStrike(Unit caster, Unit target, Action impact)
            => CardMotion.ContactSequence(caster, new[] { target }, SurtrStrikeCore(caster, target, impact), area: false, enabled: true);

        private static IEnumerator SurtrStrikeCore(Unit caster, Unit target, Action impact)
        {
            if (caster == null || target == null) { impact?.Invoke(); yield break; }
            CardMotion.Throw(caster, target, .45f);
            PurchasedArcherFx.RosterPreparation(caster, target, attack:true);
            var blade=HeavyGreatbladeFx.BeginSlash(caster,target);
            // 원래 4셀/.05초 정점 대기는 판정 시계로 남기고, 실제 구매 코어는 그 콜백에서만 연다.
            yield return HandpaintFx.PlayHit(target, Slow(HandpaintFx.Slash1RedSlow, .36f), new Vector2(1.05f, .98f), Color.clear, Color.clear, () =>
            {
                blade?.Land();
                PurchasedArcherFx.RosterContact(caster, target, .53f, elementalInk:true);
                CardMotion.RakeReaction(target, VfxSpace.AimFrom(caster, target).Direction, .35f);
                impact?.Invoke();
            }, rotation: -22f, impactFrame: 4, glowAlpha: 0f, calmLight: true, peakHoldSeconds: .05f, desaturate: 1f, portraitAnchor: true, peakAlpha: 0f);
        }

        public static IEnumerator SurtrUltimate(Unit caster, IReadOnlyList<Unit> targets, bool empowered, Action impact)
        {
            if (caster == null || targets == null || targets.Count == 0) { impact?.Invoke(); yield break; }
            // 공유 Nord 색·프레이아 경로는 건드리지 않고 수르트의 실제 불 원소만 쓴다.
            PurchasedArcherFx.RosterPreparation(caster, targets.FirstOrDefault(), attack:true);
            var blade=HeavyGreatbladeFx.BeginSkyfall(caster,targets,empowered);
            yield return new WaitForSeconds(.28f);
            yield return new WaitForSeconds(.19f);
            AudioManager.PlayCue("surtr.ultimate.hit");
            blade?.Land();
            foreach (Unit target in targets)
            {
                if (target == null || !target.isActive) continue;
                PurchasedArcherFx.RosterContact(caster, target, empowered ? .66f : .54f, elementalInk:true);
                CardMotion.RakeReaction(target, VfxSpace.AimFrom(caster, target).Direction, .47f);
            }
            impact?.Invoke();
            yield return new WaitForSeconds(.43f);
        }

        private static void SurtrSlash(Unit caster, Unit target, float scale, float life, bool empowered)
        {
            var view = CardMotion.ViewOf(target);
            if (view?.PortraitRenderer == null || view.PortraitRenderer.sprite == null) return;
            Color tint = ElementPalette.ColorFor(caster.Element);
            Vector3 point = VfxSpace.BodyContactPoint(target);
            int layer = VfxSpace.SortingLayer(target);
            int count = empowered ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                HandpaintFx.PlayAt(point, layer, Slow(HandpaintFx.Slash1RedSlow, life),
                    new Vector2(1.06f, .72f) * scale, tint * new Color(.16f,.16f,.16f,1f), Color.clear,
                    -22f+i*48f, peakAlpha:.72f, glowAlpha:0f, desaturate:1f, calmLight:true, orderOffset:160)?.BindRecipient(target);
                HandpaintFx.PlayAt(point, layer, Slow(HandpaintFx.Slash1RedSlow, life),
                    new Vector2(.96f, .62f) * scale, tint, tint, -22f+i*48f,
                    peakAlpha:.70f, glowAlpha:0f, desaturate:1f, calmLight:true, orderOffset:161)?.BindRecipient(target);
            }
        }

        /// <summary>검 하나의 예비 자세·낙하·박힌 잔상을 그린다. 피해·정지·행동 시계는 기존 호출자가 소유한다.</summary>
        public static IEnumerator FreyaPrayer(Unit caster)
        {
            if (caster == null) yield break;
            int layer = VfxSpace.SortingLayer(caster);
            HandpaintFx.PlayAt(VfxSpace.PortraitPoint(caster), layer, Slow(HandpaintFx.Impact1White, .56f), new Vector2(.82f, .82f), Mint, Spring,
                peakAlpha: .68f, glowAlpha: .12f, calmLight: true);
            var grid = GridManager.Instance;
            yield return new WaitForSeconds(.36f);
            if (caster.isActive && !caster.isControlled && grid != null)
                foreach (Unit ally in grid.heroList.Concat(grid.enemyList).Where(x => x != null && x.isActive && x.IsOnField && x.IsEnemy == caster.IsEnemy))
                    Bloom(ally, .72f);
            yield return new WaitForSeconds(.16f);
        }
        public static void FreyaEmergency(Unit target) => Bloom(target, 1f);
        private static void Bloom(Unit target, float scale)
        {
            if (target == null) return;
            Vector3 point = StatusMotifFx.Anchor(target);
            int layer = VfxSpace.SortingLayer(target);
            // 여섯 꽃잎 궤적을 시간차로 연다. 체력/피해 숫자가 보이도록 중심은 비워 둔다.
            for (int i = 0; i < 6; i++)
            {
                Ribbon.Petal(point, Color.Lerp(LeafEdge,Mint,.25f), .52f * scale, .76f, i * 60, .040f * scale, layer, i * .024f);
                Ribbon.Petal(point, i % 2 == 0 ? Mint : Spring, .52f * scale, .76f, i * 60, .022f * scale, layer, i * .024f);
            }
            HandpaintFx.PlayAt(point, layer, Slow(HandpaintFx.Impact1White, .52f), new Vector2(.62f, .64f) * scale, Mint, Spring,
                peakAlpha: .44f, glowAlpha: .09f, calmLight: true, orderOffset: 26, desaturate: .80f)?.BindRecipient(target);
        }

        private static void Blade(Vector3 point, int layer, float scale, float life, bool empowered)
        {
            Ribbon.Slash(point, EmberEdge, scale, life, .13f, layer, order: 0);
            Ribbon.Slash(point, Ember, scale, life, .083f, layer, order: 1);
            Ribbon.Slash(point, Gold, scale, life, .024f, layer, order: 2);
            // 첨부 검기처럼 가는 외곽 잔상이 늦게 따라온다. 밝은 중심과 몸체의 앞뒤 정렬을 고정한다.
            for (int i = 0; i < 3; i++)
                Ribbon.Slash(point + new Vector3(-.07f + i*.07f, .09f + i*.055f)*VfxSpace.CardSize,
                    i == 1 ? Ember : Gold, scale*(.83f+i*.045f), life*1.08f, .012f, layer, .035f+i*.027f, order: 3);
            if (empowered) Ribbon.Slash(point + Vector3.up * .12f * VfxSpace.CardSize, Gold, scale * .80f, life * 1.12f, .021f, layer, .045f, true);
            // 대상 위 공중의 원형 불씨는 제거하고, 몸통에 붙은 검기와 잔상만 남긴다.
        }

        /// <summary>시간/위치/형태를 전투 난수와 분리한다. 풀스크린 섬광 없이 작은 비가산 궤적을 이어 그린다.</summary>
        private sealed class Ribbon : MonoBehaviour
        {
            private const int Segments = 48;
            private static readonly List<Ribbon> Live = new();
            private const int MaxRibbons = 128;
            private Mesh _mesh;
            private Vector3[] _vertices;
            private Color[] _colors;
            private Vector3 _origin, _end;
            private Unit _from, _to;
            private Color _color;
            private float _age, _life, _delay, _radius, _start, _sweep, _width;
            private bool _bridge, _slash, _petal, _reverse;
            public static void Arc(Vector3 point, Color color, float radius, float life, float start, float sweep, float width, int layer, float delay = 0f)
            {
                Ribbon fx = Create(point, color, life, width, layer);
                fx._radius = radius * VfxSpace.CardSize;
                fx._start = start; fx._sweep = sweep; fx._delay = delay;
            }
            public static void Slash(Vector3 point, Color color, float scale, float life, float width, int layer, float delay = 0f, bool reverse = false, int order = 0)
            {
                Ribbon fx = Create(point, color, life, width, layer, order);
                fx._slash = true; fx._reverse = reverse; fx._radius = scale * VfxSpace.CardSize; fx._delay = delay;
            }
            public static void Petal(Vector3 point, Color color, float radius, float life, float angle, float width, int layer, float delay = 0f)
            {
                Ribbon fx = Create(point, color, life, width, layer);
                fx._petal = true; fx._radius = radius * VfxSpace.CardSize; fx._start = angle; fx._delay = delay;
            }
            public static void Bridge(Unit source, Unit target, Color color, float life)
            {
                Ribbon fx = Create(VfxSpace.PortraitPoint(source), color, life, .022f, VfxSpace.SortingLayer(source));
                fx._bridge = true; fx._from = source; fx._to = target; fx._end = VfxSpace.PortraitPoint(target);
            }
            private static Ribbon Create(Vector3 point, Color color, float life, float width, int layer, int order = 0)
            {
                Live.RemoveAll(x => x == null);
                if (Live.Count >= MaxRibbons) { Ribbon oldest = Live[0]; Live.RemoveAt(0); if (oldest != null) Destroy(oldest.gameObject); }
                var go = new GameObject("NordRibbon48");
                var fx = go.AddComponent<Ribbon>();
                Live.Add(fx);
                fx._origin = point; fx._color = color; fx._life = life; fx._width = width * VfxSpace.CardSize;
                fx._vertices = new Vector3[(Segments + 1) * 2]; fx._colors = new Color[fx._vertices.Length];
                var triangles = new int[Segments * 6];
                for (int i = 0; i < Segments; i++)
                {
                    int v = i * 2, t = i * 6;
                    triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                    triangles[t + 3] = v + 1; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
                }
                fx._mesh = new Mesh { name = "NordRibbon48" }; fx._mesh.MarkDynamic();
                fx._mesh.vertices = fx._vertices; fx._mesh.triangles = triangles;
                go.AddComponent<MeshFilter>().sharedMesh = fx._mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = VfxSpace.Alpha;
                renderer.sortingLayerID = VfxSpace.ResolveSortingLayer(layer);
                renderer.sortingOrder = VfxSpace.OverlaySortingOrder + 29 + order;
                fx.Draw(0f);
                return fx;
            }
            private void Update()
            {
                _age += Time.deltaTime;
                if (_age >= _life + _delay) { Destroy(gameObject); return; }
                Draw(Mathf.Clamp01((_age - _delay) / _life));
            }
            private Vector3 Point(float u)
            {
                if (_slash)
                {
                    float x = Mathf.Lerp(-.40f,.48f,u);
                    float y = Mathf.Lerp(.32f,-.30f,u) + Mathf.Sin(u*Mathf.PI)*.16f;
                    return _origin + new Vector3(_reverse ? -x : x, y) * _radius;
                }
                if (_petal)
                {
                    float a = (_start - 28f + 56f*u)*Mathf.Deg2Rad;
                    float r = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(u*Mathf.PI)), .72f)*_radius;
                    return _origin + new Vector3(Mathf.Cos(a),Mathf.Sin(a)*.86f)*r;
                }
                if (!_bridge)
                {
                    float a = (_start + _sweep * u) * Mathf.Deg2Rad;
                    return _origin + new Vector3(Mathf.Cos(a), Mathf.Sin(a) * .68f) * _radius;
                }
                Vector3 a0 = _from != null ? VfxSpace.PortraitPoint(_from) : _origin;
                Vector3 b0 = _to != null ? VfxSpace.PortraitPoint(_to) : _end;
                Vector3 p = Vector3.Lerp(a0, b0, u);
                p.y += Mathf.Sin(u * Mathf.PI) * .24f * VfxSpace.CardSize;
                return p;
            }
            private void Draw(float t)
            {
                float head = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .56f));
                float tail = Mathf.Clamp01((t - .24f) / .76f);
                float opacity = Mathf.SmoothStep(0, 1, t / .10f) * (1f - Mathf.SmoothStep(0, 1, (t - .56f) / .44f));
                for (int i = 0; i <= Segments; i++)
                {
                    float f = i / (float)Segments, u = Mathf.Lerp(tail, head, f);
                    Vector3 p = Point(u), tangent = Point(Mathf.Min(1f, u + .002f)) - Point(Mathf.Max(0f, u - .002f));
                    Vector3 normal = new Vector3(-tangent.y, tangent.x).normalized;
                    float w = _width * Mathf.Sin(f * Mathf.PI) * (1f - .4f * t);
                    _vertices[i * 2] = p + normal * w; _vertices[i * 2 + 1] = p - normal * w;
                    Color c = _color; c.a = (_petal ? .84f : .76f) * opacity * Mathf.Sin(f * Mathf.PI);
                    _colors[i * 2] = _colors[i * 2 + 1] = c;
                }
                _mesh.vertices = _vertices; _mesh.colors = _colors; _mesh.RecalculateBounds();
            }
            private void OnDestroy() { Live.Remove(this); if (_mesh != null) Destroy(_mesh); }
        }
    }
}
