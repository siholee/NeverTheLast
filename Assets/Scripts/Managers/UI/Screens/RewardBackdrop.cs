using System.Collections.Generic;
using Managers.UI.Core;
using Managers.UI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    /// <summary>열기 직전 전장만 한 번 렌더한다. 열린 동안에는 정지 이미지 한 장만 그린다.</summary>
    internal sealed class RewardBackdrop : MonoBehaviour
    {
        private static readonly HashSet<RewardBackdrop> Owners = new();
        private Image _scrim;
        private RawImage _image;
        private Sprite _fallback;
        private Material _scrimMaterial;
        internal RenderTexture Snapshot { get; private set; }
        internal int CaptureSerial { get; private set; }
        internal double CaptureMilliseconds { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static bool ForceShaderUnavailable;
#endif

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterLifetime() => GeneratedSpriteLifetime.Register(ClearOwned);
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearOwned()
        {
            foreach (var owner in Owners) if (owner != null) owner.Release();
            Owners.Clear();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ForceShaderUnavailable = false;
#endif
        }

        internal void Initialize(Image scrim)
        {
            Owners.Add(this);
            _scrim = scrim;
            _fallback = scrim.sprite;
            var go = new GameObject("BlurredBattlefield", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(transform, false);
            go.transform.SetAsFirstSibling();
            _image = go.GetComponent<RawImage>();
            _image.raycastTarget = false;
            UIBuild.Stretch(_image.rectTransform);
            _image.enabled = false;
        }

        internal void Capture()
        {
            Release();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Camera camera = Camera.main;
            Shader shader = Resources.Load<Shader>("UI/Shaders/RewardBackdropBlur");
            Shader scrimShader = Resources.Load<Shader>("UI/Shaders/RewardBackdropScrim");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ForceShaderUnavailable) shader = null;
#endif
            if (camera == null || shader == null || !shader.isSupported || scrimShader == null || !scrimShader.isSupported)
            {
                CaptureMilliseconds = watch.Elapsed.TotalMilliseconds;
                return;
            }

            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            RenderTexture capture = null, half = null, a = null, b = null;
            Material blur = null;
            try
            {
                int width = Mathf.Max(16, camera.pixelWidth / 4);
                int height = Mathf.Max(16, camera.pixelHeight / 4);
                capture = NewTexture(width, height, 24);
                half = NewTexture(Mathf.Max(8, width / 2), Mathf.Max(8, height / 2));
                a = NewTexture(Mathf.Max(4, width / 4), Mathf.Max(4, height / 4));
                b = NewTexture(a.width, a.height);
                blur = new Material(shader) { name = "RewardBackdropBlur", hideFlags = HideFlags.HideAndDontSave };
                // Camera.Render는 Overlay Canvas를 포함하지 않아 보상 UI/HP 판이 섞이지 않는다.
                camera.targetTexture = capture;
                camera.Render();
                camera.targetTexture = previousTarget;
                Graphics.Blit(capture, half);
                Graphics.Blit(half, a);
                for (int i = 0; i < 8; i++)
                {
                    blur.SetFloat("_Saturation", 1f);
                    blur.SetVector("_Direction", new Vector4(1.5f, 0f, 0f, 0f));
                    Graphics.Blit(a, b, blur);
                    blur.SetFloat("_Saturation", 1f);
                    blur.SetVector("_Direction", new Vector4(0f, 1.5f, 0f, 0f));
                    Graphics.Blit(b, a, blur);
                }
                Snapshot = a;
                a = null;
                CaptureSerial++;
                _image.texture = Snapshot;
                _image.enabled = true;
                // UI/Default의 알파 양자화를 피하고 스크림을 픽셀마다 연속 보간한다.
                _scrim.sprite = null;
                _scrimMaterial = new Material(scrimShader) { name = "RewardBackdropScrim", hideFlags = HideFlags.HideAndDontSave };
                _scrimMaterial.SetTexture("_BackdropTex", Snapshot);
                _scrim.material = _scrimMaterial;
            }
            catch (System.Exception)
            {
                // 카메라/그래픽 장치의 일시적 실패도 불투명 배경으로 복구한다.
                Release();
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                DestroyTexture(capture); DestroyTexture(half); DestroyTexture(a); DestroyTexture(b);
                DestroyOwned(blur);
                CaptureMilliseconds = watch.Elapsed.TotalMilliseconds;
            }
        }

        private static RenderTexture NewTexture(int width, int height, int depth = 0)
        {
            var texture = new RenderTexture(width, height, depth, RenderTextureFormat.ARGBHalf)
            {
                name = "RewardBackdropSnapshot", hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            texture.Create();
            return texture;
        }

        internal void Release()
        {
            if (_image != null) { _image.texture = null; _image.enabled = false; }
            if (_scrim != null) { _scrim.material = null; _scrim.sprite = _fallback; }
            DestroyOwned(_scrimMaterial);
            _scrimMaterial = null;
            DestroyTexture(Snapshot);
            Snapshot = null;
        }

        private static void DestroyTexture(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            DestroyOwned(texture);
        }
        private static void DestroyOwned(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
        private void OnDisable() => Release();
        private void OnDestroy() { Release(); Owners.Remove(this); }
    }

}
