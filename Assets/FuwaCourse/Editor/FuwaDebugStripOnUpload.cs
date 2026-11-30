using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// 2026-11-30 てじゃ「前あったデバッグモードってけしちゃった？」→ A「テストビルドの時だけ入る」：
//  デバッグ物（入口左のボタン3つ＝FuwaHub/TestButtons、デバッグ飛行 FuwaSystem/DebugFly、Gキーのふわふわ呼び出し FuwaSystem/DebugBallSummon）はシーンに置いたまま、
//  ビルドの時に「テストビルド（Build & Test）」かを見て、そうでなければ（アップ・Android・わからない時）ビルドの中身だけオフにする。シーンのファイルは書きかえない。
//  見分け方：VRChat SDK はテストの時だけ VRC_SdkBuilder.RunExportSceneResourceAndRun… を通るので、ビルド中の呼び出し元をさかのぼって探す。
//  （11/27 公開前に一度シーンから消した物を、消す直前の版 619681162^ から戻した）
public class FuwaDebugStripOnUpload : IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public static readonly string[] DebugPaths = { "FuwaHub/TestButtons", "FuwaSystem/DebugFly", "FuwaSystem/DebugBallSummon" };

    //  ※1 呼び出し元（RunExportSceneResourceAndRun…）を探す → 見えなかった。※2 VRC_SdkBuilder.ActiveBuildType → パネルからのビルドでは None のまま（2026-11-30）。
    //  → SDK はテストの時だけ VRC_SdkBuilder.RunExportSceneResourceAndRunWithResult（Func<bool>）を呼ぶので、そこに「テスト中」の印をつけて呼ぶ包みをかぶせる
    static bool _testing;
    public static bool IsTestBuild() { Debug.Log("[デバッグ物] テストビルド？ " + _testing); return _testing; }

    [InitializeOnLoadMethod]
    static void Hook() { EditorApplication.update -= Wrap; EditorApplication.update += Wrap; }
    static System.Reflection.FieldInfo _field;
    static System.Func<bool> _mine;
    static void Wrap()
    {
        if (_field == null)
        {
            var t = System.AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("VRC.SDKBase.Editor.VRC_SdkBuilder")).FirstOrDefault(x => x != null);
            _field = t?.GetField("RunExportSceneResourceAndRunWithResult", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (_field == null) { EditorApplication.update -= Wrap; Debug.LogWarning("[デバッグ物] SDK のテストビルドの入口が見つからない（デバッグ物はいつもオフになる）"); return; }
        }
        var cur = _field.GetValue(null) as System.Func<bool>;
        if (cur == null || cur == _mine) return;   // まだ SDK が入れていない／もう包んである
        var orig = cur;
        _mine = () => { _testing = true; try { return orig(); } finally { _testing = false; } };
        _field.SetValue(null, _mine);
    }

    static void Clear(UdonSharp.UdonSharpBehaviour u)
    {
        var ub = UdonSharpEditor.UdonSharpEditorUtility.GetBackingUdonBehaviour(u);
        if (ub != null && !ub.publicVariables.TrySetVariableValue("debugFly", null)) Debug.LogWarning("[デバッグ物] debugFly を空にできなかった：" + u.name);
    }

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (Application.isPlaying) return;   // エディタの再生ではそのまま
        bool test = IsTestBuild();
        int n = 0;
        foreach (var path in DebugPaths)
        {
            var parts = path.Split('/');
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
            var t = root ? root.transform.Find(string.Join("/", parts.Skip(1))) : null;
            if (t == null) continue;
            if (!test) { t.gameObject.SetActive(false); n++; }
        }
        if (!test)
        {
            // 落下判定などが見ている debugFly は空にする（隠した物の関数を呼ぶと、初期化されていない Udon から戻り値が取れずに止まるおそれ。公開時に消した時と同じ形）
            int f = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var c in root.GetComponentsInChildren<FuwaPlayerCatcher>(true)) if (c.debugFly != null) { c.debugFly = null; Clear(c); f++; }
                foreach (var c in root.GetComponentsInChildren<FuwaHazard>(true)) if (c.debugFly != null) { c.debugFly = null; Clear(c); f++; }
            }
            Debug.Log("[デバッグ物] debugFly を空に：" + f + " 個");
        }
        Debug.Log(test ? "[デバッグ物] テストビルドなので入れたまま" : "[デバッグ物] アップ用のビルドなので " + n + " 個をオフにした（テストビルドの時だけ使える）");
    }
}
