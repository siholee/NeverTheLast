#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Core;
using UnityEditor;
using UnityEngine;
using Managers.UI.Screens;

namespace Managers.UI.DevTools
{
    // 기존 theme_story 검사에는 손대지 않고 해당 줄의 IPC 카메라 렌더만 추가한다.
    public sealed class VerifyHarnessArtMatteCapture : MonoBehaviour
    {
        private readonly HashSet<string> _captured = new();
        private int _line = -1;
        private float _since;

        [InitializeOnLoadMethod]
        private static void Compiled()
        {
            string directory = Path.GetFullPath("Logs/ArtMatte20261127/ingame");
            if (Directory.Exists(directory))
                File.WriteAllText(Path.Combine(directory, "capture_compile.json"),
                    "{\"compiled\":true,\"playing\":" + (EditorApplication.isPlaying ? "true" : "false") + "}");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartCapture()
        {
            string json = SessionState.GetString(VerifyHarnessSession.RequestJsonKey, "");
            if (string.IsNullOrEmpty(json)) return;
            var request = JsonUtility.FromJson<VerifyRequest>(json);
            if (request?.captureDirectory == null ||
                !request.captureDirectory.Replace('\\', '/').Contains("ArtMatte20261127/ingame")) return;
            var root = new GameObject("ArtMatteCaptureOnly");
            DontDestroyOnLoad(root);
            root.AddComponent<VerifyHarnessArtMatteCapture>();
        }

        private void LateUpdate()
        {
            var runner = FindFirstObjectByType<VerifyHarnessRunner>();
            if (runner == null) return;
            var preview = GameObject.Find("PreviewName")?.GetComponent<TMPro.TextMeshProUGUI>();
            if (preview != null && preview.text == "프레이아" && SaveSystem.IsStarterUnlocked(82))
            {
                int count = CharacterSelectionManager.Instance.Lineup.Count;
                string selection = count == 0 ? "matte_select_freya_empty" : count == 5 ? "matte_select_freya_recommended" : null;
                if (selection != null && _captured.Add(selection))
                    typeof(VerifyHarnessRunner).GetMethod("A1Capture", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(runner, new object[] { selection, new Rect(0, 0, 1920, 1080) });
            }
            var story = FindFirstObjectByType<ThemeStoryScreen>();
            if (runner == null || story == null || story.TitleVisible ||
                GameManager.Instance == null || GameManager.Instance.PendingThemeStoryId != 21) return;
            if (_line != story.LineIndex) { _line = story.LineIndex; _since = Time.realtimeSinceStartup; }
            if (Time.realtimeSinceStartup - _since < .2f) return;
            string tag = _line == 4 ? "matte_odyssey_sei_dim_orpheus_line5" :
                _line == 5 ? "matte_odyssey_sei_lit_line6" : null;
            if (tag == null || !_captured.Add(tag)) return;
            AudioListener.volume = 0;
            typeof(VerifyHarnessRunner).GetMethod("A1Capture", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(runner, new object[] { tag, new Rect(0, 0, 1920, 1080) });
        }
    }
}
#endif
