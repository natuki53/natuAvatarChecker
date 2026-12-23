using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// 検査専用のプレビューシーンと、その中に作ったアバターのコピー。
    /// ユーザーのシーンやアバター（プレハブ含む）には一切書き込まない。
    /// NDMF（Modular Avatar など）が入っていれば、コピーに対してだけ処理を適用する。
    /// </summary>
    public sealed class AvatarWorkspace : IDisposable
    {
        public Scene Scene { get; private set; }
        public GameObject Original { get; private set; }
        public GameObject Copy { get; private set; }

        /// <summary>NDMF を適用できたか。</summary>
        public bool NdmfApplied { get; private set; }
        /// <summary>NDMF の適用状況の説明（ユーザー向け）。</summary>
        public string NdmfStatus { get; private set; } = Tr("NDMF なし", "No NDMF");
        /// <summary>NDMF の適用で例外が出たときのメッセージ。</summary>
        public string NdmfError { get; private set; }

        private readonly List<Object> _owned = new List<Object>();
        private GameObject _holder;
        private HashSet<string> _generatedBefore;
        private string _generatedRoot;

        private AvatarWorkspace() { }

        public static AvatarWorkspace Create(GameObject original, bool applyNdmf)
        {
            var ws = new AvatarWorkspace { Original = original };
            ws.Scene = EditorSceneManager.NewPreviewScene();
            ws.Copy = ws.Instantiate(original);

            if (applyNdmf && NdmfBridge.IsAvailable)
            {
                ws.SnapshotGenerated();
                try
                {
                    NdmfBridge.ProcessAvatar(ws.Copy);
                    ws.NdmfApplied = true;
                    ws.NdmfStatus = Tr($"NDMF {NdmfBridge.Version} を適用した後の状態（アップロード時に近い構成）", $"After NDMF {NdmfBridge.Version} (build preview)");
                }
                catch (Exception e)
                {
                    var inner = e is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : e;
                    ws.NdmfError = inner.Message;
                    ws.NdmfStatus = Tr("NDMF の適用に失敗したため、ビルド前の構成で計測", "NDMF failed, checking the original");
                    Debug.LogWarning($"[{AvatarCheckReport.ToolName}] NDMF の適用に失敗しました: {inner}");
                    // 途中まで処理されたコピーは信用できないので作り直す
                    Object.DestroyImmediate(ws.Copy);
                    ws.Copy = ws.Instantiate(original);
                }
            }
            else if (applyNdmf)
            {
                ws.NdmfStatus = Tr("NDMF が入っていないため、ビルド前の構成で計測", "No NDMF installed, checking the original");
            }
            else
            {
                ws.NdmfStatus = Tr("ビルド前の構成で計測（NDMF の適用はオフ）", "Original configuration (NDMF off)");
            }
            return ws;
        }

        private GameObject Instantiate(GameObject original)
        {
            // 親をプレビューシーン内に置いて Instantiate すると、最初からプレビューシーンに生成される
            if (_holder == null)
            {
                _holder = CreateObject("__AvatarCheckerHolder");
            }
            var copy = Object.Instantiate(original, _holder.transform, false);
            copy.name = original.name;
            copy.transform.SetParent(null, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            if (!copy.activeSelf) copy.SetActive(true);
            return copy;
        }

        /// <summary>プレビューシーンに GameObject を作る（保存されない）。</summary>
        public GameObject CreateObject(string name, params Type[] components)
        {
            var go = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave, components);
            SceneManager.MoveGameObjectToScene(go, Scene);
            _owned.Add(go);
            return go;
        }

        /// <summary>検査中に作った一時オブジェクト（マテリアルなど）を後で破棄する。</summary>
        public T Own<T>(T obj) where T : Object
        {
            if (obj != null)
            {
                obj.hideFlags = HideFlags.HideAndDontSave;
                _owned.Add(obj);
            }
            return obj;
        }

        /// <summary>コピー上の Transform から、元アバターのルートからの相対パスを得る。</summary>
        public string PathInCopy(Transform t) => AvatarPaths.RelativePath(Copy.transform, t);

        /// <summary>相対パスが元アバターに存在すればそのまま返し、なければ null。</summary>
        public string MapToOriginal(string relativePath)
        {
            if (relativePath == null) return null;
            if (relativePath.Length == 0) return "";
            return Original.transform.Find(relativePath) != null ? relativePath : null;
        }

        public void Dispose()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] != null) Object.DestroyImmediate(_owned[i]);
            }
            _owned.Clear();
            if (Copy != null) Object.DestroyImmediate(Copy);
            if (Scene.IsValid()) EditorSceneManager.ClosePreviewScene(Scene);
            CleanupGenerated();
        }

        // ---- NDMF が作る一時アセットの後片付け ----

        private void SnapshotGenerated()
        {
            _generatedRoot = NdmfBridge.TemporaryAssetRoot;
            _generatedBefore = new HashSet<string>(ListFiles(_generatedRoot));
        }

        private void CleanupGenerated()
        {
            if (_generatedBefore == null || string.IsNullOrEmpty(_generatedRoot)) return;
            var created = ListFiles(_generatedRoot).Where(f => !_generatedBefore.Contains(f) && !f.EndsWith(".meta")).ToList();
            foreach (var f in created)
            {
                AssetDatabase.DeleteAsset(f);
            }
            _generatedBefore = null;
        }

        private static IEnumerable<string> ListFiles(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return Array.Empty<string>();
            return Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/'));
        }
    }

    /// <summary>NDMF にはリフレクションで触る（入っていなくてもコンパイルできるように）。</summary>
    public static class NdmfBridge
    {
        private static readonly Type ProcessorType =
            Type.GetType("nadena.dev.ndmf.AvatarProcessor, nadena.dev.ndmf");

        public static bool IsAvailable => ProcessorType != null && ProcessMethod != null;

        private static MethodInfo ProcessMethod =>
            ProcessorType?.GetMethod("ProcessAvatar", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(GameObject) }, null);

        public static string Version => PackageVersions.Get("nadena.dev.ndmf") ?? "?";

        public static string TemporaryAssetRoot
        {
            get
            {
                var f = ProcessorType?.GetField("TemporaryAssetRoot", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                return f?.GetValue(null) as string ?? "Packages/nadena.dev.ndmf/__Generated";
            }
        }

        public static void ProcessAvatar(GameObject root)
        {
            ProcessMethod.Invoke(null, new object[] { root });
        }
    }

    public static class PackageVersions
    {
        private static Dictionary<string, string> _cache;

        public static string Get(string name)
        {
            if (_cache == null)
            {
                _cache = new Dictionary<string, string>();
                foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
                {
                    _cache[p.name] = p.version;
                }
            }
            return _cache.TryGetValue(name, out var v) ? v : null;
        }

        public static void Invalidate() => _cache = null;
    }

    public static class AvatarPaths
    {
        internal static bool EditorOnly(Transform t)
        {
            for (; t; t = t.parent)
                if (t.CompareTag("EditorOnly")) return true;
            return false;
        }

        public static string RelativePath(Transform root, Transform t)
        {
            if (t == null) return null;
            if (t == root) return "";
            var names = new List<string>();
            for (var cur = t; cur != null && cur != root; cur = cur.parent) names.Add(cur.name);
            names.Reverse();
            return string.Join("/", names);
        }

        public static bool IsUnder(Transform t, Transform root)
        {
            for (var cur = t; cur != null; cur = cur.parent)
            {
                if (cur == root) return true;
            }
            return false;
        }

        public static string Display(string avatarName, string relativePath)
        {
            if (relativePath == null) return "";
            return relativePath.Length == 0 ? avatarName : relativePath;
        }

        public static string Summarize(IEnumerable<string> items, int max = 5)
        {
            var list = items.ToList();
            var shown = string.Join(", ", list.Take(max));
            return list.Count > max ? Tr($"{shown} ほか {list.Count - max} 件", $"{shown} and {list.Count - max} more") : shown;
        }
    }
}
