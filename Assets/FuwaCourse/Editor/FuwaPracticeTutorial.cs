using System.Collections.Generic;
using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;

// チュートリアル（FuwaCourse0）をまるごと一本道に組み立てる。何度実行しても同じ形に作り直す（FuwaCourse0/Tutorial を消して作る）。
// 入口の島（ロビーから着く）→ 説明の小道（区画 BaySpan ごとに壁1枚、お手本台＋看板＋ためし撃ちの場所）→ キノコの島（元のスタートの島を動かす）
// → 短いれんしゅうコース（チェックポイント・ゴールは元のものを動かす）。道はコースの前へまっすぐ、左右にゆるくうねる。
// 区画を足す（Bays に足す）と、キノコの島から先も自動で後ろへずれる。
public static class FuwaPracticeTutorial
{
    const string Course = "FuwaCourse0";
    const string RootName = "Tutorial";
    const string MeshDir = "Assets/FuwaCourse/Meshes/Tutorial";

    // 道の中心線の制御点（ワールドのXZ）。Run で Lane() から作る
    static Vector2[] Ctrl = new Vector2[0];
    // スタートの島の柵（StartArea のローカルで、+x から +z へ測った角度）。この範囲の柵をなくして小道を通す
    const float GapFrom = -128f, GapTo = -52f;   // 後ろ（-z、小道が入ってくる側）を開ける
    const float Top = 3.0f;        // 道の上面（今のれんしゅうの道と同じ）
    const float Thick = 0.3f;
    const float HalfW = 1.75f;
    const float Stripe = 0.6f;     // しましまの幅（今の道と同じ）
    // 島（BevelCyl）の上面の高さ。Run で実物の地面（WarpGround）の上面から測る（道の上面3.0より1cmちょっと高い）
    static float IslandTop = 3.012f;

    // お手本区画：小道の上の位置（入口からの距離 m）と中身
    struct Bay
    {
        public float s; public string key; public string ja; public string en;
        public Bay(float s, string key, string ja, string en) { this.s = s; this.key = key; this.ja = ja; this.en = en; }
    }
    const float BaySpan = 11f;   // 区画の長さ（となりの区画との間隔。さかいめに壁が1枚）
    const float SignAlong = 1.0f;   // 見本島の看板：島の中心から道に沿って先へ
    // ためし撃ちの場所（spot）と呼ぶ範囲（zone、長さ zoneLen）：見本島の中心から 道に沿って(along)・島の外向き(lat) m
    // ためし撃ちの場所：看板から 道に沿って(x)・島の外向き(y) m（全区画同じ。2026-10-12）。呼ぶ範囲はそこから島の外向きに ZoneFromSpotLat
    static readonly Vector2 SpotFromSign = new Vector2(-1.40f, -1.44f);
    const float ZoneFromSpotLat = 0.56f;
    // 下の表の spot/zone の位置は今は使っていない（zoneLen だけ使う）
    static readonly Dictionary<string, (float spotAlong, float spotLat, float zoneAlong, float zoneLat, float zoneLen)> TrySpots = new Dictionary<string, (float, float, float, float, float)>
    {
        { "TapCharge", (-0.30f, -3.45f, -0.32f, -2.89f, 6.89f) },
        { "Down",      (-0.62f, -3.68f, -0.68f, -3.15f, 6.86f) },
        { "Steep",     (-0.96f, -3.85f, -0.95f, -3.27f, 6.91f) },
        { "Center",    (-1.25f, -3.63f, -1.20f, -3.01f, 6.94f) },
        { "Air",       (-0.37f, -3.52f, -0.40f, -2.95f, 6.88f) },
        { "Wind",      (-0.70f, -3.79f, -0.74f, -3.25f, 6.87f) },
        { "Monster",   (-1.02f, -3.80f, -1.09f, -3.28f, 6.83f) },
    };
    static readonly Bay[] Bays =
    {
        new Bay(7.5f, "TapCharge",
            "<size=130%><color=#FF6B5C>ショットとチャージ</color></size>\nショットは溜め時間で変わる\n長く溜めるほど強く飛ぶ\n近くで撃つともっと強い",   // 2026-11-24 てじゃ（11-25「ショットは溜め時間で変わる」に）
            "<size=130%><color=#FF6B5C>Shot & Charge</color></size>\nCharge time changes your shot\nThe longer you charge, the stronger it flies\nCloser shots are even stronger"),
        new Bay(15.0f, "Down",
            "<size=130%><color=#FF6B5C>下に撃っても上がる</color></size>\nショットはいつも上に持ち上げる\n低いふわふわは上から撃とう",   // 2026-11-24 てじゃ「もっとシンプルに」
            "<size=130%><color=#FF6B5C>Shooting down still lifts it</color></size>\nYour shot always lifts the fluff\nShoot a low fluff from above"),
        new Bay(0f, "Steep",
            "<size=130%><color=#FF6B5C>上を向きすぎに注意</color></size>\n上に撃つと前に飛ばない\n前に行くならまっすぐ撃とう",   // 2026-11-24 てじゃ
            "<size=130%><color=#FF6B5C>Don't aim too high</color></size>\nShooting upward won't move it forward\nTo go forward, shoot straight"),
        new Bay(22.5f, "Center",
            "<size=130%><color=#FF6B5C>端に当てよう</color></size>\nショットの外側に当てると引き寄せる\n飛ぶ方向をコントロールしよう！",   // 2026-11-24 てじゃ「もーっとシンプルに」／11-28「ショットの外側に」
            "<size=130%><color=#FF6B5C>Hit it with the edge</color></size>\nThe outer edge of your shot pulls it in\nControl where it flies!"),
        new Bay(0f, "Air",
            "<size=130%><color=#FF6B5C>空気ぎれ</color></size>\n連打すると空気がなくなる\nチャージで一気に回復\n撃つのを止めればゆっくり回復",   // 2026-11-24 てじゃ
            "<size=130%><color=#FF6B5C>Running out of air</color></size>\nRapid taps use up your air\nCharging refills it at once\nStop shooting and it refills slowly"),
        new Bay(0f, "Wind",
            "<size=130%><color=#FF6B5C>風に注意</color></size>\nふわふわは風に飛ばされる\n溜めて撃った直後は流されにくい",   // 2026-11-24 てじゃ
            "<size=130%><color=#FF6B5C>Watch the wind</color></size>\nThe wind blows the fluff away\nRight after a charged shot, it drifts less"),
        new Bay(0f, "Monster",
            "<size=130%><color=#FF6B5C>まもの</color></size>\nふわふわめがけて飛んでくる\nショットを当てて吹っ飛ばし\nトゲや落下でやっつけよう",   // 2026-11-25 てじゃ（1行目）
            "<size=130%><color=#FF6B5C>Monsters</color></size>\nThey fly straight at your fluff\nBlast them with your shot\nKnock them into thorns or off the edge"),
        // （「横風」「まもの」は一度外したが、てじゃが歩いてみて「そんなに長くなかった」ので戻した 2026-10-08）
        // 「溜めると吸い寄せる」は 2026-10-08 に仕組みごとなくした（端撃ちのじゃまになるので。chargePull=0）
    };

    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/説明の小道を作り直す")]
    public static void Menu() { Debug.Log(Run()); }

    // ---------- 中心線 ----------
    static Vector2 CR(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    // 0.05m刻みでたどった点の列（位置・距離）
    static List<Vector2> Dense(out List<float> dist)
    {
        var pts = new List<Vector2>();
        int n = Ctrl.Length;
        for (int i = 0; i < n - 1; i++)
        {
            Vector2 p0 = Ctrl[Mathf.Max(0, i - 1)], p1 = Ctrl[i], p2 = Ctrl[i + 1], p3 = Ctrl[Mathf.Min(n - 1, i + 2)];
            for (int k = 0; k < 200; k++) pts.Add(CR(p0, p1, p2, p3, k / 200f));
        }
        pts.Add(Ctrl[n - 1]);
        dist = new List<float> { 0f };
        for (int i = 1; i < pts.Count; i++) dist.Add(dist[i - 1] + (pts[i] - pts[i - 1]).magnitude);
        return pts;
    }

    // ---------- 道の形（道の上の距離 d ごとの、半分の幅・上面の高さ・溝） ----------
    // 説明の小道（キノコの島まで）は幅 HalfW・高さ Top のまま。最後の本番の道は広く、登り坂と溝がある（Run で決める）
    static System.Func<float, float> PathHalfW = d => HalfW;
    // チェックポイントの光るキノコの丸太の中心を、道のふちから外へ何m（2026-11-22 てじゃ「チュートリアルの最初のチェックポイントきのこ、どっちも道にかぶってる」
    //  → 0.28 だと丸太（半径0.45＋苔）が道に 0.27〜0.30m かぶっていた。ふちから 8cm 外まで出すと 0.56）
    const float MushOut = 0.56f;
    // 左側（お手本の島と反対）だけ広げる分。説明の区画の間だけ（2026-10-09 てじゃ「道も左側にもうちょい広く」）
    const float BayLeftExtra = 0.8f;
    static System.Func<float, float> PathExtraL = d => 0f;
    // 島に入るところで、道のふちを島のふちへ弧でつなぐぶんの広がり（右・左）。Run で決める
    static System.Func<float, float> PathFilletR = d => 0f, PathFilletL = d => 0f;
    const float FilletR = 2.0f;
    static float WidthR(float d) { return PathHalfW(d) + PathFilletR(d); }
    static float WidthL(float d) { return PathHalfW(d) + PathExtraL(d) + PathFilletL(d); }
    static System.Func<float, float> PathTop = d => Top;
    static float GrooveD0 = -1f, GrooveD1 = -1f;   // 溝（道が切れている所）の道の上の距離。なければ -1

    // 距離 s の位置（高さは道の上面）と向き（水平）
    static void At(List<Vector2> pts, List<float> dist, float s, out Vector3 pos, out Vector3 fwd)
    {
        int i = 1;
        while (i < dist.Count - 1 && dist[i] < s) i++;
        float t = Mathf.InverseLerp(dist[i - 1], dist[i], s);
        Vector2 p = Vector2.Lerp(pts[i - 1], pts[i], t);
        Vector2 d = (pts[i] - pts[i - 1]).normalized;
        pos = new Vector3(p.x, PathTop(s), p.y);
        fwd = new Vector3(d.x, 0f, d.y);
    }

    // 道のつながっている区間（溝で切れる）
    static List<Vector2> PathPieces(float len)
    {
        var list = new List<Vector2>();
        if (GrooveD0 > 0f && GrooveD1 > GrooveD0 && GrooveD1 < len) { list.Add(new Vector2(0f, GrooveD0)); list.Add(new Vector2(GrooveD1, len)); }
        else list.Add(new Vector2(0f, len));
        return list;
    }

    // ---------- 見た目の道：ほかのコース（FuwaCourse1Builder / FuwaCourse3Builder）と同じ、上の角を丸めた断面 ----------
    // 半径 Bevel・BevelSteps 段の丸め。溝に面した端も丸める（コース3と同じ）。道の両はしは島の中に埋まるのでふただけ。
    // 当たり判定は PathMesh（角あり）
    const float Bevel = 0.08f;
    const int BevelSteps = 4;

    static List<Vector4> BevelProfile(float W, float WL = -1f)
    {
        if (WL < 0f) WL = W;   // 左側の半分の幅（右とちがう時だけ）
        // (横, 高さ, 法線の横, 法線の上)
        var prof = new List<Vector4> { new Vector4(-WL, -Thick, -1, 0) };
        for (int i = 0; i <= BevelSteps; i++) { float a = Mathf.PI - (Mathf.PI / 2) * i / BevelSteps; prof.Add(new Vector4(-WL + Bevel + Bevel * Mathf.Cos(a), -Bevel + Bevel * Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(a))); }
        for (int i = 0; i <= BevelSteps; i++) { float a = Mathf.PI / 2 - (Mathf.PI / 2) * i / BevelSteps; prof.Add(new Vector4(W - Bevel + Bevel * Mathf.Cos(a), -Bevel + Bevel * Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(a))); }
        prof.Add(new Vector4(W, -Thick, 1, 0));
        return prof;
    }

    static Mesh BevelPathMesh(List<Vector2> pts, List<float> dist, Matrix4x4 toLocal)
    {
        float len = dist[dist.Count - 1];
        var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>();
        var A = new List<int>(); var B = new List<int>();
        foreach (var pc in PathPieces(len))
        {
            float s0p = pc.x, s1p = pc.y;
            bool b0 = s0p > 0.01f, b1 = s1p < len - 0.01f;   // 溝に面した端だけ丸める
            // 断面を置く位置：(位置, 内側へのへこみ, 端の丸めの角度, 向き)
            var st = new List<Vector4>();
            if (b0) for (int k = BevelSteps; k >= 1; k--) { float th = (Mathf.PI / 2) * k / BevelSteps; st.Add(new Vector4(s0p + Bevel * (1 - Mathf.Sin(th)), Bevel * (1 - Mathf.Cos(th)), th, -1)); }
            float a0 = b0 ? s0p + Bevel : s0p, a1 = b1 ? s1p - Bevel : s1p;
            // 0.2m刻み＋しまの境目（境目で色がちょうど切り替わるように）
            var mids = new List<float>();
            int segs = Mathf.Max(1, Mathf.CeilToInt((a1 - a0) / 0.2f));
            for (int k = 0; k <= segs; k++) mids.Add(Mathf.Lerp(a0, a1, k / (float)segs));
            for (float b = Mathf.Ceil(a0 / Stripe) * Stripe; b < a1 - 1e-3f; b += Stripe) if (b > a0 + 1e-3f) mids.Add(b);
            mids.Sort();
            for (int i = mids.Count - 1; i > 0; i--) if (mids[i] - mids[i - 1] < 1e-3f) mids.RemoveAt(i);
            foreach (var m in mids) st.Add(new Vector4(m, 0, 0, 0));
            if (b1) for (int k = 1; k <= BevelSteps; k++) { float th = (Mathf.PI / 2) * k / BevelSteps; st.Add(new Vector4(s1p - Bevel * (1 - Mathf.Sin(th)), Bevel * (1 - Mathf.Cos(th)), th, 1)); }

            var rings = new List<int>(); int P = 0;
            foreach (var sv in st)
            {
                float s = sv.x, inset = sv.y, th = sv.z, dir = sv.w;
                var prof = BevelProfile(WidthR(s), WidthL(s)); P = prof.Count;
                At(pts, dist, s, out var c, out var f);
                var right = new Vector3(f.z, 0f, -f.x);
                float slope = (PathTop(s + 0.05f) - PathTop(s - 0.05f)) / 0.1f;
                var t3 = (f + Vector3.up * slope).normalized;
                var up = Vector3.Cross(t3, right).normalized; if (up.y < 0f) up = -up;
                rings.Add(V.Count);
                foreach (var q in prof)
                {
                    // 端の丸め：断面の法線の向きに inset だけ内側へ寄せる
                    float qx = q.x - q.z * inset, qy = q.y - q.w * inset;
                    V.Add(toLocal.MultiplyPoint3x4(c + right * qx + Vector3.up * qy));
                    var nn = (right * q.z + up * q.w).normalized * Mathf.Cos(th) + t3 * dir * Mathf.Sin(th);
                    N.Add(toLocal.MultiplyVector(nn).normalized);
                    UV.Add(new Vector2(q.x, s));
                }
            }
            for (int r = 0; r < st.Count - 1; r++)
            {
                int stripe = Mathf.FloorToInt(((st[r].x + st[r + 1].x) * 0.5f) / Stripe) % 2;
                var T = stripe == 0 ? A : B;
                int ra = rings[r], rb = rings[r + 1];
                for (int i = 0; i < P - 1; i++) { int x0 = ra + i, x1 = ra + i + 1, y0 = rb + i, y1 = rb + i + 1; T.AddRange(new[] { x0, y0, x1, x1, y0, y1 }); }
                // 底
                int bb = V.Count; var down = toLocal.MultiplyVector(Vector3.down).normalized;
                foreach (int idx in new[] { ra, rb }) { V.Add(V[idx]); V.Add(V[idx + P - 1]); N.Add(down); N.Add(down); UV.Add(Vector2.zero); UV.Add(Vector2.zero); }
                A.AddRange(new[] { bb, bb + 1, bb + 2, bb + 1, bb + 3, bb + 2 });
            }
            // 両はしのふた（扇形）
            foreach (var (ri, sign) in new[] { (0, -1f), (st.Count - 1, 1f) })
            {
                At(pts, dist, st[ri].x, out _, out var f);
                var nrm = toLocal.MultiplyVector(f * sign).normalized;
                int cb = V.Count;
                for (int i = 0; i < P; i++) { V.Add(V[rings[ri] + i]); N.Add(nrm); UV.Add(Vector2.zero); }
                for (int i = 1; i < P - 1; i++) A.AddRange(new[] { cb, cb + i, cb + i + 1 });
            }
        }
        // 三角形の向きを、決めた法線にそろえる
        foreach (var T in new[] { A, B })
            for (int i = 0; i < T.Count; i += 3)
            {
                Vector3 p0 = V[T[i]], p1 = V[T[i + 1]], p2 = V[T[i + 2]];
                Vector3 want = N[T[i]] + N[T[i + 1]] + N[T[i + 2]];
                if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), want) < 0f) { int tmp = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = tmp; }
            }
        var m2 = new Mesh { name = "Course0_TutorialPath_Bevel" };
        m2.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m2.SetVertices(V); m2.SetNormals(N); m2.SetUVs(0, UV);
        m2.subMeshCount = 2; m2.SetTriangles(A, 0); m2.SetTriangles(B, 1);
        m2.RecalculateBounds(); m2.RecalculateTangents();
        return m2;
    }

    // ---------- 当たり判定の道（角ありの箱。幅・高さ・溝は見た目と同じ） ----------
    static Mesh PathMesh(List<Vector2> pts, List<float> dist, Matrix4x4 toLocal)
    {
        float len = dist[dist.Count - 1];
        var V = new List<Vector3>(); var T = new List<int>();
        foreach (var pc in PathPieces(len))
        {
            float s0p = pc.x, s1p = pc.y;
            int n = Mathf.Max(1, Mathf.CeilToInt((s1p - s0p) / 0.25f));
            int first = V.Count;
            for (int k = 0; k <= n; k++)
            {
                float s = Mathf.Lerp(s0p, s1p, k / (float)n), W = WidthR(s), WL = WidthL(s);
                At(pts, dist, s, out var c, out var f);
                var r = new Vector3(f.z, 0f, -f.x);
                // 断面の4点：左上・右上・右下・左下
                V.Add(toLocal.MultiplyPoint3x4(c - r * WL)); V.Add(toLocal.MultiplyPoint3x4(c + r * W));
                V.Add(toLocal.MultiplyPoint3x4(c + r * W + Vector3.down * Thick)); V.Add(toLocal.MultiplyPoint3x4(c - r * WL + Vector3.down * Thick));
            }
            for (int k = 0; k < n; k++)
            {
                int a = first + k * 4, b = a + 4;
                for (int q = 0; q < 4; q++) { int q1 = (q + 1) % 4; T.AddRange(new[] { a + q, b + q, a + q1, a + q1, b + q, b + q1 }); }
            }
            int e = first + n * 4;
            T.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            T.AddRange(new[] { e, e + 2, e + 1, e, e + 3, e + 2 });
        }
        var m = new Mesh { name = "Course0_TutorialPath" };
        m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(V); m.SetTriangles(T, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    static Material Mat(string n)
    {
        return AssetDatabase.FindAssets(n + " t:Material").Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath<Material>(p)).First(x => x != null && x.name == n);
    }

    static GameObject Dup(Transform src, Transform parent, string name)
    {
        var g = Object.Instantiate(src.gameObject, parent, true);
        g.name = name;
        return g;
    }

    static void SetU(Component c, string prop, Object v)
    {
        var so = new SerializedObject(c);
        var p = so.FindProperty(prop);
        if (p == null) { Debug.LogWarning("no prop " + prop + " on " + c.GetType().Name); return; }
        p.objectReferenceValue = v;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetUF(Component c, string prop, float v) { var so = new SerializedObject(c); so.FindProperty(prop).floatValue = v; so.ApplyModifiedPropertiesWithoutUndo(); }
    static void SetUB(Component c, string prop, bool v) { var so = new SerializedObject(c); so.FindProperty(prop).boolValue = v; so.ApplyModifiedPropertiesWithoutUndo(); }

    static void SetArr(Component c, string prop, float[] v)
    {
        var so = new SerializedObject(c); var p = so.FindProperty(prop); p.arraySize = v.Length;
        for (int i = 0; i < v.Length; i++) p.GetArrayElementAtIndex(i).floatValue = v[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetArrV(Component c, string prop, Vector3[] v)
    {
        var so = new SerializedObject(c); var p = so.FindProperty(prop); p.arraySize = v.Length;
        for (int i = 0; i < v.Length; i++) p.GetArrayElementAtIndex(i).vector3Value = v[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Sync(Component c)
    {
        if (c is UdonSharp.UdonSharpBehaviour u) UdonSharpEditorUtility.CopyProxyToUdon(u);
    }

    // ---------- 一本道のレイアウト ----------
    // 入口の島の中心（＝元のれんしゅうのスタートの島の位置）から、コースの前（FuwaCourse0 の forward）へまっすぐ、左右にゆるくうねる
    static readonly Vector3 Origin = new Vector3(-2.01f, 0f, 14.84f);
    // 本番の道が右に曲がるぶん、ロビーから見て右に傾いて見えるので、入口の島を軸に全体を左へ回す（2026-10-08 てじゃ）
    const float TurnLeftDeg = 15f;
    const float Sway = 1.3f, SwayLen = 40f;   // うねりの幅と周期(m)
    const float FirstWall = 4.6f;             // 入口の島（半径3）を出てすぐの壁
    const float ToMushroom = 5.0f;            // 最後の壁からキノコの島の中心まで
    // 最後の本番の道（キノコの島〜ゴール。2026-10-08 てじゃ）：キノコの島の中心からの距離 u で並べる
    // 直線 → 右カーブ → 登り坂 → 溝（飛び越える。下は埋まっていて、落ちてもジャンプで上がれる）→ ゆるい斜めの横風（左から右）
    // → チェックポイント → 道の右端にまもの（背後にイバラ）→ ゴール。道は広め（島の柵の入口に合わせて、両はしは元の幅にもどす）
    const float FinHalfW = 2.5f;
    const float FinStraight = 8f;                       // 島の中心からカーブの始まりまで
    const float FinCurveDeg = 75f, FinCurveR = 7f;      // 右カーブ
    const float FinSlopeLen = 6f, FinRise = 1.0f;       // 登り坂
    const float FinGrooveW = 1.0f, FinGrooveDepth = 0.6f;   // 溝。深さ0.6：歩いては上がれない（段差の乗り越えは0.5まで）がジャンプなら上がれる（柵の0.65と同じ）
    const float FinWindLen = 7f, FinWindStrength = 0.5f, FinWindAngle = 30f;   // 横風（右へ、少し前向き）

    static Vector3 Lane(Vector3 fwd, float s)
    {
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        return Origin + fwd * s + right * (Sway * Mathf.Sin(s * 2f * Mathf.PI / SwayLen));
    }

    // 本番の道の障害物（カーブのあと〜溝の手前、道の中に左右互い違い。2026-11-05）
    // カーブのあとに平らな直線を足して、そこにチェックポイントと障害物（2026-11-05 てじゃ「カーブ後に直線増やしてそこに置く」）
    const float FinFlatLen = 8f;                  // 足した直線（坂・溝・横風・まもの・ゴールはそのぶん奥へ）
    const int ObstCount = 3;
    const float ObstFrom = 3.5f, ObstStep = 3f;   // カーブの終わりから最初の障害物まで、間隔(m)（2.5→3.5 てじゃ「ちょっぴり奥へ」）
    const float Cp0Ahead = 6.5f;                 // チェックポイント（Checkpoint0）は最初の障害物のこれだけ手前（カーブの出口の3m手前。てじゃ「もっと手前に」）
    const float ObstOffset = 1.0f;                // 道のまん中から左右へ(m)。道の半分の幅は FinHalfW 2.5
    static readonly int[] ObstProps = { 6, 3, 10 }; // PracticeProp_N のどれを使うか（大きいマカロンの塔など。キャンディは細くて障害物にならない）

    static bool _obstOnly;
    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/本番の道の障害物だけ作り直す")]
    public static void ObstaclesMenu() { Debug.Log(RebuildObstaclesOnly()); }
    public static string RebuildObstaclesOnly()
    {
        _pathOnly = true; _obstOnly = true;
        string r;
        try { r = RunCore(); } finally { _pathOnly = false; _obstOnly = false; }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return "obstacles " + r;
    }

    // 本番の道のふちの小物・障害物（マカロンの塔など）を1個置く
    static GameObject MakeFinalProp(Transform parent, string name, Mesh pm, Material[] mats, Vector3 pos, float yaw)
    {
        float rad = Mathf.Max(pm.bounds.extents.x, pm.bounds.extents.z);
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        g.transform.position = pos;
        g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        g.AddComponent<MeshFilter>().sharedMesh = pm;
        var pr = g.AddComponent<MeshRenderer>(); pr.sharedMaterials = mats;
        // 太陽が真上なので、たての側面に自分の影がしま模様に出る（2026-10-09 てじゃ「マシュマロの影きたない」）→ 影は落とすけど受けない
        pr.receiveShadows = false;
        // 当たり判定：道のレイヤー（人は通れない）。ふわふわは当たってもアウトにせず、ぽよんとはじく
        // （FuwaBounce、いわのみちの頂上の岩と同じ 2.2・面の向き。2026-10-09 てじゃ）
        var cap = g.AddComponent<CapsuleCollider>();
        cap.radius = rad * 0.8f; cap.height = pm.bounds.size.y; cap.center = new Vector3(0f, pm.bounds.size.y * 0.5f, 0f);
        g.layer = 11;
        var fb = UdonSharpUndo.AddComponent<FuwaBounce>(g);
        fb.bounceSpeed = 2.2f; fb.keepTangent = 0.7f; fb.alwaysUp = false; fb.useContactNormal = true; Sync(fb);
        var fbu = UdonSharpEditorUtility.GetBackingUdonBehaviour(fb);
        var fbso = new SerializedObject(fbu); fbso.FindProperty("_syncMethod").intValue = (int)VRC.SDKBase.Networking.SyncType.None; fbso.ApplyModifiedPropertiesWithoutUndo();
        return g;
    }

    // 道の見た目と当たり判定だけ作り直す（看板・島・ためし撃ちの場所など、手で直した所はさわらない）
    static bool _pathOnly; static List<Vector2> _pathOnlyPts; static List<float> _pathOnlyDist;
    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/説明の小道の道だけ作り直す")]
    public static void PathOnlyMenu() { Debug.Log(RebuildPathOnly()); }
    public static string RebuildPathOnly()
    {
        _pathOnly = true;
        try { RunCore(); } finally { _pathOnly = false; }
        var course = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == Course).transform;
        var pathGo = course.Find(RootName + "/TutorialPath");
        Mesh SaveMesh(Mesh m, string path)
        {
            var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (ex == null) { AssetDatabase.CreateAsset(m, path); return m; }
            FuwaBevelTools.CopyInto(ex, m); ex.UploadMeshData(false); EditorUtility.SetDirty(ex); return ex;
        }
        var mesh = SaveMesh(BevelPathMesh(_pathOnlyPts, _pathOnlyDist, pathGo.worldToLocalMatrix), MeshDir + "/Course0_TutorialPath_Bevel.asset");
        var colMesh = SaveMesh(PathMesh(_pathOnlyPts, _pathOnlyDist, pathGo.worldToLocalMatrix), MeshDir + "/Course0_TutorialPath.asset");
        var mf = pathGo.GetComponent<MeshFilter>(); mf.sharedMesh = null; mf.sharedMesh = mesh;
        var mc = pathGo.GetComponent<MeshCollider>(); mc.sharedMesh = null; mc.sharedMesh = colMesh;
        AssetDatabase.SaveAssets();
        return "tutorial path rebuilt " + mesh.vertexCount;
    }

    // 区画のさかいめの「ふわふわだけ止める膜」を、各区画の見本島の手前ラインに置く（2026-10-09 てじゃ：前になくした壁を戻す。
    // ふだんからうすい線が見えて、遠くで消える）。膜は道の左はし〜見本島の外まで（島の上を回り込めないように）
    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/区画のさかいめの膜を作り直す")]
    public static void BarriersMenu() { Debug.Log(RebuildBarriers()); }
    public static string RebuildBarriers()
    {
        _pathOnly = true;
        try { RunCore(); } finally { _pathOnly = false; }
        var course = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == Course).transform;
        var root = course.Find(RootName);
        int n = 0;
        foreach (Transform bay in root)
        {
            if (!bay.name.StartsWith("Bay_")) continue;
            var old = bay.Find("BayBarrier"); if (old != null) Object.DestroyImmediate(old.gameObject);
            if (bay.name == "Bay_TapCharge") continue;   // 最初の区画の手前（入口の島とのさかいめ）はいらない（てじゃ）
            var g = bay.Find("Island/Ground").GetComponent<Renderer>().bounds; float r = g.extents.x;
            float best = 1e9f, dIsl = 0f;
            for (int i = 0; i < _pathOnlyPts.Count; i += 2) { float e = (new Vector2(g.center.x, g.center.z) - _pathOnlyPts[i]).sqrMagnitude; if (e < best) { best = e; dIsl = _pathOnlyDist[i]; } }
            At(_pathOnlyPts, _pathOnlyDist, dIsl - r - 0.15f - 2.67f, out var c, out var f);   // 2026-10-09 てじゃ：ふわふわの出る所を下げたぶん、壁も2.67m手前へ
            var right = new Vector3(f.z, 0f, -f.x);
            // 左は島がないぶん右より短く見えたので1.5m足す（2026-10-12 てじゃ）
            float left = HalfW + BayLeftExtra + 0.3f + 1.5f, rightW = Vector3.Dot(new Vector3(g.center.x, c.y, g.center.z) - c, right) + r + 0.5f;
            MakeBarrier(bay, "BayBarrier", c + right * ((rightW - left) * 0.5f), f, left + rightW);
            n++;
        }
        // キノコの島（本番のスタート）の柵の入口にも：説明の小道のふわふわが島に入らないように（2026-10-09 てじゃ）
        {
            var old = root.Find("MushBarrier"); if (old != null) Object.DestroyImmediate(old.gameObject);
            var g = course.Find("Start/StartArea/Ground").GetComponent<Renderer>().bounds; float r = g.extents.x;
            float best = 1e9f, dIsl = 0f;
            for (int i = 0; i < _pathOnlyPts.Count; i += 2) { float e = (new Vector2(g.center.x, g.center.z) - _pathOnlyPts[i]).sqrMagnitude; if (e < best) { best = e; dIsl = _pathOnlyDist[i]; } }
            float db = dIsl - r + 0.05f;
            At(_pathOnlyPts, _pathOnlyDist, db, out var c, out var f);
            var rgt = new Vector3(f.z, 0f, -f.x);
            float wr = WidthR(db) + 0.3f, wl = WidthL(db) + 0.3f;
            MakeBarrier(root, "MushBarrier", c + rgt * ((wr - wl) * 0.5f), f, wr + wl);
            n++;
        }
        // 見え方：シンプルな光の板（2026-10-12 てじゃ「シンプルに光の板でもいいかも」）。
        // 前の SoftBarrier（ふわふわの近くで格子・波紋が光る）は「まぎらわしい」でやめた
        var mat = BarrierMat();
        mat.SetColor("_Color", new Color(0.55f, 0.85f, 1f, 1f));
        mat.SetFloat("_Alpha", 0.35f); mat.SetFloat("_Height", 2.2f);
        mat.SetFloat("_LineAlpha", 0.8f); mat.SetFloat("_LineWidth", 0.035f); mat.SetFloat("_SideHeight", 1.6f);
        mat.SetFloat("_BandAlpha", 0.12f); mat.SetFloat("_BandSpeed", 0.35f); mat.SetFloat("_BandGap", 1.1f);
        mat.SetFloat("_FadeNear", 14f); mat.SetFloat("_FadeFar", 24f);
        EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
        return "barriers " + n;
    }

    // 入口の島：エアブラスターの台の右（入口から見て）に「持ち方と呼び方」だけの看板（2026-10-09 てじゃ）
    // {vr|…}{pc|…}{mo|…} は使っている端末の分だけ出る（FuwaLanguage。2026-10-14 てじゃ）。スマホは画面右上のボタン（FuwaMobileGunButton）か台から呼ぶ
    const string GunSignJa = "<size=130%><color=#FF6B5C>エアブラスター</color></size>\n{pc|手元に呼ぶ：Fキー}{vr|手元に呼ぶ：右スティック下}{mo|手元に呼ぶ：右上のボタン}\n台を{pc|クリック}{vr|トリガー}{mo|タップ}で台にもどる";
    const string GunSignEn = "<size=130%><color=#FF6B5C>Air Blaster</color></size>\n{pc|Call it: F key}{vr|Call it: hold right stick down}{mo|Call it: top-right button}\n{pc|Click}{vr|Trigger}{mo|Tap} the stand to send it back";
    // 入口の島のエアブラスターの看板と台の場所（PlayerSpot から見て x=右・z=前、m）。ようこそ看板を読んでから取りに行く順（2026-10-12 てじゃ）
    public static readonly Vector3 GunSignLocal = new Vector3(-1.4f, 0f, 7.1f);   // てじゃ「エアブラスターもうちょい奥」4.6→5.8→7.1（ようこそを正面4.2mにしたら近すぎた）
    public static readonly Vector3 GunStandLocal = new Vector3(-0.35f, 0f, 6.75f);

    // 台と目印を GunStandLocal へ（高さはそのまま）
    public static void PlaceGunStand(Transform ent)
    {
        var spot = ent.Find("PlayerSpot"); var stand = ent.Find("GunStand_Tutorial"); var marker = ent.Find("GunStand_Tutorial_Marker");
        Vector3 p = spot.TransformPoint(GunStandLocal); p.y = stand.position.y;
        Vector3 delta = p - stand.position;
        Undo.RecordObject(stand, "gun stand"); stand.position = p;
        if (marker != null) { Undo.RecordObject(marker, "gun stand"); marker.position += delta; }
        MakeStandGrass(ent, stand);
    }

    // 台の下だけ、道の上にちょっと芝生（2026-10-12 てじゃ）。入口の島と同じ芝の材質で、ふちが少し波打った薄いまる。
    // ふちは道の面にぴったり接して、そこから丸く盛り上がる（道の面と同じ高さで重ねない＝Zファイトしない）。台は芝に少しうまる
    const float StandGrassR = 0.85f, StandGrassH = 0.035f;
    static void MakeStandGrass(Transform ent, Transform stand)
    {
        var old = ent.Find("GunStandGrass"); if (old != null) Object.DestroyImmediate(old.gameObject);
        Physics.SyncTransforms();
        float gy = stand.position.y - 0.4f;
        foreach (var h in Physics.RaycastAll(stand.position + Vector3.up * 2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.name == "TutorialPath") gy = h.point.y;
        var go = new GameObject("GunStandGrass"); go.transform.SetParent(ent, false);
        go.transform.position = new Vector3(stand.position.x, gy, stand.position.z); go.transform.rotation = Quaternion.identity;
        var groundT = ent.Find("Ground"); go.layer = groundT.gameObject.layer;
        // 輪郭：半径をゆるく波打たせる。ふち（高さ0）→ 少し内側 → 天面、の輪で丸いふち
        int n = 64; var V = new List<Vector3>(); var T = new List<int>();
        float[] ringR = { 1f, 0.975f, 0.93f, 0.85f }, ringY = { 0f, 0.65f, 0.92f, 1f };
        for (int k = 0; k < ringR.Length; k++)
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                float r = StandGrassR * (1f + 0.07f * Mathf.Sin(5f * a + 0.8f) + 0.04f * Mathf.Sin(3f * a + 2.1f)) * ringR[k];
                V.Add(new Vector3(Mathf.Cos(a) * r, StandGrassH * ringY[k], Mathf.Sin(a) * r));
            }
        for (int k = 0; k < ringR.Length - 1; k++)
            for (int i = 0; i < n; i++)
            {
                int a0 = k * n + i, a1 = k * n + (i + 1) % n, b0 = a0 + n, b1 = a1 + n;
                T.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
        int c = V.Count; V.Add(new Vector3(0f, StandGrassH, 0f)); int last = (ringR.Length - 1) * n;
        for (int i = 0; i < n; i++) T.AddRange(new[] { last + i, c, last + (i + 1) % n });
        var tmp = new Mesh(); tmp.SetVertices(V); tmp.SetTriangles(T, 0); tmp.RecalculateNormals();
        if (tmp.normals[c].y < 0) { for (int i = 0; i < T.Count; i += 3) { int x = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = x; } }
        Object.DestroyImmediate(tmp);
        const string path = "Assets/FuwaCourse/Generated/Tutorial_GunStandGrass.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null) { mesh = new Mesh { name = "Tutorial_GunStandGrass" }; AssetDatabase.CreateAsset(mesh, path); }
        mesh.Clear(); mesh.SetVertices(V); mesh.SetTriangles(T, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = groundT.GetComponent<Renderer>().sharedMaterial;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        // 芝のふちに小さい草を3つ（台のまわりがさみしくないように）
        var tuft = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FuwaCourse/Prefabs/Deco/Deco_GrassSmall.prefab");
        if (tuft != null)
        {
            float[] ang = { 35f, 160f, 270f };
            for (int i = 0; i < ang.Length; i++)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(tuft, go.transform);
                float a = ang[i] * Mathf.Deg2Rad; float r = StandGrassR * 0.72f;
                g.transform.localPosition = new Vector3(Mathf.Cos(a) * r, StandGrassH * 0.9f, Mathf.Sin(a) * r);
                g.transform.localRotation = Quaternion.Euler(0f, ang[i] * 1.7f, 0f);
                g.transform.localScale = Vector3.one * (1.3f + 0.2f * i);
                GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);
            }
        }
        AssetDatabase.SaveAssets();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(ent.gameObject.scene);
    }

    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/入口のエアブラスターの看板を作り直す")]
    public static void GunSignMenu() { Debug.Log(MakeGunSign()); }
    public static string MakeGunSign()
    {
        var course = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == Course).transform;
        var ent = course.Find(RootName + "/Entrance");
        var old = ent.Find("GunSign"); if (old != null) { var l0 = Object.FindObjectsOfType<FuwaLanguage>(true).First(); RemoveLang(l0, old.GetComponentInChildren<TMPro.TextMeshPro>(true)); Object.DestroyImmediate(old.gameObject); }
        var stand = ent.Find("GunStand_Tutorial"); var spot = ent.Find("PlayerSpot"); var ground = ent.Find("Ground").GetComponent<Renderer>().bounds;
        Vector3 dir = stand.position - spot.position; dir.y = 0; dir.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
        // 2026-10-12 てじゃ「ようこそ→エアブラスターの順に、台の位置も変えて」：ようこその看板と場所を入れ替え。道に入ったとこの左、スポーンの方を向く
        // （前の、てじゃが手で合わせた場所＝右へ1.793m・前へ2.641m・右へ50°は、ようこその看板が使う）
        Vector3 pos = spot.TransformPoint(GunSignLocal);
        var signSrc = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "BestTimes" && t.parent != null && t.parent.name == "FuwaLobby");
        var lang = Object.FindObjectsOfType<FuwaLanguage>(true).First();
        Vector3 face = pos - spot.position; face.y = 0;
        MakeSign(ent, pos, face.normalized, GunSignJa, GunSignEn, signSrc, lang, "GunSign");
        var sign = ent.Find("GunSign");
        RaycastHit gh;   // 足元の高さ（島か道）
        float gy = Physics.Raycast(new Vector3(sign.position.x, ground.max.y + 3f, sign.position.z), Vector3.down, out gh, 6f) ? gh.point.y : ground.max.y;
        sign.position = new Vector3(sign.position.x, gy - 0.02f, sign.position.z);
        sign.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);   // 文字の面（-z）がスポーンの方
        return "gun sign at " + sign.position.ToString("F2") + " dist from island center " + Vector2.Distance(new Vector2(sign.position.x, sign.position.z), new Vector2(ground.center.x, ground.center.z)).ToString("F2") + " / r " + ground.extents.x.ToString("F2");
    }

    // 風の区画の風だけ作り直す：見本島の手前のはし〜区画の終わり（2026-10-09 てじゃ「風は見本島くらいから」）
    // ---------- 本番の道のまもの：背中側（道のふち側）の斜め左右にイバラ ----------
    // まものは道の中心から右へ0.7m、道の中心を向いて立つ。その背中側の斜め前後に1つずつ。
    // コース4のイバラ（SpikePatch4）を、形がゆがまないよう全体を同じ倍率で縮めて置く（横だけつぶすと中のイバラの回転で斜めにゆがむ）。
    // 2つの判定は道に沿って1m以上あけて重ねない。まもの（半径0.45＋うろうろ0.2）にも届かない
    const float BrambleScale = 0.7f;     // 判定 1.5×2.0m → 1.05×1.4m（0.55だと小さい草みたいで目立たなかった）
    const float BrambleAlong = 1.25f;    // まものから道に沿って前後へ
    const float BrambleOut = 1.0f;       // まものから道のふち側へ（中心から1.7m、ふち2.5mまでに収まる）
    static void PlaceMonsterBrambles(Transform fin, Transform mon)
    {
        foreach (var old in fin.Cast<Transform>().Where(t => t.name.StartsWith("Bramble")).ToList()) Object.DestroyImmediate(old.gameObject);
        var spSrc = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "SpikePatch4" && t.parent != null && t.parent.name == "Spikes");
        float GroundBelow(Vector3 p) { return Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var h, 5f, 1 << 11, QueryTriggerInteraction.Ignore) ? h.point.y : p.y; }
        Physics.SyncTransforms();
        float spUp = spSrc.position.y - GroundBelow(spSrc.position);
        Vector3 back = -mon.forward; back.y = 0f; back.Normalize();          // 道のふち側
        Vector3 along = new Vector3(-back.z, 0f, back.x);                    // 道に沿う向き
        for (int k = 0; k < 2; k++)
        {
            var sp = Object.Instantiate(spSrc.gameObject, fin, true); sp.name = "Bramble" + k; sp.SetActive(true);
            Vector3 p = mon.position + back * BrambleOut + along * (k == 0 ? -BrambleAlong : BrambleAlong);
            p.y = GroundBelow(p) + spUp * BrambleScale;
            // 判定の長い辺（z）を道に沿わせる
            sp.transform.SetPositionAndRotation(p, Quaternion.LookRotation(along));
            sp.transform.localScale = Vector3.one * BrambleScale;
        }
    }

    // ---------- 練習場の「まものに注意」の区画：道の左ふち（見本島と反対）、まものの少し先の斜め前にイバラ2つ ----------
    // （2026-10-13 てじゃ「まものの説明のあとのとこ、イバラを設置」案A。看板の「トゲに当てて倒そう」をここで練習 → 本番でもう一回）
    // 大きさ・判定は本番のまもののイバラと同じ（BrambleScale）。判定の長い辺を道に沿わせ、2つは道に沿って1m以上あける。
    // まもの（半径0.45＋うろうろ0.4）にも、左ふち（中心から HalfW+BayLeftExtra）にもはみ出さない
    const float PracticeBrambleLeft = 1.8f;                                   // 道の中心から左へ（判定の幅0.53 → 2.33m まで。ふちは2.55m）
    static readonly float[] PracticeBrambleAlong = { -0.6f, 1.9f };            // まものから道の先の方へ
    const float PracticeMonsterRevive = 3f;                                   // 倒れて（トゲ・落下）から復活するまでの秒数（てじゃ「クールタイムほしい」）
    static void PlacePracticeBrambles(Transform bayRoot, Transform mon, Vector3 pathF)
    {
        foreach (var old in bayRoot.Cast<Transform>().Where(t => t.name.StartsWith("Bramble")).ToList()) Object.DestroyImmediate(old.gameObject);
        var spSrc = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "SpikePatch4" && t.parent != null && t.parent.name == "Spikes");
        float GroundBelow(Vector3 p) { return Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var h, 5f, 1 << 11, QueryTriggerInteraction.Ignore) ? h.point.y : p.y; }
        Physics.SyncTransforms();
        float spUp = spSrc.position.y - GroundBelow(spSrc.position);
        Vector3 along = pathF; along.y = 0f; along.Normalize();
        Vector3 left = new Vector3(-along.z, 0f, along.x);
        Vector3 home = mon.position;   // まものの家（道のまん中）
        for (int k = 0; k < PracticeBrambleAlong.Length; k++)
        {
            var sp = Object.Instantiate(spSrc.gameObject, bayRoot, true); sp.name = "Bramble" + k; sp.SetActive(true);
            Vector3 p = home + left * PracticeBrambleLeft + along * PracticeBrambleAlong[k];
            p.y = GroundBelow(p) + spUp * BrambleScale;
            sp.transform.SetPositionAndRotation(p, Quaternion.LookRotation(along));
            sp.transform.localScale = Vector3.one * BrambleScale;
        }
        var fe = mon.GetComponent<FuwaEnemy>();
        SetUF(fe, "autoReviveDelay", PracticeMonsterRevive);
        Sync(fe);
    }

    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/練習場のまもののイバラだけ置き直す")]
    public static void MenuPracticeBrambles()
    {
        var bay = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "Bay_Monster" && t.parent != null && t.parent.name == RootName);
        var mon = bay.Find("PracticeMonster");
        PlacePracticeBrambles(bay, mon, -mon.forward);   // まものは道の手前（来る人の方）を向いて置いてある
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(bay.gameObject.scene);
        Debug.Log("practice brambles placed");
    }

    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/まもののイバラだけ置き直す")]
    public static void MenuBrambles()
    {
        var fin = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "FinalRun" && t.parent != null && t.parent.name == RootName);
        PlaceMonsterBrambles(fin, fin.Find("Monster"));
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(fin.gameObject.scene);
        Debug.Log("brambles placed");
    }

    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/風の区画の風だけ作り直す")]
    public static void WindOnlyMenu() { Debug.Log(RebuildWindOnly()); }
    public static string RebuildWindOnly()
    {
        _pathOnly = true;
        try { RunCore(); } finally { _pathOnly = false; }
        var course = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == Course).transform;
        var bay = course.Find(RootName + "/Bay_Wind");
        var oldZone = bay.Find("WindZone").GetComponent<FuwaWindArea>();
        float strength = oldZone.strength; Vector3 windDir = oldZone.transform.rotation * oldZone.localDirection;
        // 区画のまん中（今のためし撃ちの範囲ではなく、見本島の中心に一番近い道の上の距離）
        var ic = bay.Find("Island/Ground").GetComponent<Renderer>().bounds.center;
        float best = 1e9f, dIsl = 0f;
        for (int i = 0; i < _pathOnlyPts.Count; i += 4) { float e = (new Vector2(ic.x, ic.z) - _pathOnlyPts[i]).sqrMagnitude; if (e < best) { best = e; dIsl = _pathOnlyDist[i]; } }
        float r = bay.Find("Island/Ground").GetComponent<Renderer>().bounds.extents.x;
        float s0 = dIsl - r, s1 = dIsl + BaySpan * 0.5f - 0.2f;
        // 先は次の区画のさかいめの膜まで（2026-10-09 てじゃ「風の範囲、見えない壁くらいまで」）
        var nextBar = course.Find(RootName + "/Bay_Monster/BayBarrier");
        if (nextBar != null)
        {
            float bb = 1e9f;
            for (int i = 0; i < _pathOnlyPts.Count; i += 2) { float e = (new Vector2(nextBar.position.x, nextBar.position.z) - _pathOnlyPts[i]).sqrMagnitude; if (e < bb) { bb = e; s1 = _pathOnlyDist[i] - 1.5f; } }   // 膜の少し手前まで
        }
        foreach (var n in new[] { "WindZone", "WindHighlight", "WindParticles" }) { var t = bay.Find(n); if (t != null) Object.DestroyImmediate(t.gameObject); }
        var log = new List<string>();
        // 右はお手本の島の向こうのふちまで（島の中心は道の中心から HalfW+1.35 の横）
        float rightExtra = Mathf.Max(0f, (HalfW + 1.6f - 0.25f) + r + 0.3f - (HalfW + 1f));
        MakeWindZone(bay, _pathOnlyPts, _pathOnlyDist, (s0 + s1) * 0.5f, windDir, course, log, s1 - s0, HalfW, strength, "Tutorial_WindHighlight", BayLeftExtra, rightExtra);
        // お手本の吹き方も同じ強さに（FuwaDemoStand は自分で風の加速度をかける）
        foreach (var ds in bay.GetComponentsInChildren<FuwaDemoStand>(true)) if (ds.windAccel != Vector3.zero) { ds.windAccel = windDir.normalized * strength; UdonSharpEditorUtility.CopyProxyToUdon(ds); }
        // 見た目の速さを風の強さに合わせる（コピー元はコース1の強い横風なので速すぎる。強さ1.4で粒6m/s・葉3.5m/s・地面の矢印1〜3.2m/s）
        var wa = bay.Find("WindZone").GetComponent<FuwaWindArea>();
        float ks = strength / 1.4f;
        wa.highlightSpeedMin = 1.0f * ks; wa.highlightSpeedMax = 3.2f * ks; UdonSharpEditorUtility.CopyProxyToUdon(wa);
        void Speed(ParticleSystem ps, float sp)
        {
            var v = ps.velocityOverLifetime; var z = v.z; float k = z.constantMax / sp; z.constantMax = sp; v.z = z;
            var m = ps.main; var l = m.startLifetime; l.constantMin *= k; l.constantMax *= k; m.startLifetime = l; m.maxParticles = Mathf.CeilToInt(m.maxParticles * 1.2f);
            var em = ps.emission; em.rateOverTimeMultiplier /= k;
        }
        var wp = bay.Find("WindParticles");
        if (wp != null) { Speed(wp.GetComponent<ParticleSystem>(), 6f * ks); var lv = wp.Find("WindLeaves"); if (lv != null) Speed(lv.GetComponent<ParticleSystem>(), 3.5f * ks); }
        // 吹き流しを新しい風につなぎ直す
        var sock = bay.Find("Windsock"); if (sock != null) { var d = sock.GetComponent<FuwaWindDeco>(); d.wind = wa; UdonSharpEditorUtility.CopyProxyToUdon(d); }
        AssetDatabase.SaveAssets();
        return "wind rebuilt " + (s1 - s0).ToString("F1") + "m from island start";
    }

    // 横風の区画の左（風下・空の側）のふちに、背の高い木の柵（2026-10-12 てじゃ「落ちちゃダメだと思っちゃうひとがいる」）。
    // ・柵：ほかの島の柵と同じ作りで、横木7段・高さ2.3m（低い柵だとふわふわが越える。網目の光る壁も付けたが「違和感」で柵を5段に、さらに「もう2段ふやそ」で7段）。人はこの柵で止まる
    // ・ふわふわは柵に当たるとぽよんと跳ね返る（割れない。「横は破裂なしで」）。柵より高く上がったら越えて落ちてもよい（てじゃ「柵超えで落ちるのはありでも」）
    // ・風の範囲の手前のはしから次の区画の膜まで。まとめて「SideWall」の下に置き、ReadMarks で区画の看板と一緒に生やす
    [MenuItem("FuwaCourse/済み（押す前に相談）/れんしゅう/横風の区画の横の柵を作り直す")]
    public static void WindSideWallMenu() { Debug.Log(RebuildWindSideWall()); }
    public static string RebuildWindSideWall()
    {
        _pathOnly = true;
        try { RunCore(); } finally { _pathOnly = false; }
        var course = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == Course).transform;
        var root = course.Find(RootName);
        var bay = root.Find("Bay_Wind");
        var old = bay.Find("SideWall"); if (old != null) Object.DestroyImmediate(old.gameObject);
        float DistOf(Vector3 p)
        {
            float best = 1e9f, d = 0f;
            for (int i = 0; i < _pathOnlyPts.Count; i++) { float e = (new Vector2(p.x, p.z) - _pathOnlyPts[i]).sqrMagnitude; if (e < best) { best = e; d = _pathOnlyDist[i]; } }
            return d;
        }
        // 風の範囲（WindZone の箱）の手前のはしから、次の区画の膜まで（2026-10-12 てじゃ「風エリアから次の光の壁まで」）
        var wz = bay.Find("WindZone"); float s0 = 1e9f;
        for (int k = 0; k < 4; k++) s0 = Mathf.Min(s0, DistOf(wz.TransformPoint(new Vector3((k & 1) - 0.5f, 0f, (k >> 1) - 0.5f))));
        float s1 = DistOf(root.Find("Bay_Monster/BayBarrier").position);
        int segs = Mathf.Max(1, Mathf.RoundToInt((s1 - s0) / 1.0f));
        // 柵の柱の位置（道の左はしから少し内側）
        var fenceP = new List<Vector3>();
        for (int i = 0; i <= segs; i++)
        {
            float s = Mathf.Lerp(s0, s1, i / (float)segs);
            At(_pathOnlyPts, _pathOnlyDist, s, out var c, out var f);
            var right = new Vector3(f.z, 0f, -f.x);
            float wl = WidthL(s);
            fenceP.Add(c - right * (wl - 0.12f) - Vector3.up * 0.02f);
        }
        var group = new GameObject("SideWall").transform; group.SetParent(bay, false);
        group.position = fenceP[segs / 2];   // 生える時のまん中
        group.rotation = Quaternion.identity;   // 中の頂点はワールドの向きで入れる（区画の親は回っているので、親の向きのままだと斜めにずれた）
        Vector3 o = group.position;

        // ---- 木の柵（島の柵と同じ作りで、背を高く・横木7段）----
        const float postW = 0.12f, postH = 2.32f, railW = 0.06f, railH = 0.07f;
        float[] railY = { 0.22f, 0.55f, 0.88f, 1.21f, 1.54f, 1.87f, 2.20f };
        var postMesh = FuwaBevelTools.RoundCube(new Vector3(postW, postH, postW), 0.03f, 2);
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var parts = new List<CombineInstance>(); var colParts = new List<CombineInstance>();
        for (int i = 0; i <= segs; i++)
        {
            Vector3 p = fenceP[i] - o;
            parts.Add(new CombineInstance { mesh = postMesh, transform = Matrix4x4.TRS(p + Vector3.up * (postH * 0.5f), Quaternion.identity, new Vector3(postW, postH, postW)) });   // RoundCube は単位の箱（角の丸みだけ実寸）
            if (i == segs) break;
            Vector3 q = fenceP[i + 1] - o; Vector3 mid = (p + q) * 0.5f; Vector3 d = q - p; float len = d.magnitude;
            Quaternion rr = Quaternion.LookRotation(d / len, Vector3.up);
            var railMesh = FuwaBevelTools.RoundCube(new Vector3(railW, railH, len + 0.04f), 0.02f, 2);
            foreach (float ry in railY) parts.Add(new CombineInstance { mesh = railMesh, transform = Matrix4x4.TRS(mid + Vector3.up * ry, rr, new Vector3(railW, railH, len + 0.04f)) });
            colParts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(mid + Vector3.up * (postH * 0.5f), rr, new Vector3(0.12f, postH, len)) });
        }
        Mesh Save(Mesh m, string path)
        {
            var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (ex == null) { AssetDatabase.CreateAsset(m, path); return m; }
            FuwaBevelTools.CopyInto(ex, m); ex.UploadMeshData(false); EditorUtility.SetDirty(ex); return ex;
        }
        var vis = new Mesh { name = "Tutorial_WindSideFence" }; vis.CombineMeshes(parts.ToArray(), true, true); vis.RecalculateBounds();
        var col = new Mesh { name = "Tutorial_WindSideFenceCollider" }; col.CombineMeshes(colParts.ToArray(), true, true);
        vis = Save(vis, MeshDir + "/Tutorial_WindSideFence.asset");
        col = Save(col, MeshDir + "/Tutorial_WindSideFenceCollider.asset");
        var fence = new GameObject("Fence"); fence.transform.SetParent(group, false);
        fence.AddComponent<MeshFilter>().sharedMesh = vis;
        fence.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/FuwaCourse/Materials/Course_Wood.mat");
        var fc = new GameObject("FenceCollider"); fc.transform.SetParent(group, false);
        var fmc = fc.AddComponent<MeshCollider>(); fmc.sharedMesh = col;
        fmc.sharedMaterial = AssetDatabase.FindAssets("RockBounce t:PhysicMaterial").Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath<PhysicMaterial>(p)).FirstOrDefault();   // ふわふわがぽよんと跳ね返る
        // 生やす（大きさを変える）ので静的バッチにはしない
        foreach (var g in new[] { fence, fc }) GameObjectUtility.SetStaticEditorFlags(g, (StaticEditorFlags)~0 & ~StaticEditorFlags.BatchingStatic);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(bay.gameObject.scene);
        return "wind side fence " + (s1 - s0).ToString("F1") + "m, posts " + (segs + 1);
    }

    // 丸ごと作り直す。あとから足したメニューの分（区画の膜・風の範囲・入口のエアブラスターの看板・遠景の軽い形・軽い版）も続けてやる。
    // 2026-10-10：RunCore だけで作り直したら膜・エアブラスターの看板・遠景の軽い形が消えて、看板の位置も古いのに戻っていた（てじゃが気づいた）
    public static string Run()
    {
        var log = RunCore();
        log += "\n" + RebuildBarriers();
        log += "\n" + RebuildWindOnly();   // 風の範囲は次の区画の膜まで（膜のあとで）
        log += "\n" + RebuildWindSideWall();
        log += "\n" + MakeGunSign();
        log += "\ngun shadows " + FuwaGunShadowSetup.Run();   // 見本の銃の本物の影を切って、うそ影の箱を置く
        FuwaFarViewSetup.Run();
        log += "\nshow near " + WireDemoShowNear();   // 遠景の軽量化のあとで（見本の中の _Far を消す）
        FuwaCourseLite.Run();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return log;
    }

    // 見本（FuwaDemoStand）の中身は、止まっている間（プレイヤーが activeRange より遠い間）見た目ごと消す（2026-10-11 てじゃ）。
    // 消すのはレーンの子のうち見える物・音の出る物（銃・まもの・影・粒など）。島・看板・本物のまもの（PracticeMonster）はそのまま
    public static string WireDemoShowNear()
    {
        int n = 0;
        foreach (var ds in Object.FindObjectsOfType<FuwaDemoStand>(true))
        {
            var list = ds.transform.Cast<Transform>().Where(c => ds.ball == null || c != ds.ball)
                .Where(c => c.GetComponentsInChildren<Renderer>(true).Length > 0 || c.GetComponentsInChildren<AudioSource>(true).Length > 0).Select(c => c.gameObject).ToArray();
            ds.showNear = list;
            // 見本のふわふわにも本物と同じ尾（2026-10-11 てじゃ）
            if (ds.ball != null)
            {
                var realTrail = Object.FindObjectsOfType<FuwaBall>(true).First(b => b.name == "FuwaBall").GetComponent<TrailRenderer>();
                var tr = ds.ball.GetComponent<TrailRenderer>();
                if (tr == null) tr = ds.ball.gameObject.AddComponent<TrailRenderer>();
                if (realTrail != null) EditorUtility.CopySerialized(realTrail, tr);
                tr.emitting = true;
                ds.ballTrail = tr;
            }
            UdonSharpEditorUtility.CopyProxyToUdon(ds);
            // 遠く用の軽い形（遠景の軽量化で作った _Far）はいらない
            foreach (var far in ds.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("_Far")).ToList()) Object.DestroyImmediate(far.gameObject);
            foreach (var g in ds.GetComponentsInChildren<LODGroup>(true).ToList()) { var lods = g.GetLODs(); if (lods.Length == 2 && lods[1].renderers.All(r => r == null)) Object.DestroyImmediate(g); }
            n += list.Length;
        }
        return n.ToString();
    }

    static string RunCore()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var course = scene.GetRootGameObjects().First(g => g.name == Course).transform;
        // 道だけ作り直す時（_pathOnly）は、今あるものは消さずに、位置を決めるところまでで抜ける
        var old = course.Find(RootName);
        if (old != null && !_pathOnly) Object.DestroyImmediate(old.gameObject);
        var proto = course.Find("DemoProto");
        if (proto != null && !_pathOnly) Object.DestroyImmediate(proto.gameObject);
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/FuwaCourse/Meshes", "Tutorial");

        var root = _pathOnly ? old : new GameObject(RootName).transform;
        root.SetParent(course, false);
        var start = course.Find("Start");
        var startArea = start.Find("StartArea");
        var goal = course.Find("Goal");
        var cp = course.Find("Checkpoint1");
        var ball = Object.FindObjectsOfType<FuwaBall>(true).First(b => b.name == "FuwaBall");
        var blowerTmpl = Object.FindObjectsOfType<FuwaBlower>(true).First(b => b.transform.parent == null && b.name == "FuwaBlower");
        var lang = Object.FindObjectsOfType<FuwaLanguage>(true).First();
        var log = new List<string>();
        if (!_pathOnly) log.Add("lang purged " + PurgeLang(lang));

        // 元のれんしゅうの道・飾りはOFF（消さない：ほかのスクリプトの参照が切れないように）
        foreach (var n in new[] { "PathMesh", "Deco", "EdgeProps", "Bubbles" })
        {
            var t = course.Find(n); if (t != null && t.gameObject.activeSelf) { t.gameObject.SetActive(false); log.Add("off " + n); }
        }

        // ---------- 位置を決める ----------
        Vector3 F = Quaternion.Euler(0f, -TurnLeftDeg, 0f) * course.forward; F.y = 0; F.Normalize();
        int nb = Bays.Length;
        var bayS = new float[nb];
        for (int i = 0; i < nb; i++) bayS[i] = FirstWall + BaySpan * (i + 0.5f);
        float lastWall = FirstWall + BaySpan * nb;
        float sMush = lastWall + ToMushroom;
        // 最後の本番の道の目印（キノコの島の中心からの距離 u）
        float uCurve1 = FinStraight + FinCurveR * FinCurveDeg * Mathf.Deg2Rad;
        float uSlope0 = uCurve1 + 1f + FinFlatLen, uSlope1 = uSlope0 + FinSlopeLen;
        float uGroove0 = uSlope1 + 3f, uGroove1 = uGroove0 + FinGrooveW;
        // チェックポイントは横風の手前（2026-10-10 てじゃ。前は横風のあと）。まもの・ゴールの位置は前と同じ
        float uCp = uGroove1 + 3f;
        float uWind0 = uCp + 2.5f, uWind1 = uWind0 + FinWindLen;
        float uMon = uWind1 + 5.5f, uGoal = uMon + 9f;
        // 道はゴールの島の少し内側まで（島の地面の下にもぐらせて、ふちの弧が切れないように。まん中のリングまでは行かない）
        float uEnd = uGoal - 1.2f;
        float sCp = sMush + uCp, sGoal = sMush + uGoal, sEnd = sMush + uEnd;
        // 中心線：説明の小道（うねる）→ キノコの島から先は 直線＋右カーブ＋直線
        Vector3 pM = Lane(F, sMush), d0 = (Lane(F, sMush + 0.01f) - Lane(F, sMush - 0.01f)); d0.y = 0f; d0.Normalize();
        Vector3 r0 = new Vector3(d0.z, 0f, -d0.x);
        void Fin(float u, out Vector3 p, out Vector3 d)
        {
            if (u <= FinStraight) { p = pM + d0 * u; d = d0; return; }
            float a = Mathf.Min(u - FinStraight, uCurve1 - FinStraight) / FinCurveR;
            Vector3 cen = pM + d0 * FinStraight + r0 * FinCurveR;
            p = cen - r0 * FinCurveR * Mathf.Cos(a) + d0 * FinCurveR * Mathf.Sin(a);
            d = (d0 * Mathf.Cos(a) + r0 * Mathf.Sin(a)).normalized;
            if (u > uCurve1) p += d * (u - uCurve1);
        }
        var cl = new List<Vector2>();
        for (float s = 0f; s < sMush - 2f; s += 4f) { var p = Lane(F, s); cl.Add(new Vector2(p.x, p.z)); }
        int iMush = cl.Count; cl.Add(new Vector2(pM.x, pM.z));
        for (float u = 1f; u < uEnd - 0.3f; u += 1f) { Fin(u, out var p, out _); cl.Add(new Vector2(p.x, p.z)); }
        { Fin(uEnd, out var p, out _); cl.Add(new Vector2(p.x, p.z)); }
        Ctrl = cl.ToArray();
        var pts = Dense(out var dist);
        float len = dist[dist.Count - 1];
        float dMush = dist[iMush * 200];
        // s（入口からまっすぐ測った距離）→ 道の上の距離（説明の小道はうねりで少し長いぶんを比で合わせる。本番の道は u そのまま）
        float S(float s) { return s <= sMush ? s * dMush / sMush : dMush + (s - sMush) * (len - dMush) / uEnd; }
        float D(float u) { return S(sMush + u); }
        float U(float d) { return d <= dMush ? (d - dMush) : (d - dMush) * uEnd / (len - dMush); }
        // 道の形：広さ（島の柵の入口では元の幅）・登り坂・溝
        // 幅は島から島まで一定（説明の小道は HalfW＋左に BayLeftExtra、本番の道は FinHalfW）。切りかわりはキノコの島のまん中（地面の下）。
        // 島の手前で細くしていたのをやめて、島に入るところは下の弧でつなぐ（2026-10-09 てじゃ「弧を描く感じに」「柵はそのままで」）
        PathHalfW = d => d <= dMush ? HalfW : FinHalfW;
        PathExtraL = d => d <= dMush ? BayLeftExtra : 0f;
        // 登り坂。ゴールの島の手前で4cmだけ下げて、島の地面（道より2cm低い）の下にもぐらせる
        PathTop = d => Top + FinRise * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(uSlope0, uSlope1, U(d))) - 0.04f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(uGoal - 3.6f, uGoal - 3.1f, U(d)));
        // 島に入るところの弧：道のふち（直線）と島のふち（円）の両方に接する半径 FilletR の円の弧。島の中は弧の終わりの幅のまま（地面の下）
        {
            var isl = new List<(float sc, float lc, float r, int o)>();
            float Rad(Collider col, Vector3 c)
            {
                if (col == null) return 3f;
                float sum = 0f; int n = 0;
                for (int a = 0; a < 24; a++)
                {
                    var dir = Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward;
                    for (float r = 1.5f; r < 6f; r += 0.02f)
                        if (!col.Raycast(new Ray(new Vector3(c.x, col.bounds.max.y + 1f, c.z) + dir * r, Vector3.down), out _, 5f)) { sum += r; n++; break; }
                }
                return n > 0 ? sum / n : 3f;
            }
            void Add(Vector3 c, Collider col, params int[] outs)
            {
                var c2 = new Vector2(c.x, c.z); int bi = 0; float bd = 1e9f;
                for (int i = 0; i < pts.Count; i++) { float e = (pts[i] - c2).sqrMagnitude; if (e < bd) { bd = e; bi = i; } }
                int j = Mathf.Clamp(bi, 1, pts.Count - 1);
                var f2 = (pts[j] - pts[j - 1]).normalized; var r2 = new Vector2(f2.y, -f2.x); var off = c2 - pts[bi];
                float r = Rad(col, c);
                foreach (int o in outs) isl.Add((dist[bi] + Vector2.Dot(off, f2), Vector2.Dot(off, r2), r, o));
            }
            var entG = root != null ? root.Find("Entrance/Ground") : null;
            Add(entG != null ? entG.position : Origin, entG != null ? entG.GetComponent<Collider>() : null, 1);
            var mg = startArea.Find("Ground"); Add(mg.position, mg.GetComponent<Collider>(), -1, 1);
            var gg = goal.Find("GoalGround"); if (gg != null) Add(gg.position, gg.GetComponent<Collider>(), -1);
            float Fillet(float s, int side)
            {
                float best = 0f;
                foreach (var (sc, lc, r, o) in isl)
                {
                    float t = o * (s - sc); if (t < 0f) continue;
                    float sOut = sc + o * (r + FilletR);   // 弧より外の、ふつうの幅を測る所
                    float w = side > 0 ? PathHalfW(sOut) : PathHalfW(sOut) + PathExtraL(sOut);
                    float L = side * (w + FilletR) - lc, Rr = r + FilletR;
                    if (Mathf.Abs(L) >= Rr) continue;
                    float a = Mathf.Sqrt(Rr * Rr - L * L);   // 弧の中心の、島の中心からの道ぞいの距離
                    if (t >= a) continue;
                    float tt = Mathf.Max(t, a * r / Rr);     // 島のふちに接する所より内側は、そこの幅のまま
                    best = Mathf.Max(best, FilletR - Mathf.Sqrt(Mathf.Max(0f, FilletR * FilletR - (a - tt) * (a - tt))));
                }
                return best;
            }
            PathFilletR = d => Fillet(d, 1); PathFilletL = d => Fillet(d, -1);
        }
        GrooveD0 = D(uGroove0); GrooveD1 = D(uGroove1);

        // ---------- 本番の道の障害物（2026-11-05 てじゃ「カーブ後〜溝の手前に障害物」案A） ----------
        // 道の中に小物を左右互い違いに置いて、ジグザグに避けさせる。ふちの小物と同じ物（ふわふわはぽよんとはじく、アウトにならない）
        bool InObstacleRange(float u) { return u > uCurve1 + ObstFrom - Cp0Ahead + 3f - 1.8f && u <uCurve1 + ObstFrom + ObstStep * (ObstCount - 1) + 1.5f; }
        string PlaceObstacles(Transform fin, Transform deco)
        {
            var oldO = fin.Find("Obstacles"); if (oldO != null) Object.DestroyImmediate(oldO.gameObject);
            var grp = new GameObject("Obstacles").transform; grp.SetParent(fin, false);
            var props = PracticeProps();
            var candy = course.Find("EdgeProps/Visual").GetComponent<MeshRenderer>().sharedMaterials;
            int removed = 0;
            if (deco != null)   // 障害物だけ作り直す時：範囲内のふちの小物を消す（ふつうの作り直しでは最初から置かない）
                foreach (Transform t in deco.Cast<Transform>().ToList())
                {
                    if (!t.name.StartsWith("Prop")) continue;
                    var c2 = new Vector2(t.position.x, t.position.z); int bi = 0; float bd = 1e9f;
                    for (int i = 0; i < pts.Count; i++) { float e = (pts[i] - c2).sqrMagnitude; if (e < bd) { bd = e; bi = i; } }
                    if (InObstacleRange(U(dist[bi]))) { Object.DestroyImmediate(t.gameObject); removed++; }
                }
            // 障害物の手前（カーブの終わり）にもうひとつチェックポイント（2026-11-05 てじゃ）。Checkpoint1（溝のあと）を複製して Checkpoint0 に
            {
                var cp0 = course.Find("Checkpoint0");
                if (cp0 == null)
                {
                    cp0 = Object.Instantiate(cp.gameObject, course, false).transform; cp0.name = "Checkpoint0";
                    cp0.SetSiblingIndex(cp.GetSiblingIndex());
                    var trig = cp0.Find("Trigger").GetComponent<FuwaCheckpoint>();
                    // 複製の参照は複製の中を指しているか確かめて、球の一覧（アウトの時の光の戻し・ゴール後の戻り先）に足す
                    var bso = new SerializedObject(ball); var cps = bso.FindProperty("checkpoints");
                    cps.arraySize++; cps.GetArrayElementAtIndex(cps.arraySize - 1).objectReferenceValue = trig;
                    bso.ApplyModifiedPropertiesWithoutUndo(); Sync(ball);
                }
                float uCp0 = uCurve1 + ObstFrom - Cp0Ahead;
                At(pts, dist, D(uCp0), out var c0, out var f0);
                cp0.position = c0; cp0.rotation = Quaternion.LookRotation(f0);
                // 光るキノコの丸太は判定の3m先の道のふちの外。カーブの途中に置くので、まっすぐ3m先でなく道にそって3m先から測る
                foreach (Transform cl0 in cp0.Find("GlowMushrooms"))
                {
                    float side = Mathf.Sign(cl0.localPosition.x), ua = uCp0 + 3f;
                    At(pts, dist, D(ua), out var ca, out var fa);
                    var ra = new Vector3(fa.z, 0f, -fa.x);
                    var y = cl0.position.y - cp0.position.y;
                    cl0.position = ca + ra * side * (PathHalfW(D(ua)) + MushOut) + Vector3.up * y;
                    cl0.rotation = Quaternion.LookRotation(fa) * Quaternion.Euler(0f, -side * 69.9f, 0f);
                }
                var t0 = cp0.Find("Trigger").GetComponent<FuwaCheckpoint>();
                bool own = t0.respawnPoint != null && t0.respawnPoint.IsChildOf(cp0) && t0.glowRenderers.All(r => r == null || r.transform.IsChildOf(cp0)) && t0.glowEffects.All(e => e == null || e.transform.IsChildOf(cp0));
                if (!own) return "Checkpoint0 refs point outside!";
                // 前半（Checkpoint0）はプレイヤー基準、後半（Checkpoint1）はふわふわ基準（2026-11-09 てじゃ。複製元の byPlayer がそのまま残っていた）
                //  → 2026-11-11 てじゃ「後半はふわふわが通ったら判定にしてほしい」：Checkpoint0（後半の最初）もふわふわ基準に
                var t1 = cp.Find("Trigger").GetComponent<FuwaCheckpoint>();
                foreach (var (fc, bp) in new[] { (t0, false), (t1, false) })
                    if (fc.byPlayer != bp) { var cso = new SerializedObject(fc); cso.FindProperty("byPlayer").boolValue = bp; cso.ApplyModifiedPropertiesWithoutUndo(); Sync(fc); }
                // ふわふわ基準にしたので、道の横（空の上）を通ったふわふわも拾えるように判定を道の幅より広く（道は ±2.7m）
                { var tr0 = t0.transform; tr0.localScale = new Vector3(9f, tr0.localScale.y, tr0.localScale.z); }
            }
            Physics.SyncTransforms();
            var parts = new List<string>();
            for (int k = 0; k < ObstCount; k++)
            {
                float u = uCurve1 + ObstFrom + ObstStep * k;
                int side = (k % 2 == 0) ? 1 : -1;   // カーブの内側（右）から
                At(pts, dist, D(u), out var c, out var f);
                var r = new Vector3(f.z, 0f, -f.x);
                var pm = props[ObstProps[k % ObstProps.Length] % props.Count];
                var p = c + r * side * ObstOffset;
                float y = Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var h, 5f, 1 << 11, QueryTriggerInteraction.Ignore) ? h.point.y : p.y;
                MakeFinalProp(grp, "Obstacle" + k, pm, candy, new Vector3(p.x, y - 0.01f, p.z), 37f * k);
                parts.Add($"u{u:0.0}/{(side > 0 ? "R" : "L")}/r{Mathf.Max(pm.bounds.extents.x, pm.bounds.extents.z):0.00}");
            }
            return string.Join(" ", parts) + (deco != null ? $" (edge props removed {removed})" : "");
        }
        if (_obstOnly) { var fr = root.Find("FinalRun"); return PlaceObstacles(fr, root.Find("FinalDeco")); }

        if (_pathOnly) { _pathOnlyPts = pts; _pathOnlyDist = dist; return "layout"; }   // 道だけ作り直す時はここまで

        // ---------- 道（入口の島〜ゴールの島まで一本） ----------
        var pathGo = new GameObject("TutorialPath");
        pathGo.transform.SetParent(root, false);
        Mesh SaveMesh(Mesh m, string path)
        {
            var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (ex == null) { AssetDatabase.CreateAsset(m, path); return m; }
            FuwaBevelTools.CopyInto(ex, m); ex.UploadMeshData(false); EditorUtility.SetDirty(ex); return ex;
        }
        // 見た目は角を丸めた道（ほかのコースとそろえる）、当たり判定は角ありの箱
        var mesh = SaveMesh(BevelPathMesh(pts, dist, pathGo.transform.worldToLocalMatrix), MeshDir + "/Course0_TutorialPath_Bevel.asset");
        var colMesh = SaveMesh(PathMesh(pts, dist, pathGo.transform.worldToLocalMatrix), MeshDir + "/Course0_TutorialPath.asset");
        pathGo.AddComponent<MeshFilter>().sharedMesh = mesh;
        pathGo.AddComponent<MeshRenderer>().sharedMaterials = new[] { Mat("Course0_PathA"), Mat("Course0_PathB") };
        pathGo.AddComponent<MeshCollider>().sharedMesh = colMesh;
        pathGo.layer = 11;
        log.Add($"path {len:0.0}m");

        // ---------- 島（スタートの島の地面と下の岩をコピー） ----------
        var groundSrc = startArea.Find("Ground"); var underSrc = startArea.Find("IslandUnder");
        var smallGround = startArea.Find("WarpGround"); var smallUnder = startArea.Find("IslandUnder_Warp");
        IslandTop = smallGround.GetComponent<Renderer>().bounds.max.y;
        Transform Island(string name, Vector3 center, bool big)
        {
            var t = new GameObject(name).transform; t.SetParent(root, false); t.position = new Vector3(center.x, 0f, center.z);
            var srcG = big ? groundSrc : smallGround; var srcU = big ? underSrc : smallUnder;
            var g = Dup(srcG, t, "Ground"); g.SetActive(true);
            g.transform.position = new Vector3(center.x, srcG.position.y, center.z);
            var u = Dup(srcU, t, "IslandUnder"); u.SetActive(true);
            u.transform.position = new Vector3(center.x, srcU.position.y, center.z);
            return t;
        }

        // ---------- キノコの島（元のスタートの島）を、小道の終わりへ動かす ----------
        At(pts, dist, S(sMush), out var mc, out var mf);
        start.position = new Vector3(mc.x, start.position.y, mc.z);
        start.rotation = Quaternion.LookRotation(mf);
        // 後ろのワープの小島と橋はもう使わない（入口の島にロビーへのワープがある）
        foreach (var n in new[] { "WarpGround", "IslandUnder_Warp", "Bridge", "BridgeWood" }) { var t = startArea.Find(n); if (t != null) t.gameObject.SetActive(false); }
        foreach (Transform t in start) if (t.name.StartsWith("WarpToLobby")) t.gameObject.SetActive(false);
        Transform warpLabel = null;
        foreach (Transform t in start) { var tm0 = t.GetComponent<TMPro.TextMeshPro>(); if (t.name == "Label" && tm0 != null && tm0.text.Contains("ロビー")) warpLabel = t; }
        log.Add(OpenStartFence(startArea));

        // ---------- チェックポイントとゴールを、れんしゅうコースの道の上へ ----------
        At(pts, dist, S(sCp), out var cc, out var cf);
        cp.position = cc; cp.rotation = Quaternion.LookRotation(cf);   // cc の高さ＝道の上面（坂の上）
        // チェックポイントの光るキノコ（道の両わきの丸太）を、広い道のふちの外へ
        foreach (Transform cl0 in cp.Find("GlowMushrooms"))
        {
            var lp = cl0.localPosition; lp.x = Mathf.Sign(lp.x) * (PathHalfW(S(sCp)) + MushOut); cl0.localPosition = lp;
        }
        Fin(uGoal, out var gc, out var gf);
        // ゴールの島の地面の上面（＝ゴールの位置の高さ）は、登ったあとの道の上面より2cm低い（元と同じ関係）。
        // 道はゴールの島の下へ4cm沈む（PathTop の -0.04）ので、沈んだ高さではなく沈む前の高さから測る（沈んだ道が島より2cm下になる）
        goal.position = new Vector3(gc.x, Top + FinRise - 0.02f, gc.z); goal.rotation = Quaternion.LookRotation(gf);   // ゴールの柵の入口はローカルの -z 側

        // ---------- 入口の島 ----------
        At(pts, dist, 0f, out var e0, out var ef);
        var entrance = Island("Entrance", e0, true);
        var er = new Vector3(ef.z, 0, -ef.x);
        // ほかのコースのスタートと同じ形にする（2026-10-08 てじゃ「せまい」「キノコだけなくす、小さいのも含め」）：
        // かぜのみちのスタートの柵・後ろの橋・ワープの小島を、地面の位置を合わせてコピー（キノコは持ってこない）
        var c1Start = scene.GetRootGameObjects().First(g => g.name == "FuwaCourse").transform.Find("Start");
        var c1Area = c1Start.Find("StartArea");
        Quaternion eRot = Quaternion.LookRotation(ef);
        Quaternion rel1 = eRot * Quaternion.Inverse(c1Start.rotation);
        Vector3 g1 = c1Area.Find("Ground").position, gE = entrance.Find("Ground").position;
        Vector3 MapC1(Vector3 p) { return gE + rel1 * (p - g1); }
        foreach (var n in new[] { "Fence", "FenceCollider", "Bridge", "BridgeWood", "WarpGround", "IslandUnder_Warp" })
        {
            var src = c1Area.Find(n); if (src == null) continue;
            var c = Dup(src, entrance, n); c.SetActive(true);
            c.transform.SetPositionAndRotation(MapC1(src.position), rel1 * src.rotation);
        }
        Vector3 lobbyPad = MapC1(c1Start.Find("WarpToLobby").position);
        var spot = new GameObject("PlayerSpot").transform; spot.SetParent(entrance, false);
        var sp0 = e0 - ef * 1.0f; spot.position = new Vector3(sp0.x, 3.0f, sp0.z); spot.rotation = Quaternion.LookRotation(ef);
        // 銃の台：スタートの島での「PlayerSpot から見た位置・向き」をそのまま入口の島へ
        var startSpotT = start.Find("PlayerSpot");
        Quaternion rel = spot.rotation * Quaternion.Inverse(startSpotT.rotation);
        var gsSrc = start.Find("GunStand_Course0");
        var gs = Dup(gsSrc, entrance, "GunStand_Tutorial");
        gs.transform.position = spot.position + rel * (gsSrc.position - startSpotT.position);
        gs.transform.rotation = rel * gsSrc.rotation;
        var gsMarkerSrc = start.Find("GunStand_Course0_Marker");
        GameObject gsMarker = null;
        if (gsMarkerSrc != null) { gsMarker = Dup(gsMarkerSrc, entrance, "GunStand_Tutorial_Marker"); gsMarker.transform.position = spot.position + rel * (gsMarkerSrc.position - startSpotT.position); gsMarker.transform.rotation = rel * gsMarkerSrc.rotation; }
        PlaceGunStand(entrance);   // ようこそ看板のあと、道に入ったところ（2026-10-12 てじゃ）
        var gsComp = gs.GetComponent<FuwaGunStand>();
        SetU(gsComp, "gunSpot", gs.transform.Find("GunSpot")); if (gsMarker != null) SetU(gsComp, "marker", gsMarker); Sync(gsComp);

        // ロビーへ戻るワープ（スタートの島のものをコピー）と、説明をとばすワープ
        Transform MakeWarp(string name, Vector3 at, string labelJa, string labelEn, Transform playerSpot, Transform courseStart, Transform gunSpot, bool toLobby)
        {
            var w = new GameObject(name).transform; w.SetParent(entrance, false); w.position = at;
            var srcNames = new[] { "WarpToLobby", "WarpToLobby_Trigger", "WarpToLobby_Motes", "WarpToLobby_ProgressRing" };
            Transform trig = null, ring = null;
            var srcPad = start.Find("WarpToLobby");
            foreach (var n in srcNames)
            {
                var src = start.Find(n);
                var c = Dup(src, w, n.Replace("WarpToLobby", name)); c.SetActive(true);
                c.transform.position = at + (src.position - srcPad.position);
                if (n.EndsWith("_Trigger")) trig = c.transform;
                if (n.EndsWith("_ProgressRing")) ring = c.transform;
            }
            var warp = trig.GetComponent<FuwaCourseWarp>();
            SetU(warp, "progressRing", ring.GetComponent<Renderer>());
            SetU(warp, "chargeSound", trig.GetComponent<AudioSource>());
            var veil = ring.Find("WarpVeil"); if (veil != null) SetU(warp, "progressVeil", veil.GetComponent<Renderer>());
            if (!toLobby)
            {
                SetU(warp, "playerSpot", playerSpot); SetU(warp, "courseStart", courseStart); SetU(warp, "gunSpot", gunSpot);
                SetU(warp, "lobbyReturnSpot", null);
            }
            Sync(warp);
            var labSrc = warpLabel != null ? warpLabel : start.Find("Label");
            var lab = Dup(labSrc, w, "Label"); lab.SetActive(true);
            lab.transform.position = at + Vector3.up * 1.35f;
            var tmp = lab.GetComponent<TMPro.TextMeshPro>(); tmp.text = labelJa;
            AddLang(lang, tmp, labelJa, labelEn);
            return w;
        }
        var startSpot = start.Find("PlayerSpot"); var ballStart = start.Find("BallStart");
        // ロビーへのワープは、ほかのコースと同じく後ろの小島に
        var lobbyW = MakeWarp("WarpToLobby", lobbyPad, "ロビーにもどる", "Back to Lobby", null, null, null, true);
        lobbyW.Find("Label").gameObject.SetActive(false);   // ほかのコースのスタートと同じく、ロビーへのワープに看板は出さない（てじゃ「たぶん分かる」）
        // 説明をとばすのは、床のワープではなく柵に付けた小さいボタン（2026-10-08 てじゃ）。入って左前（銃の台は右前）
        // ワープの処理は FuwaCourseWarp をそのまま使い、床の見た目と踏んで入る当たり判定は消して、ボタン（FuwaInteractWarp）から呼ぶ
        var skip = MakeWarp("SkipTutorial", e0 + ef * 1.3f - er * 1.35f + Vector3.up * 0.02f, "説明をとばす", "Skip", startSpot, ballStart, gsSrc.Find("GunSpot"), false);
        var skipTrig = skip.Find("SkipTutorial_Trigger");
        foreach (Transform ch in skip) if (ch != skipTrig) ch.gameObject.SetActive(false);
        foreach (var col in skipTrig.GetComponents<Collider>()) col.enabled = false;
        log.Add(FenceButton(entrance, entrance.Find("Ground"), entrance.Find("FenceCollider"), e0, ef, -55f, "SkipButton", "説明をとばす ▶", "Skip tutorial ▶", skipTrig.GetComponent<FuwaCourseWarp>(), lang));
        if (warpLabel != null) warpLabel.gameObject.SetActive(false);

        // ロビーの「チュートリアル」ワープの行き先を入口の島に
        var lobbyWarp = Object.FindObjectsOfType<FuwaCourseWarp>(true).First(w => w.name == "WarpToCourse0_Trigger");
        SetU(lobbyWarp, "playerSpot", spot); SetU(lobbyWarp, "gunSpot", gs.transform.Find("GunSpot")); Sync(lobbyWarp);
        // とばした先（キノコの島）には「説明にもどる」ボタン。行き先はロビーの「チュートリアル」ワープと同じ（入口の島）
        // ボタンは Tutorial の下に置く（作り直しの時に一緒に消えるように）
        log.Add(FenceButton(root, startArea.Find("Ground"), startArea.Find("FenceCollider"), startArea.Find("Ground").position, start.forward, -55f,   // 2026-11-24 てじゃ「右の柵の端に」
            "BackToTutorialButton", "◀ 説明にもどる", "◀ Back to tutorial", lobbyWarp, lang));

        // ---------- お手本区画 ----------
        var signSrc = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "BestTimes" && t.parent != null && t.parent.name == "FuwaLobby");
        for (int bi = 0; bi < nb; bi++)
        {
            var bay = Bays[bi];
            At(pts, dist, S(bayS[bi]), out var c, out var f);
            // お手本の島：全部右手にそろえる（左右交互だと、せっかちな人が反対側を見落として素通りしやすい。2026-10-08）
            Vector3 outw = new Vector3(f.z, 0, -f.x);
            var bayRoot = new GameObject("Bay_" + bay.key).transform; bayRoot.SetParent(root, false);
            Vector3 ic = c + outw * (HalfW + 1.6f - 0.25f);
            var isl = Island("Island", ic, false); isl.SetParent(bayRoot, true);
            // 見本島の地面は模様なしの芝（見本を見やすく。2026-10-09 にシーンだけで変えていたのを 2026-10-11 にコードへ）
            isl.Find("Ground").GetComponent<Renderer>().sharedMaterial = Mat("Goal_Ground_Plain");
            BuildDemo(bayRoot, bay.key, ic, f, outw, f, blowerTmpl, ball, log);
            if (bay.key == "Wind")
            {
                MakeWindZone(bayRoot, pts, dist, S(bayS[bi]), -outw, course, log, BaySpan - 0.4f, HalfW, WindStrength, "Tutorial_WindHighlight");
                // 吹き流し（かぜのみちの Windsock0 のコピー）：お手本の島の上、道から遠い側（風上）。風下＝道の方を向く
                var wsSrc = Object.FindObjectsOfType<FuwaWindDeco>(true).FirstOrDefault(w => w.name == "Windsock0");
                if (wsSrc != null)
                {
                    var ws = Object.Instantiate(wsSrc.gameObject, bayRoot, false); ws.name = "Windsock"; ws.SetActive(true);
                    var wp = ic + outw * 1.56f; ws.transform.position = new Vector3(wp.x, IslandTop, wp.z);
                    ws.transform.rotation = Quaternion.LookRotation(-outw);
                    var wd = ws.GetComponent<FuwaWindDeco>();
                    SetU(wd, "wind", bayRoot.Find("WindZone").GetComponent<FuwaWindArea>());
                    var wso = new SerializedObject(wd);
                    wso.FindProperty("fixedDirection").vector3Value = -outw;
                    wso.FindProperty("droopAway").vector3Value = outw;   // 風がない時は道と反対へ垂れる
                    wso.ApplyModifiedPropertiesWithoutUndo();
                    Sync(wd);
                    FuwaWindDecoBuilder.AlignSockArm(wd);   // L 字の腕を風下へ（コピー元の向きのままだとずれる）
                }
            }
            // 看板：お手本の島のすぐ横（島のふちから10cm、島の中心より1m先）の道の上。来る人の方へ少し外向き（12°）
            // （2026-10-09 にシーンだけで動かしていたのを 2026-10-10 に作り直しへ入れた。作り直しで手前に戻ってしまったので）
            {
                float ir = isl.Find("Ground").GetComponent<Renderer>().bounds.extents.x;
                Vector3 sp = ic + f * SignAlong - outw * Mathf.Sqrt(Mathf.Max(0f, (ir + 0.1f) * (ir + 0.1f) - SignAlong * SignAlong));
                MakeSign(bayRoot, sp, Quaternion.AngleAxis(12f, Vector3.up) * f, bay.ja, bay.en, signSrc, lang);
                var sg = bayRoot.Find("Sign"); sg.position = new Vector3(sg.position.x, Top - 0.02f, sg.position.z);
            }
            // ためし撃ちの場所（区画のまん中の少し手前）と、そこへふわふわを呼ぶ範囲（区画まるごと）
            var trySpot = new GameObject("TrySpot").transform; trySpot.SetParent(bayRoot, false);
            At(pts, dist, S(bayS[bi] - 0.5f), out var tc, out var tf);
            // 下向き：足元に置いて下を撃たせる／上を向きすぎない：あえて頭より上に置いて、見上げて撃つと進まないのを自分で試せるように
            trySpot.position = tc + Vector3.up * (bay.key == "Down" ? 0.4f : bay.key == "Steep" ? 2.1f : 1.15f); trySpot.rotation = Quaternion.LookRotation(tf);
            var zone = new GameObject("TryZone"); zone.transform.SetParent(bayRoot, false);
            zone.transform.position = c + Vector3.up * 1.2f; zone.transform.rotation = Quaternion.LookRotation(f);
            var bc = zone.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(HalfW * 2f + 4f, 3f, BaySpan - 0.2f);
            zone.layer = 0;
            // ためし撃ちの場所と呼ぶ範囲は、見本島の中心からの位置で決めた値（2026-10-10 未明、光るしましまの上・島の中心の0.3〜1.3m手前に
            // シーンだけで動かしていたのを 2026-10-11 にコードへ）。高さはそのまま
            // → 2026-10-12 てじゃ「看板からの距離がまばら、全部『空気ぎれに注意』くらいに」：看板からの位置で全区画そろえる（Air の値）
            if (TrySpots.TryGetValue(bay.key, out var ts))
            {
                var sgp = bayRoot.Find("Sign").position;
                Vector3 sp = sgp + f * SpotFromSign.x + outw * SpotFromSign.y; trySpot.position = new Vector3(sp.x, trySpot.position.y, sp.z);
                Vector3 zp = sp + outw * ZoneFromSpotLat; zone.transform.position = new Vector3(zp.x, zone.transform.position.y, zp.z);
                bc.size = new Vector3(bc.size.x, bc.size.y, ts.zoneLen);
            }
            var tz = UdonSharpUndo.AddComponent<FuwaTryZone>(zone);
            SetU(tz, "ball", ball); SetU(tz, "spot", trySpot); Sync(tz);
            // まものの区画：ためし撃ちの道の上に本物のまものを1匹（試し撃ちのふわふわで押し返す練習。2026-10-08 てじゃ）
            if (bay.key == "Monster")
            {
                At(pts, dist, S(bayS[bi] + 2.6f), out var pc, out var pf);
                var enemySrc = Object.FindObjectsOfType<FuwaEnemy>(true).First(e => e.name == "Enemy4");
                Physics.SyncTransforms();
                float up = Physics.Raycast(enemySrc.transform.position + Vector3.up * 0.6f, Vector3.down, out var gh, 5f, 1 << 11, QueryTriggerInteraction.Ignore) ? enemySrc.transform.position.y - gh.point.y : 0.2f;
                var pm = Object.Instantiate(enemySrc.gameObject, bayRoot, true); pm.name = "PracticeMonster"; pm.SetActive(true);
                pm.transform.SetPositionAndRotation(pc + Vector3.up * up, Quaternion.LookRotation(-pf));
                var fe = pm.GetComponent<FuwaEnemy>();
                SetUF(fe, "wanderRadius", 0.4f);
                SetUF(fe, "leashRange", 4f);   // 説明の小道は細いので、遠くまで追いかけない
                SetUF(fe, "detectRange", 3.5f);   // コピー元はあとで5にしたが、ここは前の値（2026-10-10 復元）
                Sync(fe);
                var bso = new SerializedObject(ball); var ep = bso.FindProperty("enemies");
                var keep = new List<Object>();
                for (int i = 0; i < ep.arraySize; i++) { var o = ep.GetArrayElementAtIndex(i).objectReferenceValue; if (o != null) keep.Add(o); }
                keep.Add(fe);
                ep.arraySize = keep.Count; for (int i = 0; i < keep.Count; i++) ep.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
                bso.ApplyModifiedPropertiesWithoutUndo(); Sync(ball);
                PlacePracticeBrambles(bayRoot, pm.transform, pf);
                log.Add("practice monster on the path");
            }
        }
        // 道の左側（お手本の島がない側）に、元のれんしゅうのしゃぼん玉（大きいのがゆっくり上っていく）を並べる
        {
            var bubSrc = course.Find("Bubbles/Spot0");
            var bubs = new GameObject("LeftBubbles").transform; bubs.SetParent(root, false);
            var rnd = new System.Random(17);
            int k = 0;
            for (float s = 3f; s < lastWall + 2f; s += 6.5f, k++)
            {
                At(pts, dist, S(s), out var bc0, out var bf0);
                Vector3 left = -new Vector3(bf0.z, 0, -bf0.x);
                var b = Object.Instantiate(bubSrc.gameObject, bubs, false); b.name = "Spot" + k; b.SetActive(true);
                b.transform.position = bc0 + left * (HalfW + 6.4f + (float)rnd.NextDouble() * 2.2f)   /* 2026-10-12 てじゃ「もっと左に、コース近くは出ないように」：3m 外へ */ + Vector3.up * (-2.2f + (float)rnd.NextDouble() * 1.6f);
                var ps = b.GetComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var em = ps.emission; em.rateOverTime = 0.1f;   // 元より少し多め（1か所に1〜2個）
                // 元の大きさ（直径1〜4m）だと大きすぎて道のじゃまになった（2026-10-08 てじゃ）。小さめに
                var mn = ps.main; mn.startSize = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
                ps.useAutoRandomSeed = false; ps.randomSeed = (uint)(1000 + k * 37);
            }
            log.Add("bubbles " + k);
        }
        // 区画のさかいめの、ふわふわだけ止める壁はなくした（2026-10-08 てじゃ）。
        // 次の区画に入ると TryZone がふわふわをその区画のためし撃ちの場所へ移すので、壁がなくても区画ごとに分かれる（MakeBarrier は残してある）
        // 説明の小道の出口：「この先にはほかにも仕掛けがある」看板（全部は説明しない）
        {
            At(pts, dist, S(lastWall + 2.2f), out var c, out var f);
            Vector3 outw = new Vector3(f.z, 0, -f.x);
            MakeSign(root, c + outw * (HalfW - 0.35f), (f + outw * 0.45f).normalized,
                "<size=130%><color=#FF6B5C>ここからが本番！</color></size>\nゴールリングまで運んでみよう\nふわふわが地面に落ちたり\nトゲにあたるとやりなおし\nほかのコースには、もっと\nいろんなしかけがあるよ",
                "<size=130%><color=#FF6B5C>Here we go!</color></size>\nCarry it to the goal ring\nIf it touches the ground or\nspikes, you start over\nThe other courses have\nlots more tricks", signSrc, lang, "Sign_MoreTricks");
        }
        // キノコの島：キノコの左横に小さい看板「キノコを撃ってスタート！」（本番の看板に入りきらないので。2026-10-08 てじゃ）。銃の台は右前なので左に
        {
            var mushT = start.Find("StartMushroom"); var pspot = start.Find("PlayerSpot");
            Vector3 fwd = start.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 left = -new Vector3(fwd.z, 0f, -fwd.x);
            Vector3 at = mushT.position + left * 1.15f + fwd * 0.2f;
            Vector3 face = at - pspot.position; face.y = 0f;
            MakeSign(root, at, face.normalized,
                "<color=#FF6B5C>キノコを撃って\nスタート！</color>",
                "<color=#FF6B5C>Shoot the mushroom\nto start!</color>", signSrc, lang, "Sign_ShootMushroom");
            var ms = root.Find("Sign_ShootMushroom");
            ms.position = new Vector3(at.x, IslandTop, at.z); ms.localScale = Vector3.one * 0.55f;
            var mtm = ms.GetComponentInChildren<TMPro.TextMeshPro>(); mtm.fontSizeMax = 5f;   // 2行だけなので紙いっぱいに大きく
        }
        // 最後の壁〜キノコの島：ふわふわをコースのスタート（キノコ）へ戻す
        {
            At(pts, dist, S(lastWall + 1.6f), out var c, out var f);
            var zone = new GameObject("ToCourseZone"); zone.transform.SetParent(root, false);
            zone.transform.position = c + Vector3.up * 1.2f; zone.transform.rotation = Quaternion.LookRotation(f);
            var bc = zone.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(HalfW * 2f + 1f, 3f, 2.6f);
            var tz = UdonSharpUndo.AddComponent<FuwaTryZone>(zone);
            SetU(tz, "ball", ball); SetU(tz, "courseStart", ballStart); Sync(tz);
            // キノコの島から先（本番の道）は、タイムなしでもアウトでプレイヤーも戻す（2026-10-08 てじゃ）。ためし撃ちの区画は今まで通りふわふわだけ戻る
            var bso = new SerializedObject(ball); var rp = bso.FindProperty("returnPlayerStarts");
            rp.arraySize = 1; rp.GetArrayElementAtIndex(0).objectReferenceValue = ballStart;
            bso.ApplyModifiedPropertiesWithoutUndo(); Sync(ball);
        }

        // ---------- 最後の本番の道のしかけ ----------
        {
            var fin = new GameObject("FinalRun").transform; fin.SetParent(root, false);
            var pathA = Mat("Course0_PathB");   // 溝の中は濃い方の色（上から見て穴だとわかるように）
            Transform Box(string n, Vector3 center, Quaternion rot, Vector3 size)
            {
                var g = new GameObject(n); g.transform.SetParent(fin, false);
                g.transform.SetPositionAndRotation(center, rot); g.transform.localScale = size;
                g.AddComponent<MeshFilter>().sharedMesh = FuwaBevelTools.RoundCube(size, 0.03f, 2);
                g.AddComponent<MeshRenderer>().sharedMaterial = pathA;
                g.AddComponent<BoxCollider>();
                g.layer = 11;
                return g.transform;
            }
            // 溝：道が切れている所の底（道の上面から FinGrooveDepth 下）と、溝の前後の壁（道の下に続けて、溝の中から見て段差がつながるように）
            {
                float dg = (GrooveD0 + GrooveD1) * 0.5f;
                At(pts, dist, dg, out var gcen, out var gfw);
                var rot = Quaternion.LookRotation(gfw);
                float W = PathHalfW(dg) * 2f, gw = GrooveD1 - GrooveD0, wallT = 0.15f;
                Box("GrooveFloor", gcen + Vector3.down * (FinGrooveDepth + 0.15f), rot, new Vector3(W, 0.3f, gw));
                float wallH = FinGrooveDepth + 0.3f - Thick;   // 道の下面〜底の下面
                Box("GrooveWallA", gcen - gfw * (gw * 0.5f + wallT * 0.5f) + Vector3.down * (Thick + wallH * 0.5f), rot, new Vector3(W, wallH, wallT));
                Box("GrooveWallB", gcen + gfw * (gw * 0.5f + wallT * 0.5f) + Vector3.down * (Thick + wallH * 0.5f), rot, new Vector3(W, wallH, wallT));
                log.Add($"groove {gw:0.0}m depth {FinGrooveDepth}");
            }
            // ゆるい斜めの横風：左から右へ、少し前向き
            {
                float dm = D((uWind0 + uWind1) * 0.5f);
                At(pts, dist, dm, out _, out var wf);
                var wr = new Vector3(wf.z, 0f, -wf.x);
                var wdir = wr * Mathf.Cos(FinWindAngle * Mathf.Deg2Rad) + wf * Mathf.Sin(FinWindAngle * Mathf.Deg2Rad);
                MakeWindZone(fin, pts, dist, dm, wdir, course, log, FinWindLen, FinHalfW, FinWindStrength, "Tutorial_FinalWindHighlight");
                // ずっとゆるい風（強い風の周期は来ない、ゆるい風 baseLevel だけ）。強さは FinWindStrength のまま
                // （2026-10-09 シーンで決めた形。2026-10-10 コードへ）
                {
                    var fwa = fin.Find("WindZone").GetComponent<FuwaWindArea>();
                    var fso = new SerializedObject(fwa);
                    fso.FindProperty("strength").floatValue = 1.4f;
                    fso.FindProperty("baseLevel").floatValue = FinWindStrength / 1.4f;
                    fso.FindProperty("onSeconds").floatValue = 0f; fso.FindProperty("offSeconds").floatValue = 100000f;
                    fso.FindProperty("warnSeconds").floatValue = 0f;
                    fso.FindProperty("highlightSpeedMin").floatValue = 1.2f; fso.FindProperty("highlightSpeedMax").floatValue = 3f;
                    fso.ApplyModifiedPropertiesWithoutUndo(); Sync(fwa);
                }
                // 吹き流し（かぜのみちの Windsock0 のコピー）：風の入口の左（風上）のふち。風が吹いている向きになびく
                var wsSrc = Object.FindObjectsOfType<FuwaWindDeco>(true).FirstOrDefault(w => w.name == "Windsock0");
                if (wsSrc != null)
                {
                    float uWs = uWind0 + 1.2f;
                    At(pts, dist, D(uWs), out var wc, out var wf2);
                    var wl = -new Vector3(wf2.z, 0f, -wf2.x);
                    var ws = Object.Instantiate(wsSrc.gameObject, fin, false); ws.name = "Windsock"; ws.SetActive(true);
                    ws.transform.position = wc + wl * (FinHalfW - 0.3f);
                    ws.transform.rotation = Quaternion.LookRotation(wf2);
                    var wd = ws.GetComponent<FuwaWindDeco>();
                    SetU(wd, "wind", fin.Find("WindZone").GetComponent<FuwaWindArea>());
                    var wso = new SerializedObject(wd);
                    wso.FindProperty("fixedDirection").vector3Value = wdir.normalized;
                    wso.FindProperty("droopAway").vector3Value = wl;   // 風がない時は道の外へ垂れる
                    wso.ApplyModifiedPropertiesWithoutUndo();
                    Sync(wd);
                    FuwaWindDecoBuilder.AlignSockArm(wd);   // L 字の腕を風下へ（コピー元の向きのままだとずれる）
                }

            }
            // 道の右端にまもの、その背後（さらに右＝道のふち）にイバラ。撃ってイバラへ押し込むと倒せる
            {
                At(pts, dist, D(uMon), out var mcen, out var mfw);
                var mr = new Vector3(mfw.z, 0f, -mfw.x);
                float GroundBelow(Vector3 p) { return Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var h, 5f, 1 << 11, QueryTriggerInteraction.Ignore) ? h.point.y : p.y; }
                var enemySrc = Object.FindObjectsOfType<FuwaEnemy>(true).First(e => e.name == "Enemy4");
                Physics.SyncTransforms();
                float enemyUp = enemySrc.transform.position.y - GroundBelow(enemySrc.transform.position);
                var mon = Object.Instantiate(enemySrc.gameObject, fin, true); mon.name = "Monster"; mon.SetActive(true);
                mon.transform.position = mcen + mr * 0.7f + Vector3.up * enemyUp;   // まものの当たり（半径0.45）＋うろうろでもイバラの当たり（ふちから0.9〜）に届かない所
                mon.transform.rotation = Quaternion.LookRotation(-mr);
                var fe = mon.GetComponent<FuwaEnemy>();
                SetUF(fe, "wanderRadius", 0.2f);
                // コピー元（まもののすの Enemy4）はあとで感知5・追いかけ5.5に変えたが、チュートリアルは前の値のまま（2026-10-10 復元）
                SetUF(fe, "detectRange", 3.5f); SetUF(fe, "leashRange", 10f);
                Sync(fe);
                // まもののわきのイバラ2つは一度撤去（2026-10-10 てじゃ。横につぶして回転がゆがむ・重なって足が遅いまま戻らないバグの元だった）。
                // 同じ日に「斜め後ろ左右に置こう」で、つぶさず縮めて重ならない間隔で置き直した
                PlaceMonsterBrambles(fin, mon.transform);
                // 球の「まもの一覧」に入れる（アウトの時に復活させる）。作り直しで消えた分は詰める
                var bso = new SerializedObject(ball); var ep = bso.FindProperty("enemies");
                var keep = new List<Object>();
                for (int i = 0; i < ep.arraySize; i++) { var o = ep.GetArrayElementAtIndex(i).objectReferenceValue; if (o != null) keep.Add(o); }
                keep.Add(fe);
                ep.arraySize = keep.Count; for (int i = 0; i < keep.Count; i++) ep.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
                bso.ApplyModifiedPropertiesWithoutUndo(); Sync(ball);
                log.Add($"monster at u={uMon:0.0}, enemies {keep.Count}");
            }
        }

        // ---------- 本番の道の飾り：前のれんしゅうコースの小物（マカロンの塔・ぺろぺろキャンディ・草花）を道のふちに ----------
        // 説明の小道には置かない（てじゃ「説明ゾーンはシンプルに無し」）。島・溝・チェックポイント・まものの側は避ける
        {
            var deco = new GameObject("FinalDeco").transform; deco.SetParent(root, false);
            var props = PracticeProps();   // 小物ごとのメッシュ（根元が原点）
            var candy = course.Find("EdgeProps/Visual").GetComponent<MeshRenderer>().sharedMaterials;
            var clusters = course.Find("Deco").Cast<Transform>().ToList();
            var rnd = new System.Random(23);
            bool Free(float u, int side)
            {
                if (u < 5f || u > uGoal - 4.5f) return false;                                   // 島の近く
                if (u > uGroove0 - 1.5f && u < uGroove1 + 1.5f) return false;                    // 溝
                if (Mathf.Abs(u - uCp) < 1.8f) return false;                                     // チェックポイントの丸太
                if (side > 0 && u > uMon - 3.5f && u < uMon + 3.5f) return false;                // まもの・イバラ（右）
                if (side < 0 && Mathf.Abs(u - (uWind0 + 1.2f)) < 2f) return false;               // 吹き流し（左）
                if (side > 0 && u > uWind0 - 1f && u < uWind1 + 2f) return false;               // 横風の風下（右）：流されたふわふわが小物に当たってアウトにならないように
                return true;
            }
            Physics.SyncTransforms();
            float GroundY(Vector3 p) { return Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var h, 4f, 1 << 11, QueryTriggerInteraction.Ignore) ? h.point.y : p.y; }
            int np = 0, nc = 0, pi = 0;
            // 大きい小物：左右交互に約4.5mおき
            int sideA = -1;
            for (float u = 5.5f; u < uGoal - 4.5f; u += 4.5f, sideA = -sideA)
            {
                int side = sideA;
                if (InObstacleRange(u)) continue;   // カーブのあと〜溝の手前は道の中の障害物があるので、ふちの小物は置かない
                if (!Free(u, side)) { side = -side; if (!Free(u, side)) continue; }
                At(pts, dist, D(u), out var c, out var f);
                var r = new Vector3(f.z, 0f, -f.x);
                var pm = props[pi++ % props.Count];
                float rad = Mathf.Max(pm.bounds.extents.x, pm.bounds.extents.z);
                var p = c + r * side * (PathHalfW(D(u)) - rad - 0.15f);
                MakeFinalProp(deco, "Prop" + np, pm, candy, new Vector3(p.x, GroundY(p) - 0.01f, p.z), (float)rnd.NextDouble() * 360f);
                np++;
            }
            log.Add("final obstacles " + PlaceObstacles(root.Find("FinalRun"), null));
            // 草花：左右に約2.6mおき（小物とずらして）
            for (float u = 6.8f; u < uGoal - 4.5f; u += 2.6f)
                for (int side = -1; side <= 1; side += 2)
                {
                    float uu = u + (side > 0 ? 1.3f : 0f);
                    if (!Free(uu, side) || rnd.NextDouble() < 0.25) continue;
                    At(pts, dist, D(uu), out var c, out var f);
                    var r = new Vector3(f.z, 0f, -f.x);
                    var src = clusters[rnd.Next(clusters.Count)];
                    var gcl = Object.Instantiate(src.gameObject, deco, false); gcl.name = "Grass" + nc; gcl.SetActive(true);
                    var p = c + r * side * (PathHalfW(D(uu)) - 0.45f);
                    gcl.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f));
                    // 草花は1本ずつ地面に置き直す（坂でも浮かないように）。道から外れる物は消す
                    foreach (Transform ch in gcl.transform.Cast<Transform>().ToList())
                    {
                        var w = ch.position;
                        if (ch.name.StartsWith("Deco_Vines"))
                        {
                            // ツタは上の端（原点）を道のふちちょうどに置いて、道の横に垂らす（元のれんしゅうと同じ）
                            float ds = D(uu) + Vector3.Dot(w - c, f);
                            At(pts, dist, ds, out var ec, out var ef2);
                            var er2 = new Vector3(ef2.z, 0f, -ef2.x) * side;
                            ch.SetPositionAndRotation(ec + er2 * PathHalfW(ds) + Vector3.up * 0.01f, Quaternion.LookRotation(er2));
                            continue;
                        }

                        if (!Physics.Raycast(w + Vector3.up * 1.5f, Vector3.down, out var h, 4f, 1 << 11, QueryTriggerInteraction.Ignore) || h.point.y < c.y - 0.3f || h.collider.name.StartsWith("Prop")) { Object.DestroyImmediate(ch.gameObject); continue; }   // 道から外れる・小物にかぶる物は消す
                        ch.position = new Vector3(w.x, h.point.y - 0.005f, w.z);
                    }
                    nc++;
                }
            log.Add($"final deco props {np}, grass {nc}");
            Physics.SyncTransforms();
            log.Add("vines fit " + FuwaDecoTools.FitVinesToWall(deco, deco.root));   // ツタを道の側面にそわせる（ふちに置いただけだとカーテンが壁から離れて浮いて見える）
        }

        // ---------- 落ちた時の受け止め：れんしゅうの FallCatcher を一本道の下に合わせる ----------
        var fcT = course.Find("FallCatcher");
        {
            // 道全体（説明の小道＋カーブした本番の道）を囲む四角
            float x0 = pts.Min(p => p.x), x1 = pts.Max(p => p.x), z0 = pts.Min(p => p.y), z1 = pts.Max(p => p.y);
            fcT.rotation = Quaternion.identity;
            fcT.position = new Vector3((x0 + x1) * 0.5f, fcT.position.y, (z0 + z1) * 0.5f);
            fcT.localScale = new Vector3(x1 - x0 + 30f, fcT.localScale.y, z1 - z0 + 30f);

        }

        // ---------- まとめ ----------
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            var go = t.gameObject;
            if (go.GetComponent<FuwaDemoStand>() != null || go.GetComponentInParent<FuwaDemoStand>() != null) { GameObjectUtility.SetStaticEditorFlags(go, 0); continue; }
            if (go.GetComponentInParent<FuwaEnemy>() != null) { GameObjectUtility.SetStaticEditorFlags(go, 0); continue; }   // まものは動く
            // 銃の台はコピー元の設定のまま。本体（Invisible のハイライト用の形）をまとめ描きすると、VRChat の近づいた時の縁取りが崩れる（2026-10-11）
            if (go.GetComponentInParent<FuwaGunStand>() != null) continue;
            var deco = go.GetComponentInParent<FuwaWindDeco>();   // 吹き流しの布・かざぐるまの羽は動く（柱だけ静的でよい）
            if (deco != null && ((deco.sock != null && t.IsChildOf(deco.sock)) || (deco.head != null && t.IsChildOf(deco.head)) || (deco.rotor != null && t.IsChildOf(deco.rotor)))) { GameObjectUtility.SetStaticEditorFlags(go, 0); continue; }

            if (go.GetComponent<Renderer>() != null && go.GetComponent<ParticleSystem>() == null && go.GetComponent<TMPro.TextMeshPro>() == null && go.name != "Label")
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }
        Sync(lang);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        return "Tutorial built: " + string.Join(" / ", log) + $" / mushroom s={sMush:0} goal s={sGoal:0}";
    }

    // 島の上面の円の中に、dir と平行なしま模様（1本おき）。lineThrough の点を通る線がしまの真ん中に来るようにそろえる
    // （縦じま＝撃つ向きと平行で銃口を通す／横じま＝撃つ向きと直角でふわふわの出る所を通す）
    static void MakeStripes(Transform parent, Vector3 center, Vector3 dir, Vector3 lineThrough, string name = "DirStripes")
    {
        const float R = 1.5f, Band = 0.22f;
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        float shift = Vector3.Dot(lineThrough - center, side);   // 銃口の線の、島の中心からの横のずれ
        var V = new List<Vector3>(); var C = new List<Color>(); var T = new List<int>();
        // 頂点はワールドの向きで作るので、物体の回転はワールドで0にする（親のコースの回転がかかると向きがずれる）
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.position = center; go.transform.rotation = Quaternion.identity;
        for (int k = -10; k <= 10; k++)
        {
            if ((k & 1) != 0) continue;
            float o0 = shift + (k - 0.5f) * Band, o1 = shift + (k + 0.5f) * Band;
            // 円の中だけ（細かく区切って、円のふちに沿わせる）
            int n = 10;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(o0, o1, (float)i / n), b = Mathf.Lerp(o0, o1, (float)(i + 1) / n);
                if (Mathf.Abs(a) >= R || Mathf.Abs(b) >= R) continue;
                float la = Mathf.Sqrt(R * R - a * a), lb = Mathf.Sqrt(R * R - b * b);
                int bi = V.Count;
                V.Add(side * a - dir * la); V.Add(side * a + dir * la); V.Add(side * b - dir * lb); V.Add(side * b + dir * lb);
                for (int j = 0; j < 4; j++) C.Add(new Color(1f, 1f, 1f, 0.32f));
                T.AddRange(new[] { bi, bi + 1, bi + 2, bi + 2, bi + 1, bi + 3 });
            }
        }
        // 上向きにそろえる
        for (int i = 0; i < T.Count; i += 3)
            if (Vector3.Cross(V[T[i + 1]] - V[T[i]], V[T[i + 2]] - V[T[i]]).y < 0f) { int tmp = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = tmp; }
        var m = new Mesh { name = "Tutorial_" + parent.name + "_" + name }; m.SetVertices(V); m.SetColors(C); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds();
        string path = MeshDir + "/Tutorial_" + (name == "DirStripes" ? "" : parent.name + "_") + name + ".asset";
        var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (ex == null) AssetDatabase.CreateAsset(m, path); else { ex.Clear(); EditorUtility.CopySerialized(m, ex); m = ex; }
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
    }

    // ---------- 空気ぎれの区画の銃（大きく・高く。ふわふわは銃口の真上より少し手前） ----------
    // ふわふわは見せない（銃の向きを決めるためだけの見えない的）：銃口の1m先・0.45m上＝約25°上向き
    const float AirGunScale = 2.2f, AirGunHeight = 1.1f, AirBallUp = 0.45f, AirBallBack = 1.0f;

    // ---------- 横風 ----------
    const float WindStrength = 1.4f;   // 加速度 m/s²（2026-10-09 0.8→1.4 に強く）
    const float WindAimDeg = 30f;      // 風上の台が風上へ向ける角度

    // お手本のふわふわが落ちる所（FuwaDemoStand.FixedUpdate と同じ計算。床の高さまで落ちた所）
    static float LastSimTime;   // SimDemoLanding で、撃ってから床に落ちるまでの秒
    static Vector3 SimDemoLanding(FuwaBlower b, FuwaBall bt, Vector3 nz, Vector3 aim, Vector3 p, float charge, Vector3 wind, float floorY)
    {
        LastSimTime = 10f;
        Vector3 v = b.DemoShotVelocity(nz, aim, charge, p);
        Vector3 dd = v.normalized;
        float amt = Mathf.Lerp(bt.shotWindDampMin, bt.shotWindDampMax, charge), hold = bt.shotWindDampHoldMax * charge * charge;
        float tm = Mathf.Lerp(bt.shotWindDampTimeMin, bt.shotWindDampTimeMax, charge);
        float r = bt.transform.lossyScale.y * 0.5f, dt = 0.02f;
        for (float t = 0f; t < 10f; t += dt)
        {
            Vector3 a = wind;
            float tt = t - hold, left = (tm > 0f && tt < tm) ? 1f - Mathf.Max(0f, tt) / tm : 0f;
            if (left > 0f) { float k = 1f - amt * left; float al = Vector3.Dot(a, dd); Vector3 keep = al > 0f ? dd * al : Vector3.zero; a = keep + (a - keep) * k; }
            v += a * dt; v += Vector3.down * bt.fallAcceleration * dt; v *= Mathf.Clamp01(1f - bt.airDrag * dt);
            if (v.y < -bt.maxFallSpeed) v.y = -bt.maxFallSpeed;
            if (v.magnitude > bt.maxSpeed) v = v.normalized * bt.maxSpeed;
            p += v * dt;
            if (p.y < floorY + r) { LastSimTime = t; break; }

        }
        return p;
    }

    // 的（島の上の丸い輪）
    static void MakeTargetRing(Transform parent, string name, Vector3 center)
    {
        const float R0 = 0.2f, R1 = 0.3f; const int N = 40;
        var V = new List<Vector3>(); var C = new List<Color>(); var T = new List<int>();
        var col = new Color(1f, 0.42f, 0.36f, 0.75f);
        for (int i = 0; i <= N; i++)
        {
            float a = Mathf.PI * 2f * i / N; Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            V.Add(d * R0); V.Add(d * R1); C.Add(col); C.Add(col);
            if (i < N) { int k = i * 2; T.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
        }
        // 真ん中の点
        int c0 = V.Count; V.Add(Vector3.zero); C.Add(col);
        for (int i = 0; i <= N; i++) { float a = Mathf.PI * 2f * i / N; V.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.06f); C.Add(col); }
        for (int i = 0; i < N; i++) T.AddRange(new[] { c0, c0 + 2 + i, c0 + 1 + i });
        for (int i = 0; i < T.Count; i += 3)
            if (Vector3.Cross(V[T[i + 1]] - V[T[i]], V[T[i + 2]] - V[T[i]]).y < 0f) { int tmp = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = tmp; }
        var m = new Mesh { name = "Tutorial_TargetRing" }; m.SetVertices(V); m.SetColors(C); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds();
        string path = MeshDir + "/Tutorial_TargetRing.asset";
        var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (ex == null) AssetDatabase.CreateAsset(m, path); else { ex.Clear(); EditorUtility.CopySerialized(m, ex); m = ex; }
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.position = center; go.transform.rotation = Quaternion.identity;
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
    }

    // 区画の道の上に本物の横風（ためし撃ちのふわふわが流される）。見た目はコース1の横風（G3_CrossRight）と同じ：地面の＞＞＞と風の粒
    // dMid：道の上の距離（風の箱のまん中）、len：道に沿った長さ、halfW：道の半分の幅、meshName：地面の＞＞＞のメッシュの名前（区画ごとに別）
    // 前のれんしゅうコースの小物（EdgeProps/Visual にまとめてあるメッシュ）を、1つずつのメッシュに分ける（根元のまん中が原点）
    // つながっている部品ごとに分けて、横に重なる部品（棒と飴、積んだマカロン）を1つの小物にまとめる
    static List<Mesh> PracticeProps()
    {
        var res = new List<Mesh>();
        for (int i = 0; ; i++)
        {
            var ex = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/PracticeProp_" + i + ".asset");
            if (ex == null) break;
            res.Add(ex);
        }
        if (res.Count > 0) { RecolorPracticeProps(res); return res; }
        var vis = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "Visual" && t.parent != null && t.parent.name == "EdgeProps" && t.parent.parent != null && t.parent.parent.name == Course);
        var src = vis.GetComponent<MeshFilter>().sharedMesh; var tr = vis.transform;
        var v = src.vertices; var nrm = src.normals; var uv = src.uv; var col = src.colors; var tri = src.triangles;
        int n = v.Length;
        var parent = Enumerable.Range(0, n).ToArray();
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        var weld = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++) { var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 1000), Mathf.RoundToInt(v[i].y * 1000), Mathf.RoundToInt(v[i].z * 1000)); if (weld.TryGetValue(k, out int j)) parent[Find(i)] = Find(j); else weld[k] = i; }
        for (int i = 0; i < tri.Length; i += 3) { int a = Find(tri[i]); parent[Find(tri[i + 1])] = a; parent[Find(tri[i + 2])] = Find(a); }
        var wv = v.Select(x => tr.TransformPoint(x)).ToArray();
        var cb = new Dictionary<int, Bounds>();
        for (int i = 0; i < n; i++) { int r = Find(i); if (cb.TryGetValue(r, out var b)) { b.Encapsulate(wv[i]); cb[r] = b; } else cb[r] = new Bounds(wv[i], Vector3.zero); }
        var keys = cb.Keys.ToList(); var grp = keys.ToDictionary(k => k, k => k);
        int G(int x) { while (grp[x] != x) x = grp[x]; return x; }
        for (int i = 0; i < keys.Count; i++)
            for (int j = i + 1; j < keys.Count; j++)
            {
                var a = cb[keys[i]]; var b = cb[keys[j]];
                if (new Vector2(a.center.x - b.center.x, a.center.z - b.center.z).magnitude < (a.extents.x + b.extents.x) * 0.9f + 0.05f) grp[G(keys[j])] = G(keys[i]);
            }
        var byGroup = new Dictionary<int, List<int>>();
        for (int i = 0; i < n; i++) { int g = G(Find(i)); if (!byGroup.TryGetValue(g, out var l)) byGroup[g] = l = new List<int>(); l.Add(i); }
        int idx = 0;
        foreach (var kv in byGroup)
        {
            var set = new HashSet<int>(kv.Value);
            var b = new Bounds(wv[kv.Value[0]], Vector3.zero); foreach (var i in kv.Value) b.Encapsulate(wv[i]);
            var origin = new Vector3(b.center.x, b.min.y, b.center.z);
            var map = new Dictionary<int, int>(); var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var C = new List<Color>(); var T = new List<int>();
            for (int i = 0; i < tri.Length; i += 3)
            {
                if (!set.Contains(tri[i])) continue;
                for (int q = 0; q < 3; q++)
                {
                    int s = tri[i + q];
                    if (!map.TryGetValue(s, out int d))
                    {
                        d = V.Count; map[s] = d; V.Add(wv[s] - origin);
                        if (nrm.Length == n) N.Add(tr.TransformDirection(nrm[s]));
                        if (uv.Length == n) U.Add(uv[s]);
                        if (col.Length == n) C.Add(col[s]);
                    }
                    T.Add(d);
                }
            }
            var m = new Mesh { name = "PracticeProp_" + idx };
            m.SetVertices(V); if (N.Count == V.Count) m.SetNormals(N); if (U.Count == V.Count) m.SetUVs(0, U); if (C.Count == V.Count) m.SetColors(C);
            m.SetTriangles(T, 0); m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, MeshDir + "/PracticeProp_" + idx + ".asset");
            res.Add(m); idx++;
        }
        RecolorPracticeProps(res);
        return res;
    }

    // 3段のマカロンの塔（青・オレンジ・青だった物）を、上から赤・黄・青に（2026-10-08 てじゃ）。
    // 段＝つながった部品ごとに、いちばん多い色をその段の色とみなして、明るさの比はそのままで色だけ置き換える（何度やっても同じ結果）
    static void RecolorPracticeProps(List<Mesh> props)
    {
        var target = props.FirstOrDefault(m => m.name == "PracticeProp_3");
        if (target == null) return;
        var tiers = new[] { new Color(1f, 0.56f, 0.56f), new Color(1f, 0.9f, 0.55f), new Color(0.62f, 0.8f, 1f) };   // 上から赤・黄・青（パステル）
        var v = target.vertices; var col = target.colors; var tri = target.triangles;
        if (col.Length != v.Length) return;
        int n = v.Length;
        var parent = Enumerable.Range(0, n).ToArray();
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        var weld = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++) { var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 1000), Mathf.RoundToInt(v[i].y * 1000), Mathf.RoundToInt(v[i].z * 1000)); if (weld.TryGetValue(k, out int j)) parent[Find(i)] = Find(j); else weld[k] = i; }
        for (int i = 0; i < tri.Length; i += 3) { int a = Find(tri[i]); parent[Find(tri[i + 1])] = a; parent[Find(tri[i + 2])] = Find(a); }
        var comps = Enumerable.Range(0, n).GroupBy(Find).Select(g => g.ToList()).OrderByDescending(g => g.Average(i => v[i].y)).ToList();
        if (comps.Count != tiers.Length) return;
        for (int t = 0; t < comps.Count; t++)
        {
            var idxs = comps[t];
            var main = idxs.GroupBy(i => (Color32)col[i]).OrderByDescending(g => g.Count()).First().Key;
            float mb = Mathf.Max(0.001f, ((Color)main).grayscale);
            foreach (var i in idxs)
            {
                float k = Mathf.Clamp(col[i].grayscale / mb, 0.5f, 1.2f);
                var c = tiers[t] * k; c.a = col[i].a;
                col[i] = c;
            }
        }
        target.colors = col;
        EditorUtility.SetDirty(target);
    }


    static void MakeWindZone(
Transform bayRoot, List<Vector2> pts, List<float> dist, float dMid, Vector3 windDir, Transform course, List<string> log, float len, float halfW, float strength, string meshName, float leftExtra = 0f, float rightExtra = 0f)
    {
        // rightExtra：箱と粒だけ右（お手本の島の側）へ広げる（地面の＞＞＞は道の上だけ）。島の上でも風の粒が見えるように
        var tmplArea = Object.FindObjectsOfType<FuwaWindArea>(true).FirstOrDefault(w => w.transform.parent != null && w.transform.parent.name == "G3_CrossRight");
        At(pts, dist, dMid, out var c, out var f);
        windDir.y = 0f; windDir.Normalize();
        // 箱：道に沿って len、横は道より少し広く（斜めの風でも道の上を覆うように）。左だけ広げた道（leftExtra）も覆う
        float wid = halfW * 2f + 2f + leftExtra + rightExtra, hei = 4f;
        var zone = new GameObject("WindZone"); zone.transform.SetParent(bayRoot, false);
        zone.transform.position = c + Vector3.up * (hei * 0.5f - 0.3f) + new Vector3(f.z, 0f, -f.x) * ((rightExtra - leftExtra) * 0.5f);
        var acrossPath = new Vector3(f.z, 0f, -f.x);
        zone.transform.rotation = Quaternion.LookRotation(acrossPath);   // 箱は道にそろえる（風の向きは localDirection で。斜めの風でも道の上をむらなく覆う）
        zone.transform.localScale = new Vector3(len, hei, wid);   // ローカルz＝風の向き（道を横切る）、x＝道に沿う
        zone.layer = 0;
        var bc = zone.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = Vector3.one;
        var wa = UdonSharpUndo.AddComponent<FuwaWindArea>(zone);
        var so = new SerializedObject(wa);
        so.FindProperty("localDirection").vector3Value = Quaternion.Inverse(zone.transform.rotation) * windDir;
        so.FindProperty("strength").floatValue = strength;
        so.FindProperty("offSeconds").floatValue = 0f;
        if (tmplArea != null)
        {
            so.FindProperty("highlightAlpha").floatValue = tmplArea.highlightAlpha;
            so.FindProperty("highlightSpeedMin").floatValue = tmplArea.highlightSpeedMin;
            so.FindProperty("highlightSpeedMax").floatValue = tmplArea.highlightSpeedMax;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        // 地面の＞＞＞：道の上だけ（UVのx＝風の向きに沿った距離m、y＝道に沿った距離m。ふちはぼかす）
        var V = new List<Vector3>(); var C = new List<Color>(); var UV = new List<Vector2>(); var T = new List<int>();
        float[] across = { -halfW - leftExtra, -halfW - leftExtra + 0.35f, halfW - 0.35f, halfW };
        float[] aAcross = { 0f, 1f, 1f, 0f };
        float s0 = dMid - len * 0.5f, s1 = dMid + len * 0.5f; int rows = 0;
        Vector3 origin = c + Vector3.up * 0.005f;
        for (float s = s0; s <= s1 + 0.001f; s += 0.5f, rows++)
        {
            At(pts, dist, s, out var pc, out var pf);
            Vector3 outw = new Vector3(pf.z, 0, -pf.x);
            float aRow = Mathf.Clamp01(Mathf.Min(s - s0, s1 - s) / 0.8f);
            for (int j = 0; j < across.Length; j++)
            {
                Vector3 w = pc + Vector3.up * 0.005f + outw * across[j];
                V.Add(w - origin);
                UV.Add(new Vector2(Vector3.Dot(w - origin, windDir), s - dMid));
                C.Add(new Color(1f, 1f, 1f, aAcross[j] * aRow));
            }
        }
        for (int r = 0; r < rows - 1; r++)
            for (int j = 0; j < across.Length - 1; j++)
            {
                int a = r * across.Length + j, b2 = a + across.Length;
                T.AddRange(new[] { a, b2, a + 1, a + 1, b2, b2 + 1 });
            }
        for (int i = 0; i < T.Count; i += 3)
            if (Vector3.Cross(V[T[i + 1]] - V[T[i]], V[T[i + 2]] - V[T[i]]).y < 0f) { int tmp = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = tmp; }
        var m = new Mesh { name = meshName }; m.SetVertices(V); m.SetColors(C); m.SetUVs(0, UV); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds();
        string path = MeshDir + "/" + meshName + ".asset";
        var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (ex == null) AssetDatabase.CreateAsset(m, path); else { ex.Clear(); EditorUtility.CopySerialized(m, ex); m = ex; }
        var hl = new GameObject("WindHighlight"); hl.transform.SetParent(bayRoot, false); hl.transform.position = origin; hl.transform.rotation = Quaternion.identity;
        hl.AddComponent<MeshFilter>().sharedMesh = m;
        var hr = hl.AddComponent<MeshRenderer>();
        hr.sharedMaterial = tmplArea != null && tmplArea.groundHighlight != null ? tmplArea.groundHighlight.sharedMaterial : null;
        hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; hr.receiveShadows = false;
        SetU(wa, "groundHighlight", hr);

        // 風の粒：コース1の横風の粒をコピーして、この区画の箱に合わせる（粒の向き＝風の向き）
        if (tmplArea != null && tmplArea.visual != null)
        {
            var wp = Object.Instantiate(tmplArea.visual, bayRoot, false); wp.name = "WindParticles";
            wp.transform.position = zone.transform.position + Vector3.up * (1.5f - (hei * 0.5f - 0.3f));
            wp.transform.rotation = Quaternion.LookRotation(windDir);
            wp.transform.localScale = Vector3.one;
            var ps = wp.GetComponent<ParticleSystem>();
            var sh = ps.shape; sh.position = Vector3.zero; sh.rotation = Vector3.zero; sh.scale = new Vector3(len, 3f, wid);
            // 量は箱の大きさに合わせる（元：6.6×5×12 の箱で rateOverTime）
            var srcSh = tmplArea.visual.GetComponent<ParticleSystem>().shape;
            float k = (len * wid) / Mathf.Max(1f, srcSh.scale.x * srcSh.scale.z);
            var em = ps.emission; em.rateOverTimeMultiplier *= k;
            var mn = ps.main; mn.maxParticles = Mathf.CeilToInt(mn.maxParticles * k) + 4;
            SetU(wa, "visual", wp);
        }
        Sync(wa);
        log.Add("wind zone");
    }

    // 看板（ロビーの BestTimes の板と文字をコピー）。pos＝道のふちの足もと、face＝看板の向き（来る人の方を向く）
    static void MakeSign(Transform parent, Vector3 pos, Vector3 face, string ja, string en, Transform signSrc, FuwaLanguage lang, string name = "Sign")
    {
        var sign = new GameObject(name).transform; sign.SetParent(parent, false);
        sign.position = new Vector3(pos.x, Top, pos.z);
        sign.rotation = Quaternion.LookRotation(face);
        var panel = Dup(signSrc.Find("Panel"), sign, "Panel"); var text = Dup(signSrc.Find("Text"), sign, "Text");
        panel.transform.localPosition = new Vector3(0, 1.55f, 0.01f); panel.transform.localRotation = Quaternion.identity; panel.transform.localScale = Vector3.one * 0.62f;
        var sr = panel.GetComponent<SpriteRenderer>(); sr.size = new Vector2(3.0f, 1.45f);
        text.transform.localPosition = new Vector3(0, 1.55f, 0f); text.transform.localRotation = Quaternion.identity; text.transform.localScale = Vector3.one * 0.62f;
        var tm = text.GetComponent<TMPro.TextMeshPro>(); tm.text = ja; tm.alignment = TMPro.TextAlignmentOptions.Center;
        tm.rectTransform.sizeDelta = new Vector2(2.75f, 1.25f); tm.enableAutoSizing = true; tm.fontSizeMax = 2.2f; tm.fontSizeMin = 0.8f;
        var recs = text.GetComponent<FuwaRecords>(); if (recs != null) Object.DestroyImmediate(recs);
        AddLang(lang, tm, ja, en);
        // 木の看板：Blender で作ったモデル（Models/TutorialSign.fbx：横板3枚＋裏の横木＋頭の丸い柱1本、角のめくれた紙、画びょう4つ）。
        // 紙の位置・大きさは元の白い板と同じ（中心 高さ1.55・1.86×0.9）なので、文字はそのまま。2026-10-08 てじゃ
        // モデルは +Z が表なので、看板の向き（表が -Z）に合わせて180°回す
        var wood = Mat("Course_Wood");
        panel.SetActive(false);   // 角の丸い白い板（スプライト）は使わない
        var model = AssetDatabase.LoadAllAssetsAtPath("Assets/FuwaCourse/Models/TutorialSign.fbx").OfType<Mesh>().First();
        var g = new GameObject("SignModel"); g.transform.SetParent(sign, false);
        g.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        g.AddComponent<MeshFilter>().sharedMesh = model;
        var smr = g.AddComponent<MeshRenderer>(); smr.sharedMaterials = new[] { wood, PaperMat(wood), Mat("Mush_CapRed") };   // サブメッシュ：木・紙・画びょう
        smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 2026-11-24 てじゃ「看板の影いらない」
    }

    // 看板の紙のマテリアル（木と同じシェーダーで、少しクリームがかった白）
    static Material PaperMat(Material like)
    {
        const string path = "Assets/FuwaCourse/Materials/Sign_Paper.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(like) { name = "Sign_Paper" };
        m.color = new Color(0.98f, 0.96f, 0.91f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ふわふわだけ止める壁：Walkthrough レイヤー（ふわふわ＝Walkthrough とは当たる、プレイヤーとは当たらない）。跳ね返りは岩と同じ
    const float BarrierW = HalfW * 2f + 0.6f, BarrierH = 4.2f;   // 真上に撃つと3.5mくらい上がるので高め（上はシェーダーで消える）
    static void MakeBarrier(Transform parent, string name, Vector3 center, Vector3 fwd, float width = BarrierW)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = center + Vector3.up * (BarrierH * 0.5f - 0.02f);
        go.transform.rotation = Quaternion.LookRotation(fwd);
        go.transform.localScale = new Vector3(width, BarrierH, 1f);
        go.layer = LayerMask.NameToLayer("Walkthrough");
        var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(1f, 1f, 0.12f);
        bc.sharedMaterial = AssetDatabase.FindAssets("RockBounce t:PhysicMaterial").Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath<PhysicMaterial>(p)).FirstOrDefault();
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = BarrierMat();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        // ふわふわが当たったら弾けてためし撃ちの場所へ（プレイヤーはそのまま、壁は残る。2026-10-12 てじゃ）
        var pw = UdonSharpUndo.AddComponent<FuwaPopWall>(go);
        SetU(pw, "ball", Object.FindObjectsOfType<FuwaBall>(true).First(b => b.name == "FuwaBall")); Sync(pw);
    }

    static Material BarrierMat()
    {
        const string path = "Assets/FuwaCourse/Materials/TutorialLightPanel.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("FuwaCourse/LightPanel")); AssetDatabase.CreateAsset(m, path); }
        return m;
    }

    // 柵の部品を抜くか：島のふちの輪より外（元の橋・ワープの小島の柵）は全部、輪の上は開ける角度の範囲だけ
    static bool InGap(Vector3 localP, Vector3 center, float maxR)
    {
        var p = localP - center;
        float r = new Vector2(p.x, p.z).magnitude;
        if (r > maxR) return true;
        float a = Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg;
        return a > GapFrom + 2f && a < GapTo - 2f;   // 両はしの柱は残す
    }

    // つながっている部品ごとに、部品の中心が開ける範囲（島のふちの輪の上）にあれば消す。残す三角形を返す
    static List<int> KeepParts(Mesh src, Vector3 center, out int removedParts)
    {
        var v = src.vertices; var tris = src.triangles;
        var parent = Enumerable.Range(0, v.Length).ToArray();
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        var byPos = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < v.Length; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 1000), Mathf.RoundToInt(v[i].y * 1000), Mathf.RoundToInt(v[i].z * 1000));
            if (byPos.TryGetValue(k, out var j)) parent[Find(i)] = Find(j); else byPos[k] = i;
        }
        for (int i = 0; i < tris.Length; i += 3) { parent[Find(tris[i + 1])] = Find(tris[i]); parent[Find(tris[i + 2])] = Find(tris[i]); }
        var sum = new Dictionary<int, Vector3>(); var cnt = new Dictionary<int, int>();
        for (int i = 0; i < v.Length; i++) { int r = Find(i); sum[r] = (sum.TryGetValue(r, out var s0) ? s0 : Vector3.zero) + v[i]; cnt[r] = (cnt.TryGetValue(r, out var c0) ? c0 : 0) + 1; }
        var keepTri = new List<int>(); removedParts = 0; var removedRoots = new HashSet<int>();
        foreach (var r in sum.Keys) if (InGap(sum[r] / cnt[r], center, 3.05f)) { removedRoots.Add(r); removedParts++; }
        for (int i = 0; i < tris.Length; i += 3) if (!removedRoots.Contains(Find(tris[i]))) keepTri.AddRange(new[] { tris[i], tris[i + 1], tris[i + 2] });
        return keepTri;
    }

    // スタートの島の柵（かぜのみちと同じメッシュを使っているので、元は触らずに れんしゅう用のコピーを作る）から、
    // 小道が入る所の柱と横木を抜く。見た目は「部品（柱1本・横木1本）ごと」に、当たり判定は三角形ごとに
    static string OpenStartFence(Transform startArea)
    {
        var fence = startArea.Find("Fence"); var fcol = startArea.Find("FenceCollider");
        var srcVis = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/FuwaCourse/Meshes/Bevel/FuwaCourse_StartFence_Bevel.asset");
        var srcColPath = AssetDatabase.FindAssets("FuwaCourse_StartFenceCollider t:Mesh").Select(AssetDatabase.GUIDToAssetPath).First();
        var srcCol = AssetDatabase.LoadAllAssetsAtPath(srcColPath).OfType<Mesh>().First(m => m.name == "FuwaCourse_StartFenceCollider");
        Vector3 cVis = fence.InverseTransformPoint(startArea.Find("Ground").position);
        Vector3 cCol = fcol.InverseTransformPoint(startArea.Find("Ground").position);

        // 見た目：つながっている部品ごとに、部品の中心が開ける範囲（島のふちの輪の上）にあれば消す
        var keepTri = KeepParts(srcVis, cVis, out int removedParts);
        var vis = Object.Instantiate(srcVis); vis.name = "Course0_StartFence_Open"; vis.SetTriangles(keepTri, 0); vis.RecalculateBounds();

        var cv = srcCol.vertices; var ct = srcCol.triangles; var keepC = new List<int>();
        for (int i = 0; i < ct.Length; i += 3)
        {
            var cen = (cv[ct[i]] + cv[ct[i + 1]] + cv[ct[i + 2]]) / 3f;
            if (!InGap(cen, cCol, 3.3f)) keepC.AddRange(new[] { ct[i], ct[i + 1], ct[i + 2] });
        }
        var col = Object.Instantiate(srcCol); col.name = "Course0_StartFenceCollider_Open"; col.SetTriangles(keepC, 0); col.RecalculateBounds();

        Mesh Save(Mesh m, string path)
        {
            var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (ex == null) { AssetDatabase.CreateAsset(m, path); return m; }
            ex.Clear(); EditorUtility.CopySerialized(m, ex); ex.name = m.name; return ex;
        }
        vis = Save(vis, MeshDir + "/Course0_StartFence_Open.asset");
        col = Save(col, MeshDir + "/Course0_StartFenceCollider_Open.asset");
        fence.GetComponent<MeshFilter>().sharedMesh = vis;
        // 遠くで切り替わる軽い版（Fence/Fence_Far）は、開けた見た目をそのまま間引いて作る
        // （前は間引き済みの柵から三角形ごとに抜いていて、切り口に穴が開いて遠くで欠けて見えた）
        var farT = fence.Find("Fence_Far");
        if (farT != null)
        {
            var ls = fence.lossyScale; float cell = FuwaFarViewSetup.FarCell;
            var far = FuwaFarViewSetup.Simplify(vis, new Vector3(cell / Mathf.Abs(ls.x), cell / Mathf.Abs(ls.y), cell / Mathf.Abs(ls.z)));
            far.name = "Course0_StartFence_Open_Far";
            far = Save(far, MeshDir + "/Course0_StartFence_Open_Far.asset");
            farT.GetComponent<MeshFilter>().sharedMesh = far;
        }
        var mc = fcol.GetComponent<MeshCollider>(); mc.sharedMesh = null; mc.sharedMesh = col;

        // 開けた所にある飾りキノコはどける（非表示）
        int hid = 0;
        var mush = startArea.Find("Mushrooms");
        if (mush != null)
            foreach (Transform m in mush)
            {
                bool inGap = InGap(startArea.InverseTransformPoint(m.position), startArea.InverseTransformPoint(startArea.Find("Ground").position), 3.4f);
                m.gameObject.SetActive(!inGap);
                if (inGap) hid++;
            }
        return $"fence parts -{removedParts}, collider tris {ct.Length / 3}->{keepC.Count / 3}, mushrooms hidden {hid}";
    }

    // 作り直しで消えた看板（null）を、言語の配列から詰める
    static int PurgeLang(FuwaLanguage lang)
    {
        // 作り直しで消えた文字（null）を、3D の文字（texts/ja/en）と UI の文字（uiTexts/uiJa/uiEn）の両方から詰める
        var so = new SerializedObject(lang);
        int removed = 0;
        foreach (var (tn, jn, en) in new[] { ("texts", "ja", "en"), ("uiTexts", "uiJa", "uiEn") })
        {
            var tx = so.FindProperty(tn); var pj = so.FindProperty(jn); var pe = so.FindProperty(en);
            var keepT = new List<Object>(); var keepJ = new List<string>(); var keepE = new List<string>();
            int rm = 0;
            for (int i = 0; i < tx.arraySize; i++)
            {
                var o = tx.GetArrayElementAtIndex(i).objectReferenceValue;
                if (o == null) { rm++; continue; }
                keepT.Add(o);
                keepJ.Add(i < pj.arraySize ? pj.GetArrayElementAtIndex(i).stringValue : "");
                keepE.Add(i < pe.arraySize ? pe.GetArrayElementAtIndex(i).stringValue : "");
            }
            if (rm == 0) continue;
            removed += rm;
            tx.arraySize = keepT.Count; pj.arraySize = keepT.Count; pe.arraySize = keepT.Count;
            for (int i = 0; i < keepT.Count; i++)
            {
                tx.GetArrayElementAtIndex(i).objectReferenceValue = keepT[i];
                pj.GetArrayElementAtIndex(i).stringValue = keepJ[i];
                pe.GetArrayElementAtIndex(i).stringValue = keepE[i];
            }
        }
        if (removed > 0) so.ApplyModifiedPropertiesWithoutUndo();
        return removed;
    }

    // 島の柵（前から leftDeg 度左）に貼る、レーザーで押すワープボタン。ロビーの設定ボタン（HudButton）と同じ
    // ワールド空間の Canvas＋VRCUiShape＋Button（角丸の板 RoundedPanel）。onClick → FuwaInteractWarp.Press → warp
    // 入口の島の「説明をとばす」と、キノコの島の「説明にもどる」で使う
    static string FenceButton(Transform parent, Transform ground, Transform fence, Vector3 center, Vector3 fwd, float leftDeg,
        string name, string ja, string en, FuwaCourseWarp warp, FuwaLanguage lang)
    {
        var src = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "HudButton" && t.parent != null && t.parent.name == "SettingsStand").Find("Canvas");
        float groundTop = ground.GetComponent<Renderer>().bounds.max.y;
        fwd.y = 0f; fwd.Normalize();
        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
        // 前から leftDeg 度左の向きで、柵の当たり判定の内側の面を探す
        Vector3 dir = (fwd * Mathf.Cos(leftDeg * Mathf.Deg2Rad) - right * Mathf.Sin(leftDeg * Mathf.Deg2Rad)).normalized;
        Physics.SyncTransforms();
        var fenceCol = fence.GetComponent<Collider>();
        Vector3 from = new Vector3(center.x, groundTop + 0.4f, center.z);
        float r = fenceCol.Raycast(new Ray(from, dir), out var hit, 6f) ? hit.distance : 3.2f;
        var b = new GameObject(name).transform; b.SetParent(parent, false);
        // 柵の内側に、まっすぐ立てて貼る（2026-10-11 てじゃ「角度つけるのやめよ」。前は上の端を向こうへ20°倒していた）
        b.position = from + dir * (r - 0.07f) + Vector3.up * 0.12f;
        b.rotation = Quaternion.LookRotation(dir);
        // 押した時の処理（Canvas とは別の物に付ける：ここに当たり判定はないのでクリックの「Use」は出ない）
        var iw = UdonSharpUndo.AddComponent<FuwaInteractWarp>(b.gameObject);
        SetU(iw, "warp", warp); Sync(iw);
        var ub = b.GetComponent<VRC.Udon.UdonBehaviour>();

        var cv = Object.Instantiate(src.gameObject, b, false); cv.name = "Canvas"; cv.SetActive(true);
        var crt = (RectTransform)cv.transform;
        crt.localPosition = Vector3.zero; crt.localRotation = Quaternion.identity; crt.localScale = Vector3.one * 0.00045f;
        crt.sizeDelta = new Vector2(1250f, 330f);
        var box = cv.GetComponent<BoxCollider>(); if (box != null) { box.size = new Vector3(1250f, 330f, 20f); box.center = Vector3.zero; }
        var btn = cv.GetComponentInChildren<UnityEngine.UI.Button>(true);
        // 角丸の板（9スライス）：角の大きさを高さのちょうど半分に（コピー元は高さ400用。330のままだと角が縮んで両はしの半円がつぶれる）
        var bim = btn.GetComponent<UnityEngine.UI.Image>();
        bim.pixelsPerUnitMultiplier = bim.sprite.border.y * 100f / (bim.sprite.pixelsPerUnit * 330f * 0.5f);
        var seg = btn.transform.Find("Seg"); if (seg != null) Object.DestroyImmediate(seg.gameObject);   // ON/OFF の切り替え表示はいらない
        var text = btn.transform.Find("Text").GetComponent<TMPro.TextMeshProUGUI>(); text.gameObject.SetActive(true);
        text.text = ja; text.fontSize = 150f; text.alignment = TMPro.TextAlignmentOptions.Center;
        // 「説明」の漢字が Darumadrop One にないので、ボタン全体を Yusei Magic にそろえる（2026-10-11 てじゃ）
        text.font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/FuwaCourse/Fonts/YuseiMagic SDF Dyn.asset");
        text.fontSharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/FuwaCourse/Fonts/YuseiMagic UI.mat");
        var tm = text.margin; tm.w = -6f; text.margin = tm;   // 下の余白は Darumadrop 用（57）だと文字が上にずれる。Yusei はこれで上下まん中
        // onClick を付け替える（元は HUD の切り替え）
        while (btn.onClick.GetPersistentEventCount() > 0) UnityEditor.Events.UnityEventTools.RemovePersistentListener(btn.onClick, 0);
        UnityEditor.Events.UnityEventTools.AddStringPersistentListener(btn.onClick, new UnityEngine.Events.UnityAction<string>(ub.SendCustomEvent), "Press");
        EditorUtility.SetDirty(btn);
        AddLangUI(lang, text, ja, en);
        return $"{name} r={r:0.00}";
    }

    // UI の文字（TextMeshProUGUI）は uiTexts / uiJa / uiEn に入れる
    static void AddLangUI(FuwaLanguage lang, TMPro.TextMeshProUGUI t, string ja, string en)
    {
        var so = new SerializedObject(lang);
        var tx = so.FindProperty("uiTexts"); var pj = so.FindProperty("uiJa"); var pe = so.FindProperty("uiEn");
        int n = tx.arraySize;
        tx.arraySize = n + 1; pj.arraySize = n + 1; pe.arraySize = n + 1;
        tx.GetArrayElementAtIndex(n).objectReferenceValue = t;
        pj.GetArrayElementAtIndex(n).stringValue = ja;
        pe.GetArrayElementAtIndex(n).stringValue = en;
        so.ApplyModifiedPropertiesWithoutUndo();
        if (lang is UdonSharp.UdonSharpBehaviour u) UdonSharpEditorUtility.CopyProxyToUdon(u);
    }

    static void AddLang(FuwaLanguage lang, TMPro.TextMeshPro t, string ja, string en)
    {
        var so = new SerializedObject(lang);
        var tx = so.FindProperty("texts"); var pj = so.FindProperty("ja"); var pe = so.FindProperty("en");
        int n = tx.arraySize;
        tx.arraySize = n + 1; pj.arraySize = n + 1; pe.arraySize = n + 1;
        tx.GetArrayElementAtIndex(n).objectReferenceValue = t;
        pj.GetArrayElementAtIndex(n).stringValue = ja;
        pe.GetArrayElementAtIndex(n).stringValue = en;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // 言語切り替えの一覧から、この文字（と消えた文字）の行を外す
    static void RemoveLang(FuwaLanguage lang, TMPro.TextMeshPro t)
    {
        var so = new SerializedObject(lang);
        var tx = so.FindProperty("texts"); var pj = so.FindProperty("ja"); var pe = so.FindProperty("en");
        for (int i = tx.arraySize - 1; i >= 0; i--)
        {
            var o = tx.GetArrayElementAtIndex(i).objectReferenceValue;
            if (o == null || o == t)
            {
                int before = tx.arraySize; tx.DeleteArrayElementAtIndex(i);
                if (tx.arraySize == before) tx.DeleteArrayElementAtIndex(i);   // 古い Unity は参照を空にするだけなので、もう一度
                pj.DeleteArrayElementAtIndex(i); pe.DeleteArrayElementAtIndex(i);
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---------- お手本台 ----------
    static void BuildDemo(Transform bayRoot, string key, Vector3 islandCenter, Vector3 d, Vector3 outw, Vector3 f, FuwaBlower tmpl, FuwaBall ballSrc, List<string> log)
    {
        var floorTop = new GameObject("FloorTop").transform; floorTop.SetParent(bayRoot, false);
        floorTop.position = new Vector3(islandCenter.x, IslandTop, islandCenter.z);
        // 撃つ向き：ふつうは道とほぼ平行（道から見て横から飛び方が見える）。
        // 「真ん中に寄る」だけは道から遠ざかる向き（横へのずれが、道から見て左右の動きになるように）
        Vector3 along = (f + outw * 0.3f).normalized;
        Vector3 away = (outw + f * 0.25f).normalized;
        switch (key)
        {
            case "TapCharge":
            {
                var lat = Vector3.Cross(Vector3.up, along).normalized;
                MakeLane(bayRoot, "Lane_Tap", islandCenter - along * 1.2f - lat * 0.55f, along, 0.95f, new Vector3(0, 0.05f, 1.0f), new[] { 1.3f }, new[] { 0f }, null, null, false, tmpl, ballSrc, floorTop);
                MakeLane(bayRoot, "Lane_Charge", islandCenter - along * 1.2f + lat * 0.55f, along, 0.95f, new Vector3(0, 0.05f, 1.0f), new[] { 1.3f }, new[] { 1f }, null, null, false, tmpl, ballSrc, floorTop);
                CrossStripes(bayRoot, bayRoot.Find("Lane_Tap"), islandCenter);
                break;
            }
            case "Down":
                // 銃を高めにして、斜め下のふわふわを撃つ（ねらった線も見せる：下を向いているのに上がる）
                MakeLane(bayRoot, "Lane", islandCenter - along * 1.0f, along, 1.2f, new Vector3(0, -0.86f, 0.9f), new[] { 1.3f }, new[] { 1f }, null, null, true, tmpl, ballSrc, floorTop);
                CrossStripes(bayRoot, bayRoot.Find("Lane"), islandCenter);
                break;
            case "Steep":
            {
                // 2台ならべて、同じ強さ（半分溜め。ちょん押しだと差が0.2mしか出ない）で撃つ。左＝低め（斜め約15°）→約2m先、右＝上向きすぎ（約75°）→高く上がって0.6mくらいしか進まない
                // 落ちる所に的（本物と同じ計算）。高く上がった方は落ちるまでが長いので、1回分の長さもそれに合わせる
                var lat = Vector3.Cross(Vector3.up, along).normalized;
                MakeLane(bayRoot, "Lane_Low", islandCenter - along * 1.5f - lat * 0.55f, along, 0.8f, new Vector3(0, 0.25f, 0.95f), new[] { 1.3f }, new[] { 0.5f }, null, null, false, tmpl, ballSrc, floorTop);
                MakeLane(bayRoot, "Lane_High", islandCenter - along * 1.5f + lat * 0.55f, along, 0.8f, new Vector3(0, 0.7f, 0.06f), new[] { 1.3f }, new[] { 0.5f }, null, null, false, tmpl, ballSrc, floorTop);
                float longest = 0f;
                foreach (var ln in new[] { "Lane_Low", "Lane_High" })
                {
                    var lane = bayRoot.Find(ln);
                    var nz = lane.Find("DemoGun/Nozzle"); var bs = lane.Find("BallStart");
                    Vector3 land = SimDemoLanding(tmpl, ballSrc, nz.position, nz.forward, bs.position, 0.5f, Vector3.zero, IslandTop);
                    longest = Mathf.Max(longest, LastSimTime);
                    MakeTargetRing(bayRoot, "Target_" + ln.Substring(5), new Vector3(land.x, IslandTop + 0.012f, land.z));
                    var flat = land - bs.position; flat.y = 0f;
                    log.Add($"{ln} forward {Vector3.Dot(flat, along):0.00}m, {LastSimTime:0.0}s");
                }
                foreach (var ln in new[] { "Lane_Low", "Lane_High" })
                {
                    var ds = bayRoot.Find(ln).GetComponent<FuwaDemoStand>();
                    SetUF(ds, "cycleLength", Mathf.Max(4f, 1.3f + longest + 1.2f)); Sync(ds);
                }
                CrossStripes(bayRoot, bayRoot.Find("Lane_Low"), islandCenter);
                break;
            }
            case "Center":
                CenterLane(bayRoot, islandCenter, away, tmpl, ballSrc, floorTop);
                break;
            case "Air":
            {
                // 2台ならべる（ちょん押しと溜めの台と同じ）。どちらも下からちょん押し6発で浮かせ続けて、7発目でスカッ（空気ぎれ）。
                // 左：すぐ溜めて満タン撃ち（溜めている間に空気が一気に戻る）／右：待って自然に戻ってから、またちょん押し
                // 時刻は本物と同じ計算で確かめた（ふわふわは床まで落ちず、どの弾も当たる）
                var lat = Vector3.Cross(Vector3.up, along).normalized;
                var taps = new List<float>(); for (int i = 0; i < 7; i++) taps.Add(0.6f + 0.4f * i);
                var tA = new List<float>(taps) { 3.65f }; var cA = new float[tA.Count]; cA[cA.Length - 1] = 1f;
                var hA = new float[tA.Count]; hA[hA.Length - 1] = 0.15f;
                var tB = new List<float>(taps) { 4.0f, 4.4f, 4.8f }; var cB = new float[tB.Count];
                // 銃が主役なので大きく・胸の高さ・道寄り（2026-10-08 てじゃ「銃が下すぎる」）。ふわふわは見せない（hideBall）：
                // 銃は道から見て向こう向き・少し上向き（自分で持っている時と同じ向きで、銃の後ろのゲージが道から見える）
                Vector3 bo = new Vector3(0, AirBallUp, AirBallBack);
                MakeLane(bayRoot, "Lane_Charge", islandCenter - along * 0.9f - lat * 0.85f, along, AirGunHeight, bo, tA.ToArray(), cA, null, hA, false, tmpl, ballSrc, floorTop, AirGunScale);
                MakeLane(bayRoot, "Lane_Wait", islandCenter - along * 0.9f + lat * 0.85f, along, AirGunHeight, bo, tB.ToArray(), cB, null, null, false, tmpl, ballSrc, floorTop, AirGunScale);
                foreach (var ln in new[] { "Lane_Charge", "Lane_Wait" })
                {
                    var lane = bayRoot.Find(ln); var ds = lane.GetComponent<FuwaDemoStand>(); var gun = lane.Find("DemoGun");
                    var gauges = gun.GetComponentsInChildren<Renderer>(true).Where(g => g.name.StartsWith("GunGauge")).ToArray();
                    foreach (var g in gauges) g.enabled = true;
                    var so = new SerializedObject(ds); var ga = so.FindProperty("gunGauges"); ga.arraySize = gauges.Length;
                    for (int i = 0; i < gauges.Length; i++) ga.GetArrayElementAtIndex(i).objectReferenceValue = gauges[i];
                    so.ApplyModifiedPropertiesWithoutUndo();
                    SetUB(ds, "useAir", true); SetUB(ds, "hideBall", true); SetUF(ds, "cycleLength", 7f);
                    var es = gun.Find("Nozzle/EmptySfx"); if (es != null) SetU(ds, "emptySound", es.GetComponent<AudioSource>());
                    SetU(ds, "hudColors", tmpl.hud);
                    Sync(ds);
                }
                break;
            }
            case "Wind":
            {
                // 横風（道の側＝左手へ吹く）。見本は1台：まっすぐ的へ撃って、流されて外れる。的＝風がなければ落ちる所（本物と同じ計算）
                // 風上へ向けて撃つ見本はなくした（2026-10-08 てじゃ「風の仕組みくらいさすがに分かってほしい」）
                Vector3 wind = -outw * WindStrength;
                MakeLane(bayRoot, "Lane_Straight", islandCenter - along * 1.0f, along, 0.95f, new Vector3(0, 0.05f, 1.0f), new[] { 1.3f }, new[] { 0f }, null, null, false, tmpl, ballSrc, floorTop);
                {
                    var lane = bayRoot.Find("Lane_Straight"); var ds = lane.GetComponent<FuwaDemoStand>();
                    var so = new SerializedObject(ds); so.FindProperty("windAccel").vector3Value = wind; so.ApplyModifiedPropertiesWithoutUndo();
                    Sync(ds);
                    var nz = lane.Find("DemoGun/Nozzle"); var bs = lane.Find("BallStart");
                    Vector3 land = SimDemoLanding(tmpl, ballSrc, nz.position, nz.forward, bs.position, 0f, Vector3.zero, IslandTop);
                    MakeTargetRing(bayRoot, "Target_Straight", new Vector3(land.x, IslandTop + 0.012f, land.z));
                    Vector3 drift = SimDemoLanding(tmpl, ballSrc, nz.position, nz.forward, bs.position, 0f, wind, IslandTop);
                    log.Add($"wind demo: lands {(drift - land).magnitude:0.00}m off the ring");
                }
                break;
            }
            case "Monster":
            {
                // 2台ならべる。どちらもふわふわの前へ見た目だけのまもの（コースの FuwaEnemy のコピー）が寄ってきて、ぷるぷる溜める。
                // 左：銃はあるけど撃たない → 体当たりでふわふわが吹っ飛ばされて落ちる／右：ぷるぷるの間に銃がちょん押し → 押し返されて目を回す
                // （左も銃を見せる。ふわふわだけだと何の見本か分かりにくい 2026-10-08 てじゃ）
                var lat = Vector3.Cross(Vector3.up, along).normalized;
                var enemySrc = Object.FindObjectsOfType<FuwaEnemy>(true).First(e => !e.sleeping && !e.hideInNest);
                // 撃つ見本：まものが寄ってくる間に溜めはじめ、満タンのまま ShotHold 秒ためてから、飛びかかる直前（dashAt 2.6）に撃つ
                //（2026-10-18 てじゃ「チャージが短すぎてチャージでふっとばしてる感じがしない、フルチャージショット感だそう」。前は 2.1 秒・ためなし）
                const float ShotAt = 2.45f, ShotHold = 0.8f;
                for (int li = 0; li < 2; li++)
                {
                    bool shoots = li == 1;
                    string ln = shoots ? "Lane_Shoot" : "Lane_NoShot";
                    Vector3 basePos = islandCenter - along * 1.15f + lat * (shoots ? 0.75f : -0.75f);
                    // ふわふわは銃の横（風の円すいの外）。銃はまものがぷるぷるする所をねらう
                    Vector3 bo = new Vector3(shoots ? -0.45f : 0.45f, -0.35f, 0.15f);
                    MakeLane(bayRoot, ln, basePos, along, 0.95f, bo, shoots ? new[] { ShotAt } : new float[0], shoots ? new[] { 1f } : new float[0], null, shoots ? new[] { ShotHold } : null, false, tmpl, ballSrc, floorTop);
                    var lane = bayRoot.Find(ln); var ds = lane.GetComponent<FuwaDemoStand>();
                    SetUF(ds, "cycleLength", 5.8f);
                    var bs = lane.Find("BallStart"); var gun = lane.Find("DemoGun"); var nz = gun.Find("Nozzle");
                    Vector3 wind = bs.position + along * 1.0f; wind.y = IslandTop + 0.25f;
                    Vector3 homeP = wind + along * 1.0f;
                    var wt = new GameObject("WindupSpot").transform; wt.SetParent(lane, false); wt.position = wind;
                    var ht = new GameObject("MonsterHome").transform; ht.SetParent(lane, false); ht.position = homeP;
                    {
                        Vector3 aimPt = wind + Vector3.up * 0.15f;
                        for (int it = 0; it < 30; it++) gun.rotation = Quaternion.LookRotation((aimPt - nz.position).normalized, Vector3.up);
                    }
                    Sync(ds);
                    // まものの見た目（コースのまもののコピー）。音はなし（2026-10-20 てじゃ「見本まものの音はなくていいかも、やかましい」。
                    // くり返し動くので、溜め・体当たり・吹っ飛び・当たりの音がずっと鳴っていた）。練習用のまもの（PracticeMonster）・最後のまものは音あり
                    var mon = new GameObject("DemoMonster").transform; mon.SetParent(lane, false); mon.position = homeP;
                    mon.rotation = Quaternion.LookRotation(-along);
                    Transform Copy(string n) { var src = enemySrc.transform.Find(n); if (src == null) return null; var c = Object.Instantiate(src.gameObject, mon, false); c.name = n; return c.transform; }
                    var body = Copy("Body"); var eyes = Copy("Eyes");
                    foreach (var col in mon.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
                    var dm = UdonSharpUndo.AddComponent<FuwaDemoMonster>(mon.gameObject);
                    SetU(dm, "stand", ds); SetU(dm, "visual", body); SetU(dm, "eyes", eyes);
                    SetU(dm, "home", ht); SetU(dm, "windupSpot", wt);
                    SetUF(dm, "dashSpeed", enemySrc.dashSpeed); SetUF(dm, "hopHeight", enemySrc.hopHeight);
                    SetUF(dm, "maxHopHeight", enemySrc.maxHopHeight); SetUF(dm, "ballOvershoot", enemySrc.ballOvershoot);
                    SetUF(dm, "ballHitRadius", enemySrc.ballHitRadius);
                    SetUF(dm, "ballKnockback", enemySrc.ballKnockback); SetUF(dm, "ballKnockUp", enemySrc.ballKnockUp);
                    SetUF(dm, "shotAt", shoots ? ShotAt : -1f);
                    if (shoots) SetUF(dm, "pushSpeed", 4.2f);   // 撃たれて押し返される速さ（シーンで調整済みだった値。2026-10-10 コードへ）
                    Sync(dm);
                }
                break;
            }
            case "Pull":
                // 少し離れたふわふわを、長く溜めて引き寄せてから撃つ
                MakeLane(bayRoot, "Lane", islandCenter - along * 1.3f, along, 0.95f, new Vector3(0, 0.05f, 1.42f), new[] { 3.6f }, new[] { 1f }, null, new[] { 2.5f }, false, tmpl, ballSrc, floorTop);
                break;
        }
    }

    // 島の上に、撃つ向きと直角の横じま（目もり代わり：どこまで飛んだか・上がったかが分かるように）。
    // ふわふわの出る所を通る線がしまの真ん中に来る
    static void CrossStripes(Transform bayRoot, Transform lane, Vector3 islandCenter)
    {
        Vector3 sdir = lane.Find("DemoGun").forward; sdir.y = 0; sdir.Normalize();
        MakeStripes(bayRoot, new Vector3(islandCenter.x, IslandTop + 0.012f, islandCenter.z), Vector3.Cross(Vector3.up, sdir).normalized, lane.Find("BallStart").position, "CrossStripes");
    }

    // ballOffset：銃口から見た (右, 上, 前) のふわふわの位置
    // 4「端を撃って角度を変えよう」の見本（2026-11-24 てじゃ「課題と銃の位置が逆だから銃をふわふわの右側に」「もっと極端に曲がる配置に」）
    //  銃は道から遠ざかる向き（away）へまっすぐ撃つ。ふわふわは銃の左前（銃口から横 CenterDemoSide・前 CenterDemoAhead）＝風の端。
    //  撃つとふわふわは右（風の中心線）へ寄りながら飛ぶ。島には銃の向きと平行な縦じま（中心線が分かるように）
    public static float CenterDemoSide = 1.34f, CenterDemoAhead = 1.49f, CenterDemoBack = 1.2f, CenterDemoShift = 0.8f, CenterDemoUp = 0.12f;   // 2026-11-24 てじゃ「角度のほうがほしい」→ ふわふわを銃から2m（42°）に離す＝横へ強く引かれて右へ38°（向きの変わり80°）
    static void CenterLane(Transform bayRoot, Vector3 islandCenter, Vector3 away, FuwaBlower tmpl, FuwaBall ballSrc, Transform floorTop)
    {
        var lat = Vector3.Cross(Vector3.up, away).normalized;   // away を向いて右
        MakeLane(bayRoot, "Lane", islandCenter - away * CenterDemoBack + lat * CenterDemoShift, away, 0.95f, new Vector3(-CenterDemoSide, 0.05f, CenterDemoAhead), new[] { 1.3f }, new[] { 1f }, null, null, true, tmpl, ballSrc, floorTop);
        var lane = bayRoot.Find("Lane"); var gunT = lane.Find("DemoGun"); var nz = gunT.Find("Nozzle");
        // 銃はふわふわではなく、まっすぐ前（少し上）へ向ける（MakeLane はふわふわへ向けるので向き直す）
        for (int it = 0; it < 20; it++) gunT.rotation = Quaternion.LookRotation((away + Vector3.up * CenterDemoUp).normalized, Vector3.up);
        Vector3 sdir = gunT.forward; sdir.y = 0; sdir.Normalize();
        MakeStripes(bayRoot, new Vector3(islandCenter.x, IslandTop + 0.012f, islandCenter.z), sdir, nz.position);
    }
    [MenuItem("FuwaCourse/れんしゅう/4 端を撃つの見本だけ作り直す")]
    public static void CenterDemoMenu()
    {
        var tut = GameObject.Find("FuwaCourse0").transform.Find("Tutorial"); var bay = tut.Find("Bay_Center");
        var old = bay.Find("Lane"); Vector3 away = old.forward; away.y = 0f; away.Normalize();
        var isl = bay.Find("Island").position; var floorTop = bay.Find("FloorTop");
        IslandTop = floorTop.position.y;
        Object.DestroyImmediate(old.gameObject); var st = bay.Find("DirStripes"); if (st) Object.DestroyImmediate(st.gameObject);
        var ball = Object.FindObjectsOfType<FuwaBall>(true).First(b => b.name == "FuwaBall");
        var tmpl = Object.FindObjectsOfType<FuwaBlower>(true).First(b => b.transform.parent == null && b.name == "FuwaBlower");
        CenterLane(bay, isl, away, tmpl, ball, floorTop);
        var lane = bay.Find("Lane"); bay.Find("DirStripes")?.SetSiblingIndex(lane.GetSiblingIndex() + 1);
        WireDemoShowNear();   // 見本のふわふわの尾・止まっている間に消す物（2026-11-24 てじゃ「見本のふわふわにもトレイル、出てるのと出てないのある」）
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(bay.gameObject.scene);
        // 着地点（本物と同じ計算）
        var nz = lane.Find("DemoGun/Nozzle"); var bs = lane.Find("BallStart");
        var land = SimDemoLanding(tmpl, ball, nz.position, nz.forward, bs.position, 1f, Vector3.zero, IslandTop);
        Vector3 off = land - new Vector3(isl.x, land.y, isl.z);
        Vector3 latL = Vector3.Cross(Vector3.up, away).normalized;
        Debug.Log($"[4の見本] 着地 島の中心から {off.magnitude:F2}m（前 {Vector3.Dot(off, away):F2}・右 {Vector3.Dot(off, latL):F2}）、ふわふわのはじめ 右 {Vector3.Dot(bs.position - new Vector3(isl.x, bs.position.y, isl.z), latL):F2}、{LastSimTime:F1}秒");
    }

    static void MakeLane(Transform parent, string name, Vector3 basePos, Vector3 d, float gunHeight, Vector3 ballOffset, float[] times, float[] charges, Vector3[] aimOffsets, float[] holds, bool showAimLine, FuwaBlower tmpl, FuwaBall ballSrc, Transform floorTop, float gunScale = 1f)
    {
        var lane = new GameObject(name).transform; lane.SetParent(parent, false);
        lane.position = new Vector3(basePos.x, IslandTop, basePos.z); lane.rotation = Quaternion.LookRotation(d);
        // 銃は台の棒なしで浮かせる（見えない誰かが持って撃っている見本。2026-10-08）
        var gun = new GameObject("DemoGun").transform; gun.SetParent(lane, false); gun.localPosition = new Vector3(0, gunHeight, 0);
        foreach (var cn in new[] { "Visual", "Nozzle" }) { var cp = Object.Instantiate(tmpl.transform.Find(cn).gameObject, gun, false); cp.name = cn; }
        foreach (var g in gun.GetComponentsInChildren<Renderer>(true)) if (g.name.StartsWith("GunGauge")) g.enabled = false;
        gun.localScale = Vector3.one * gunScale;   // 銃そのものを見せたい区画（空気ぎれ）は大きく
        var nozzle = gun.Find("Nozzle");
        var bs = new GameObject("BallStart").transform; bs.SetParent(lane, false);
        Vector3 lat = lane.right;
        bs.position = nozzle.position + lat * ballOffset.x + Vector3.up * ballOffset.y + d * ballOffset.z;
        var bt = new GameObject("DemoBall").transform; bt.SetParent(lane, false); bt.position = bs.position; bt.localScale = ballSrc.transform.localScale;
        bt.gameObject.AddComponent<MeshFilter>().sharedMesh = ballSrc.GetComponent<MeshFilter>().sharedMesh;
        var mr = bt.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterials = ballSrc.GetComponent<MeshRenderer>().sharedMaterials;
        var pe = Object.Instantiate(ballSrc.transform.Find("PopEffect").gameObject, lane, false); pe.name = "PopEffect"; pe.transform.localScale = Vector3.one;
        var snd = new GameObject("PopSfx"); snd.transform.SetParent(lane, false);
        var a = snd.AddComponent<AudioSource>(); a.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FuwaCourse/Audio/sfx_burst.wav"); a.playOnAwake = false; a.spatialBlend = 1f; a.volume = 0.5f; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 1f; a.maxDistance = 14f;
        snd.AddComponent<VRC.SDK3.Components.VRCSpatialAudioSource>();
        var ds = UdonSharpUndo.AddComponent<FuwaDemoStand>(lane.gameObject);
        SetU(ds, "tuning", tmpl); SetU(ds, "ballTuning", ballSrc); SetU(ds, "gun", gun); SetU(ds, "nozzle", nozzle); SetU(ds, "ball", bt); SetU(ds, "ballFur", mr);
        SetU(ds, "ballStart", bs); SetU(ds, "floor", floorTop); SetU(ds, "popEffect", pe.GetComponent<ParticleSystem>()); SetU(ds, "popSound", a);
        SetU(ds, "puffEffect", nozzle.Find("Puff").GetComponent<ParticleSystem>()); SetU(ds, "airRing", nozzle.Find("Puff/AirRing").GetComponent<ParticleSystem>());
        SetU(ds, "chargeParticles", nozzle.Find("ChargeParticles").GetComponent<ParticleSystem>()); SetU(ds, "fullBurst", nozzle.Find("FullBurst").GetComponent<ParticleSystem>());
        SetU(ds, "chargedSparkle", nozzle.Find("ChargedSparkle").GetComponent<ParticleSystem>()); SetU(ds, "chargeOrb", nozzle.Find("ChargeOrb"));
        SetU(ds, "puffSound", nozzle.GetComponent<AudioSource>()); SetU(ds, "puffBigSound", nozzle.Find("PuffBigSfx").GetComponent<AudioSource>());
        SetU(ds, "chargeSound", nozzle.Find("ChargeSfx").GetComponent<AudioSource>()); SetU(ds, "chargedSound", nozzle.Find("ChargedSfx").GetComponent<AudioSource>());
        SetU(ds, "pumpBulb", gun.Find("Visual/PumpBulb"));
        SetArr(ds, "shotTimes", times); SetArr(ds, "shotCharges", charges);
        SetArrV(ds, "shotAimOffsets", aimOffsets ?? new Vector3[times.Length]);
        // 満タンの弾は、満タンになってから少し間を置いて撃つ（最速だと「溜めて撃つ」感じが出ないので）
        if (holds == null) { holds = new float[times.Length]; for (int i = 0; i < holds.Length; i++) holds[i] = charges[i] >= 1f ? 0.4f : 0f; }
        SetArr(ds, "shotHolds", holds);
        SetUF(ds, "cycleLength", 4f);
        if (showAimLine)
        {
            var lgo = new GameObject("AimLine"); lgo.transform.SetParent(lane, false);
            var lr = lgo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true; lr.positionCount = 2; lr.widthMultiplier = 0.025f;
            lr.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
            lr.startColor = new Color(1f, 1f, 1f, 0.75f); lr.endColor = new Color(1f, 1f, 1f, 0f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.enabled = false;
            SetU(ds, "aimLine", lr);
        }
        // 銃の向きはここで決めて、実行中は動かさない（keepGunPose）。ねらう所（ふわふわの中心＋ずれ）へ、
        // 銃口が回りこむぶんも含めてぴったり向くまで向き直りをくり返す
        Vector3 off0 = (aimOffsets != null && aimOffsets.Length > 0) ? aimOffsets[0] : Vector3.zero;
        for (int it = 0; it < 30; it++)
        {
            Vector3 fw = (bs.position - nozzle.position).normalized;
            Vector3 rt = Vector3.Cross(Vector3.up, fw).normalized;
            Vector3 up2 = Vector3.Cross(fw, rt);
            Vector3 aimPt = bs.position + rt * off0.x + up2 * off0.y + fw * off0.z;
            gun.rotation = Quaternion.LookRotation((aimPt - nozzle.position).normalized, Vector3.up);
        }
        SetUB(ds, "keepGunPose", true);
        Sync(ds);
    }
}
