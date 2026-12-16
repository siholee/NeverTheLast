using System;
using UnityEngine;

namespace Managers.UI.Theme
{
    /// <summary>캐시가 직접 만든 Sprite와 Texture만 Play 경계에서 함께 해제한다.</summary>
    internal static class GeneratedSpriteLifetime
    {
        internal static void Destroy(Sprite sprite)
        {
            if (sprite == null) return;
            Texture2D texture = sprite.texture;
            Release(sprite);
            Release(texture);
        }

        private static void Release(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }

#if UNITY_EDITOR
        internal static void Register(Action clear)
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += () => clear();
            UnityEditor.EditorApplication.playModeStateChanged += state =>
            {
                if (state == UnityEditor.PlayModeStateChange.EnteredEditMode) clear();
            };
        }
#endif
    }
}
