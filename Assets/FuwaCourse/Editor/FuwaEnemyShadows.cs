using System.Linq;
using UnityEditor;
using UnityEngine;
using UdonSharp;
using UdonSharpEditor;

// まものの足元の丸い影（2026-10-09 てじゃ「まものの影がない」）。ふわふわ・プレイヤーと同じ FuwaCourse/BlobDecal の見えない箱。
// 箱は見た目（visual）の子にするので、倒されて見た目が消えると影も消える。巣にもぐると箱より上に地面が来て影が出ない。
// 箱は「地面の少し上〜下 ShadowBelow m」まで。跳ねて高く上がると地面が箱の下のふちに近づいて、だんだん薄くなって消える。
// スクリプトは足さない（毎フレームの計算なし）。何度実行してもよい（前の影は作り直す）
public static class FuwaEnemyShadows
{
    const string MatPath = "Assets/FuwaCourse/Materials/EnemyShadowDecal.mat";
    const float ShadowAbove = 0.6f, ShadowBelow = 2.6f;
    const float SizeK = 1.15f;   // 体の幅に対する影の直径

    [MenuItem("FuwaCourse/済み（押す前に相談）/まものの影をつける")]
    public static void Menu() { Debug.Log(Run()); }

    public static string Run()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            mat = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/FuwaCourse/Materials/BallShadowDecal.mat"));
            mat.SetFloat("_Alpha", 0.6f);
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        int n = 0; var log = new System.Text.StringBuilder();
        void Add(Transform root, Transform visual)
        {
            if (visual == null) return;
            var old = visual.Find("Shadow"); if (old != null) Object.DestroyImmediate(old.gameObject);
            // 体の幅（LODの軽い版は除いて、見た目のいちばん大きい物で測る）
            var rs = visual.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
            if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            // 地面：自分の当たり判定は無視して真下へ
            var cols = root.GetComponentsInChildren<Collider>(true);
            var hits = Physics.RaycastAll(b.center + Vector3.up * 0.2f, Vector3.down, 6f, (1 << 0) | (1 << 11), QueryTriggerInteraction.Ignore)
                .Where(h => !cols.Contains(h.collider)).OrderBy(h => h.distance).ToArray();
            float groundY = hits.Length > 0 ? hits[0].point.y : b.min.y;
            float size = Mathf.Max(b.size.x, b.size.z) * SizeK;
            var go = new GameObject("Shadow", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(visual, false);
            var mr = go.GetComponent<MeshRenderer>();
            go.GetComponent<MeshFilter>().sharedMesh = cube; mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            go.layer = visual.gameObject.layer;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            // ワールドで：中心は地面から (上-下)/2、高さ 上+下、幅 size。見た目の拡大・回転を打ち消して置く
            go.transform.position = new Vector3(b.center.x, groundY + (ShadowAbove - ShadowBelow) * 0.5f, b.center.z);
            go.transform.rotation = Quaternion.identity;
            var ls = visual.lossyScale;
            go.transform.localScale = new Vector3(size / ls.x, (ShadowAbove + ShadowBelow) / ls.y, size / ls.z);
            go.GetComponent<MeshFilter>().sharedMesh = GroundMesh(groundY);
            n++;
            log.Append(root.name + "(" + size.ToString("F2") + "m, 地面まで " + (b.min.y - groundY).ToString("F2") + ") ");
        }
        foreach (var e in Object.FindObjectsOfType<FuwaEnemy>(true)) Add(e.transform, e.visual);
        foreach (var m in Object.FindObjectsOfType<FuwaMama>(true)) Add(m.transform, m.visual);
        foreach (var d in Object.FindObjectsOfType<FuwaDemoMonster>(true)) Add(d.transform, d.transform.Find("Body"));
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return "まものの影 " + n + "体: " + log + " / " + SetupGroundShadows();
    }

    // スマホ・Quest（深度なしの BlobDecal）用：箱のメッシュの uv2 に地面の世界の高さを入れる（uv2=(地面の y, 2)。ふつうの Cube の uv2 はライトマップ用 0〜1 なので 2 で見分ける）。
    // スマホは箱を地面の面に平らにつぶして描くので、まものが跳ねても影は地面に残る（2026-11-21）。高さごとに1つのメッシュ（1cm 単位で共有）
    const string MeshDir = "Assets/FuwaCourse/Generated/EnemyShadow";
    static Mesh GroundMesh(float groundY)
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/FuwaCourse/Generated", "EnemyShadow");
        int cm = Mathf.RoundToInt(groundY * 100f);
        string mp = MeshDir + "/EnemyShadow_" + (cm < 0 ? "m" + (-cm) : cm.ToString()) + ".asset";
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
        bool isNew = !m;
        if (isNew) { m = Object.Instantiate(Resources.GetBuiltinResource<Mesh>("Cube.fbx")); m.name = "EnemyShadow_" + cm; }
        var uv = new Vector2[m.vertexCount]; for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(cm / 100f, 2f);
        m.uv2 = uv;
        if (isNew) AssetDatabase.CreateAsset(m, mp); else EditorUtility.SetDirty(m);
        return m;
    }

    // 今ある影の箱（作り直さずに）のメッシュだけ差しかえる。地面の高さは箱の位置から（中心＝地面＋(上−下)/2）
    [MenuItem("FuwaCourse/まものの影：スマホ用に地面の高さを入れる（作り直さない）")]
    public static void SetGroundMenu() { Debug.Log(SetGround()); }
    public static string SetGround()
    {
        int n = 0;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (r.sharedMaterial != mat || r.name != "Shadow") continue;
            float groundY = r.transform.position.y - (ShadowAbove - ShadowBelow) * 0.5f;
            var mf = r.GetComponent<MeshFilter>(); Undo.RecordObject(mf, "EnemyShadow"); mf.sharedMesh = GroundMesh(groundY); EditorUtility.SetDirty(mf); n++;
        }
        AssetDatabase.SaveAssets();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return "まものの影 " + n + " 個に地面の高さ";
    }
    // PC は地面のシェーダーで描く（FuwaEnemyGroundShadows、2026-12-02）。今ある箱 Shadow から、見た目・直径・地面までの高さを集めて渡す。
    // 箱を作り直したら（Run）自動でかけ直す。本体（Udon）は作り直さず中身だけ入れかえる（ネットワークIDの一覧に消えた物が残るとビルドが止まる）
    [MenuItem("FuwaCourse/まものの影：地面シェーダー方式（PC）をつなぎ直す")]
    public static void SetupGroundMenu() { Debug.Log(SetupGroundShadows()); }
    public static string SetupGroundShadows()
    {
        string path = "Assets/FuwaCourse/Scripts/FuwaEnemyGroundShadows.asset";
        if (AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path) == null)
        {
            var prog = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
            prog.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/FuwaCourse/Scripts/FuwaEnemyGroundShadows.cs");
            AssetDatabase.CreateAsset(prog, path); AssetDatabase.SaveAssets();
        }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        var boxes = Object.FindObjectsOfType<MeshRenderer>(true).Where(r => r.sharedMaterial == mat && r.name == "Shadow" && r.transform.parent != null)
            .OrderBy(r => r.transform.root.name).ThenBy(r => r.transform.parent.parent != null ? r.transform.parent.parent.name : "").ToArray();
        var sys = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "FuwaSystem" && t.parent == null);
        var ht = sys.Find("EnemyGroundShadows");
        var go = ht != null ? ht.gameObject : new GameObject("EnemyGroundShadows");
        go.transform.SetParent(sys, false);
        GameObjectUtility.SetStaticEditorFlags(go, 0);
        var sh = go.GetComponent<FuwaEnemyGroundShadows>();
        if (sh == null) sh = UdonSharpUndo.AddComponent<FuwaEnemyGroundShadows>(go);
        var bodyList = boxes.Select(b => b.transform.parent).ToList();
        var boxList = boxes.ToList();
        // あそびばのぬいぐるみ（FuwaPlaygroundPlush）：箱は持った時の光る輪郭に入らないよう外に出して Plush0Shadow（FuwaKeepUpright でついていく）。2026-12-02 てじゃ「あそびばも同じになってる？」
        foreach (var pl in Object.FindObjectsOfType<FuwaPlaygroundPlush>(true))
        {
            if (pl.visual == null || pl.transform.parent == null) continue;
            var bx = pl.transform.parent.Find(pl.name + "Shadow"); var br = bx != null ? bx.GetComponent<MeshRenderer>() : null;
            if (br == null) continue;
            var body = pl.visual.Find("Body") != null ? pl.visual.Find("Body") : pl.visual;
            bodyList.Add(body); boxList.Add(br);
        }
        int n = boxList.Count;
        sh.bodies = new Transform[n]; sh.boxes = new Renderer[n]; sh.sizes = new float[n]; sh.restGaps = new float[n];
        for (int i = 0; i < n; i++)
        {
            var b = boxList[i];
            float groundY = b.transform.position.y - (ShadowAbove - ShadowBelow) * 0.5f;
            sh.bodies[i] = bodyList[i]; sh.boxes[i] = b;
            sh.sizes[i] = b.transform.lossyScale.x;
            sh.restGaps[i] = Mathf.Max(0f, bodyList[i].position.y - groundY);
        }
        UdonSharpEditorUtility.CopyProxyToUdon(sh);
        var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(sh);
        if (ub != null) { var so = new SerializedObject(ub); so.FindProperty("_syncMethod").intValue = (int)VRC.SDKBase.Networking.SyncType.None; so.ApplyModifiedPropertiesWithoutUndo(); }
        EditorUtility.SetDirty(sh);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(sys.gameObject.scene);
        return "地面シェーダー方式のまものの影 " + n + " 体";
    }
    // まものの部品か（本物の影は出さない。うそ影だけ）
    public static bool IsMonsterPart(Transform t)
    {
        return t.GetComponentInParent<FuwaEnemy>(true) != null || t.GetComponentInParent<FuwaMama>(true) != null || t.GetComponentInParent<FuwaDemoMonster>(true) != null;
    }

    // まものの本物の影をやめる（2026-12-02 てじゃ「うそかげに目が飛び出てる分の影があるのがいらない」「ママも」）。
    // 「焼きをやめる」で目・体が近くだけ影（SmallShadows）や遠いと影オフ（FarShadows）に入り、近くで本物の影がオンになって、うそ影の丸から目の形がはみ出していた。
    // 全部の影の切り替え（FuwaFarShadows・FuwaTierShadows）の一覧から外して、影オフにする。何度押してもよい
    [MenuItem("FuwaCourse/まものの影：本物の影をやめる（うそ影だけに）")]
    public static void NoRealShadowMenu() { Debug.Log(NoRealShadows()); }
    public static string NoRealShadows()
    {
        var log = new System.Text.StringBuilder("[まものの本物の影をやめる] ");
        int off = 0;
        var parts = new System.Collections.Generic.HashSet<Renderer>();
        foreach (var r in Object.FindObjectsOfType<Renderer>(true))
        {
            if (!r.gameObject.scene.IsValid() || !IsMonsterPart(r.transform)) continue;
            parts.Add(r);
            if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) { Undo.RecordObject(r, "no real shadow"); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; EditorUtility.SetDirty(r); off++; }
        }
        log.Append("影オフ " + off + " ");
        T[] Keep<T>(T[] a, bool[] k, int n) => a != null && a.Length == n ? a.Where((x, i) => k[i]).ToArray() : a;
        foreach (var fs in Resources.FindObjectsOfTypeAll<FuwaFarShadows>().Where(x => x && x.gameObject.scene.IsValid() && !EditorUtility.IsPersistent(x) && x.targets != null))
        {
            int n = fs.targets.Length; var k = fs.targets.Select(r => !(r && parts.Contains(r))).ToArray();
            int rm = k.Count(b => !b); if (rm == 0) continue;
            Undo.RecordObject(fs, "no real shadow");
            fs.targets = Keep(fs.targets, k, n); fs.centers = Keep(fs.centers, k, n); fs.radii = Keep(fs.radii, k, n); fs.targetStage = Keep(fs.targetStage, k, n);
            UdonSharpEditorUtility.CopyProxyToUdon(fs); EditorUtility.SetDirty(fs);
            log.Append(fs.name + " -" + rm + " ");
        }
        foreach (var ts in Resources.FindObjectsOfTypeAll<FuwaTierShadows>().Where(x => x && x.gameObject.scene.IsValid() && !EditorUtility.IsPersistent(x) && x.targets != null))
        {
            int n = ts.targets.Length; var k = ts.targets.Select(r => !(r && parts.Contains(r))).ToArray();
            int rm = k.Count(b => !b); if (rm == 0) continue;
            Undo.RecordObject(ts, "no real shadow");
            ts.targets = Keep(ts.targets, k, n); ts.centers = Keep(ts.centers, k, n); ts.radii = Keep(ts.radii, k, n); ts.tiers = Keep(ts.tiers, k, n);
            UdonSharpEditorUtility.CopyProxyToUdon(ts); EditorUtility.SetDirty(ts);
            log.Append(ts.name + " -" + rm + " ");
        }
        log.Append(FuwaFarShadowsStageFix.Run());
        UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
        return log.ToString();
    }
}
