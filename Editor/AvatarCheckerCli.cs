using System;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    /// <summary>
    /// バッチモード用の入口（互換用）。中身は AvatarCheckerBatch と同じ検査を呼ぶ。
    /// 終了コード: 0=エラーなし, 1=エラーあり, 2=例外, 3=対象なし
    /// 使い方:
    ///   Unity.exe -batchmode -projectPath &lt;project&gt; -logFile &lt;log&gt;
    ///     -executeMethod VrcAvatarChecker.AvatarCheckerCli.Run
    ///     [-checkerImport &lt;file.unitypackage&gt;] [-checkerTarget &lt;Assets/...prefab&gt;] [-checkerOut &lt;dir&gt;]
    /// </summary>
    public static class AvatarCheckerCli
    {
        public static void Run()
        {
            int exitCode = 2;
            try
            {
                string importPath = AvatarCheckerBatch.Arg("-checkerImport");
                if (!string.IsNullOrEmpty(importPath))
                {
                    Debug.Log("[natuAvatarChecker] import: " + importPath);
                    AssetDatabase.ImportPackage(importPath, false);
                    AssetDatabase.Refresh();
                }
                exitCode = AvatarCheckerBatch.RunWithArgs(AvatarCheckerBatch.Arg("-checkerTarget"), AvatarCheckerBatch.Arg("-checkerOut"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exitCode = 2;
            }
            finally
            {
                Debug.Log("[natuAvatarChecker] exit code: " + exitCode);
                EditorApplication.Exit(exitCode);
            }
        }
    }
}
