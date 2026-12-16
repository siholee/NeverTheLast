using System.Collections.Generic;
using UnityEngine;

namespace Managers.UI.Theme
{
    /// <summary>작은 HUD에는 상반신 원본 대신 얼굴 중심 크롭을 사용한다. 원본과 GUID는 보존한다.</summary>
    public static class UIPortraitCrop
    {
        private static readonly Dictionary<(ulong, bool), Sprite> Faces = new();
        public static Sprite Face(Sprite source, bool includeCrown = false)
        {
            if (source == null) return null;
            var id = (EntityId.ToULong(source.GetEntityId()), includeCrown);
            if (Faces.TryGetValue(id, out Sprite cached) && cached != null) return cached;
            Rect r = source.rect;
            if (source.name.EndsWith("_SD_IDLE", System.StringComparison.Ordinal))
            {
                var profile = Managers.DataManager.LoadStageFigureDataList().figures.Find(item => item.sprite == source.name)?.sd;
                if (profile != null)
                {
                    float radius = Mathf.Max(80, (profile.head.y - profile.topY) * 1.35f);
                    float diameter = Mathf.Min(radius * 2, r.width, r.height);
                    Rect sdCrop = new(
                        Mathf.Clamp(r.x + profile.head.x - diameter / 2, r.x, r.xMax - diameter),
                        Mathf.Clamp(r.yMax - profile.head.y - diameter / 2, r.y, r.yMax - diameter), diameter, diameter);
                    Sprite sdFace = Sprite.Create(source.texture, sdCrop, new Vector2(.5f, .5f), source.pixelsPerUnit,
                        0, SpriteMeshType.FullRect);
                    sdFace.name = source.name + ".HUDFace";
                    sdFace.hideFlags = HideFlags.HideAndDontSave;
                    Faces[id] = sdFace;
                    return sdFace;
                }
            }
            // 초상 자산의 머리와 어깨가 있는 상단 중앙. 작은 이름표까지 원화가 침범하지 않는다.
            float bottom = (source.name.Contains("CHANDRA") ? .29f : .43f) + (includeCrown ? .04f : 0f);
            Rect crop = new(r.x + r.width * .24f, r.y + r.height * bottom, r.width * .52f, r.height * .52f);
            Sprite face = Sprite.Create(source.texture, crop, new Vector2(.5f,.5f), source.pixelsPerUnit,
                0, SpriteMeshType.FullRect);
            face.name = source.name + ".HUDFace";
            face.hideFlags = HideFlags.HideAndDontSave;
            Faces[id] = face;
            return face;
        }
    }
}
