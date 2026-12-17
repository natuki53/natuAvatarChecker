using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDK3.Avatars.Components;

namespace VrcAvatarChecker
{
    /// <summary>
    /// バッチモードの入口。ウィンドウと同じ AvatarChecker.Run を呼ぶ。
    ///
    ///   Unity.exe -batchmode -projectPath &lt;project&gt; -logFile &lt;log&gt;
    ///             -executeMethod VrcAvatarChecker.AvatarCheckerBatch.Run
    ///             [-avatarPath "Assets/a.prefab;Assets/b.prefab"] [-checkerOut &lt;dir&gt;] [-noNdmf] [-noCapture]
    ///
    ///   -avatarPath を省くと、Assets 内のプレハブとシーンから VRCAvatarDescriptor を持つものを自動で探す。
    ///   結果は既定でプロジェクト直下の natuAvatarCheckerReports/ に、アバターごとのフォルダ（report.md・画像・JSON・テキスト）で書き出す。
    ///   撮影するには -nographics を付けずに実行する（付けた場合は撮影だけ省略される）。
    ///
    /// 終了コード: 0 = NG なし / 1 = NG あり / 2 = ツールの実行エラー / 3 = 検査対象が見つからない
    /// </summary>
    public static class AvatarCheckerBatch
    {
        public static void Run()
        {
            int exitCode;
            try
            {
                exitCode = RunWithArgs(Arg("-avatarPath"), Arg("-checkerOut"));
            }
            catch (Exception e)
            {
                Debug.LogError($"[natuAvatarChecker] 実行エラー: {e}");
                exitCode = 2;
            }
            Debug.Log("[natuAvatarChecker] exit code: " + exitCode);
            EditorApplication.Exit(exitCode);
        }

        /// <summary>検査して書き出し、終了コードを返す（AvatarCheckerCli からも使う）。</summary>
        public static int RunWithArgs(string avatarPaths, string outDir)
        {
            outDir = Path.GetFullPath(string.IsNullOrEmpty(outDir) ? ReportExporter.DefaultRoot : outDir);
            var options = new CheckOptions
            {
                ApplyNdmf = !HasArg("-noNdmf"),
                CaptureLighting = !HasArg("-noCapture"),
                CaptureFallback = !HasArg("-noCapture"),
                Progress = (label, t) => Debug.Log($"[natuAvatarChecker] {t * 100:0}% {label}"),
            };

            var reports = new List<AvatarCheckReport>();
            if (!string.IsNullOrEmpty(avatarPaths))
            {
                foreach (var path in avatarPaths.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    reports.AddRange(CheckPath(path.Trim().Replace('\\', '/'), options));
                }
            }
            else
            {
                reports.AddRange(CheckAllPrefabs(options));
                reports.AddRange(CheckAllScenes(options));
            }

            WriteAll(outDir, reports);
            if (reports.Count == 0)
            {
                Debug.LogWarning("[natuAvatarChecker] 検査対象のアバター（VRCAvatarDescriptor）が見つかりませんでした。");
                return 3;
            }
            return reports.Any(r => r.HasErrors) ? 1 : 0;
        }

        // ---- 対象の探索 ----

        private static IEnumerable<AvatarCheckReport> CheckPath(string path, CheckOptions options)
        {
            if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            {
                return CheckScene(path, options);
            }
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null)
            {
                throw new ArgumentException($"アセットが読み込めません: {path}");
            }
            return new[] { AvatarChecker.Run(go, path, options) };
        }

        public static List<string> FindAvatarPrefabPaths()
        {
            var result = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null && go.GetComponent<VRCAvatarDescriptor>() != null) result.Add(path);
            }
            return result;
        }

        private static IEnumerable<AvatarCheckReport> CheckAllPrefabs(CheckOptions options)
        {
            foreach (var path in FindAvatarPrefabPaths())
            {
                yield return AvatarChecker.Run(AssetDatabase.LoadAssetAtPath<GameObject>(path), path, options);
            }
        }

        private static IEnumerable<AvatarCheckReport> CheckAllScenes(CheckOptions options)
        {
            var scenes = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).ToList();
            foreach (var path in scenes)
            {
                foreach (var r in CheckScene(path, options)) yield return r;
            }
        }

        /// <summary>シーンを開いて中のアバターを検査する。シーンは保存しない。</summary>
        private static IEnumerable<AvatarCheckReport> CheckScene(string path, CheckOptions options)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var results = new List<AvatarCheckReport>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var d in root.GetComponentsInChildren<VRCAvatarDescriptor>(true))
                {
                    results.Add(AvatarChecker.Run(d.gameObject, $"{path} : {d.gameObject.name}", options));
                }
            }
            return results;
        }

        // ---- 出力 ----

        private static void WriteAll(string outDir, List<AvatarCheckReport> reports)
        {
            Directory.CreateDirectory(outDir);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var summary = new StringBuilder();
            summary.AppendLine($"{AvatarCheckReport.ToolName} {AvatarCheckReport.ToolVersion} 実行結果 {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            summary.AppendLine($"検査数: {reports.Count}");
            foreach (var r in reports)
            {
                var name = ReportExporter.SafeFileName(r.AvatarName);
                var unique = name;
                for (int i = 2; !used.Add(unique); i++) unique = $"{name}_{i}";
                ReportExporter.Save(r, Path.Combine(outDir, unique));
                Debug.Log("[natuAvatarChecker]\n" + r.ToText());
                summary.AppendLine($"  {r.Verdict,-4} エラー {r.ErrorCount} / 警告 {r.WarnCount} / 情報 {r.InfoCount}  {r.RatingSummary}  {r.AvatarName}  ({r.Target})  -> {unique}/report.md");
            }
            File.WriteAllText(Path.Combine(outDir, "summary.txt"), summary.ToString(), new UTF8Encoding(false));
            Debug.Log("[natuAvatarChecker]\n" + summary);
        }

        // ---- ウィンドウの動作確認（グラフィックスありで起動して使う。-batchmode は付けない） ----

        private static readonly List<string> SmokeLog = new List<string>();

        /// <summary>
        /// ウィンドウを開いて検査し、各タブ・Lighting Lab・WASD 歩行・元のシーンへの復帰を順に操作して、
        /// スクリーンショットと結果を -checkerOut に保存して終了する。
        /// </summary>
        public static void WindowSmokeTest()
        {
            var outDir = Path.GetFullPath(Arg("-checkerOut") ?? Path.Combine(ReportExporter.DefaultRoot, "_smoke"));
            Directory.CreateDirectory(outDir);
            var avatarPath = Arg("-avatarPath") ?? FindAvatarPrefabPaths().FirstOrDefault();
            var avatar = avatarPath != null ? AssetDatabase.LoadAssetAtPath<GameObject>(avatarPath) : null;
            SmokeLog.Clear();
            Log($"対象: {avatarPath}");
            if (avatar == null) { Finish(outDir, false); return; }

            string UserScenes() => string.Join(", ", Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .Where(s => s.isLoaded && !string.IsNullOrEmpty(s.path) && !s.path.StartsWith("Packages/")).Select(s => s.path).OrderBy(p => p));
            var startScene = UserScenes();
            Log($"開始時のシーン: {startScene}");
            AvatarCheckerWindow window = null;
            GameObject labAvatar = null;
            Vector3 labStart = Vector3.zero;
            bool ok = true;
            var steps = new List<(string, Action, int)>();

            steps.Add(("ウィンドウを開く", () =>
            {
                // Tools メニューの項目から開けるかも確かめる
                bool menuOk = EditorApplication.ExecuteMenuItem(AvatarCheckerMenu.WindowMenuPath);
                window = Resources.FindObjectsOfTypeAll<AvatarCheckerWindow>().FirstOrDefault();
                Log($"メニュー「{AvatarCheckerMenu.WindowMenuPath}」: {(menuOk && window != null ? "開いた" : "開けなかった")}");
                ok &= menuOk && window != null;
                if (window == null)
                {
                    window = ScriptableObject.CreateInstance<AvatarCheckerWindow>();
                    window.ShowUtility();
                }
                Log($"ウィンドウのタイトル: {window.titleContent.text}");
                window.position = new Rect(60, 60, 760, 980);
                window.SetTarget(avatar);
            }, 30));
            steps.Add(("ドロップ前の画面", () => ShotWindow(window, outDir, "00_target"), 2));
            steps.Add(("検査する", () =>
            {
                window.RunCheck();
                var r = window.Report;
                if (r == null) { ok = false; Log("検査結果がありません"); return; }
                Log($"判定 {r.Verdict} / エラー {r.ErrorCount} / 警告 {r.WarnCount} / 情報 {r.InfoCount} / {r.RatingSummary} / 撮影 {r.Captures.Count} 枚 / {r.BuildState}");
            }, 30));
            string[] tabNames = { "overview", "issues", "performance", "lighting", "fallback" };
            for (int i = 0; i < tabNames.Length; i++)
            {
                int idx = i;
                steps.Add(($"タブ {tabNames[idx]}", () => window.SelectTab(idx), 20));
                steps.Add(($"タブ {tabNames[idx]} を撮影", () => ShotWindow(window, outDir, $"{idx + 1:00}_{tabNames[idx]}"), 2));
            }
            steps.Add(("レポートを保存", () =>
            {
                var md = window.SaveReportTo(Path.Combine(outDir, "report"));
                Log($"レポート: {md}（{(File.Exists(md) ? "あり" : "なし")}）");
                ok &= md != null && File.Exists(md);
            }, 2));
            steps.Add(("Lighting Lab を開く", () =>
            {
                ok &= LightingLab.Open(avatar);
                labAvatar = LightingLab.FindAvatar();
                Log($"Lighting Lab: {(LightingLab.IsOpen ? "開いた" : "開けなかった")} / アクティブなシーン「{SceneManager.GetActiveScene().name}」/ アバター {(labAvatar != null ? labAvatar.name : "なし")}");
                var sv = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
                sv.position = new Rect(60, 60, 1100, 760);
                sv.Focus();
            }, 60));
            steps.Add(("Lab: 標準を撮影", () => ShotSceneView(outDir, "10_lab_standard"), 2));
            steps.Add(("Lab: W キーを押す", () =>
            {
                labStart = labAvatar != null ? labAvatar.transform.position : Vector3.zero;
                var sv = SceneView.lastActiveSceneView;
                sv.Focus();
                sv.SendEvent(Event.KeyboardEvent("w"));
            }, 90));
            steps.Add(("Lab: W キーを離す", () =>
            {
                var sv = SceneView.lastActiveSceneView;
                var up = Event.KeyboardEvent("w");
                up.type = EventType.KeyUp;
                sv.SendEvent(up);
                var moved = labAvatar != null ? Vector3.Distance(labStart, labAvatar.transform.position) : 0f;
                Log($"WASD 歩行: {moved:0.00} m 移動 / 現在の照明 {LightingLab.CurrentZone}");
                ok &= moved > 0.1f;
            }, 10));
            steps.Add(("Lab: 歩行後を撮影", () => ShotSceneView(outDir, "11_lab_walked"), 2));
            foreach (var zone in new[] { "sunset", "colored", "dark" })
            {
                var z = zone;
                steps.Add(($"Lab: {z} の照明を適用", () => LightingLab.EnterZone(z, teleport: false), 30));
                steps.Add(($"Lab: {z} を撮影", () =>
                {
                    ShotSceneView(outDir, $"12_lab_{z}");
                    Log($"照明切り替え: {z} → 現在 {LightingLab.CurrentZone} / 環境光 {RenderSettings.ambientLight}");
                    ok &= LightingLab.CurrentZone == z;
                }, 2));
            }
            steps.Add(("Lab のウィンドウ表示", () => { window.SelectTab(AvatarCheckerWindow.TabLighting); window.Focus(); }, 20));
            steps.Add(("Lab のウィンドウ表示を撮影", () => ShotWindow(window, outDir, "13_window_lighting_lab_open"), 2));
            steps.Add(("Lighting Lab を閉じる", () => LightingLab.Close(), 30));
            steps.Add(("元のシーンに戻ったか", () =>
            {
                var now = UserScenes();
                Log($"閉じた後のシーン: {now}（Lab {(LightingLab.IsOpen ? "まだ開いている" : "閉じた")}）");
                ok &= now == startScene && !LightingLab.IsOpen;
            }, 2));

            int step = 0, wait = 0;
            var startedAt = EditorApplication.timeSinceStartup;
            void Tick()
            {
                // ダイアログなどで止まったときに、いつまでも終わらないのを防ぐ
                if (EditorApplication.timeSinceStartup - startedAt > 480)
                {
                    EditorApplication.update -= Tick;
                    Log($"時間切れ: 手順「{(step > 0 ? steps[step - 1].Item1 : "-")}」の後で止まりました");
                    Finish(outDir, false);
                    return;
                }
                if (wait-- > 0) return;
                if (step >= steps.Count)
                {
                    EditorApplication.update -= Tick;
                    if (window != null) window.Close();
                    Finish(outDir, ok);
                    return;
                }
                var (name, action, frames) = steps[step++];
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    ok = false;
                    Log($"失敗: {name}: {e}");
                }
                wait = frames;
            }
            EditorApplication.update += Tick;
        }

        private static void ShotWindow(EditorWindow w, string dir, string name)
        {
            if (w == null) return;
            Shot(w, dir, name);
        }

        private static void ShotSceneView(string dir, string name)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) return;
            Shot(sv, dir, name);
        }

        /// <summary>
        /// ウィンドウが描いた内容そのものを取り出して保存する（画面の座標から読むと、
        /// 別のウィンドウやモニターの内容が写ることがあるため）。
        /// </summary>
        private static void Shot(EditorWindow w, string dir, string name)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            try
            {
                var parent = typeof(EditorWindow).GetField("m_Parent", Any)?.GetValue(w);
                MethodInfo grab = null;
                for (var t = parent?.GetType(); t != null && grab == null; t = t.BaseType)
                    grab = t.GetMethod("GrabPixels", Any, null, new[] { typeof(RenderTexture), typeof(Rect) }, null);
                if (grab == null) { Log($"スクリーンショット: {name}.png（GrabPixels が見つからないため省略）"); return; }

                typeof(EditorWindow).GetMethod("RepaintImmediately", Any, null, Type.EmptyTypes, null)?.Invoke(w, null);
                var viewRect = (Rect)parent.GetType().GetProperty("position", Any).GetValue(parent);
                float ppp = EditorGUIUtility.pixelsPerPoint;
                int pw = Mathf.RoundToInt(viewRect.width * ppp), ph = Mathf.RoundToInt(viewRect.height * ppp);
                var rt = new RenderTexture(pw, ph, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                grab.Invoke(parent, new object[] { rt, new Rect(0, 0, pw, ph) });

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, pw, ph), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);

                // 取り出した画像は上下が逆になっているので戻す
                if (FlipShots)
                {
                    var px = tex.GetPixels32();
                    var flipped = new Color32[px.Length];
                    for (int y = 0; y < ph; y++) Array.Copy(px, y * pw, flipped, (ph - 1 - y) * pw, pw);
                    tex.SetPixels32(flipped);
                    tex.Apply();
                }
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                Log($"スクリーンショット: {name}.png（{pw}x{ph}）");
            }
            catch (Exception e)
            {
                Log($"スクリーンショット: {name}.png の取得に失敗: {e.InnerException?.Message ?? e.Message}");
            }
        }

        private static bool FlipShots => !Environment.GetCommandLineArgs().Contains("-noFlipShots");

        private static void Log(string s)
        {
            SmokeLog.Add(s);
            Debug.Log("[natuAvatarChecker][smoke] " + s);
        }

        private static void Finish(string outDir, bool ok)
        {
            Log(ok ? "結果: 成功" : "結果: 失敗あり");
            File.WriteAllLines(Path.Combine(outDir, "smoke.txt"), SmokeLog, new UTF8Encoding(false));
            EditorApplication.Exit(ok ? 0 : 1);
        }

        // ---- 補助 ----

        public static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        private static bool HasArg(string name) => Environment.GetCommandLineArgs().Contains(name);
    }
}
