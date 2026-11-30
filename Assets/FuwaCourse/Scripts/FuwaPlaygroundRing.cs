using UdonSharp;
using UnityEngine;

// みんなでひろばのゴール風リング（2026-10-12 てじゃ「ゴール風リング、通ると光って花火が上がる」）。
// ふわふわ（FuwaSharedBall）がリングの穴（薄いトリガー）をくぐると、リングが光って花火。それぞれの画面で（玉は全員の画面で同じように動くので、ほぼ同時に上がる）。
// 扇風機と同じく持って動かせて、手を離すとその場に止まる（VRCObjectSync。同期する変数はないので None）
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FuwaPlaygroundRing : UdonSharpBehaviour
{
    public Renderer ring;
    public ParticleSystem[] fireworks;
    [Tooltip("上げる前に向きをまっすぐ上に戻す物（花火の親）")]
    public Transform fxUpright;
    public AudioSource sfx;
    [Tooltip("光らせる強さ（リングのマテリアルの _Glow。コースのゴールリング FuwaCourse/GoalRing と同じ）")]
    public float glowMax = 1f;
    public float glowSeconds = 1.2f;
    public float cooldown = 1.5f;

    private float _last = -10f;
    private Material _mat;
    private float _baseGlow;

    // 2026-11-16 てじゃ「ゴールリングがもてなくなってる」：床に置いた形のまま持てるように。離したら真下の床に平ら（穴が上）に置く
    public LayerMask groundMask = 1 | (1 << 11);
    public float groundOffset = 0.06f;

    // 2026-11-19 てじゃ「おもちゃゴールリング、前みたいに空中にもおけるように」：床から airHeight より高い所で離したら、その場（持っていた向きのまま）に浮かせる。低い所なら今まで通り床に平らに置く
    [Tooltip("床からこれより高い所で離したら、その場に浮かせる(m)")]
    public float airHeight = 0.5f;

    public override void OnDrop()
    {
        {
            RaycastHit hg;
            bool near = Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, out hg, airHeight + 0.1f, groundMask, QueryTriggerInteraction.Ignore);
            if (!near) return;   // 空中：そのまま
        }
        Vector3 d = transform.up; d.y = 0f;
        if (d.sqrMagnitude < 0.001f) { d = transform.forward; d.y = 0f; }
        if (d.sqrMagnitude < 0.001f) d = Vector3.forward;
        Vector3 p = transform.position;
        RaycastHit h;
        if (Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out h, 6f, groundMask, QueryTriggerInteraction.Ignore)) p.y = h.point.y + groundOffset;
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(Vector3.up, d.normalized));
    }

    // 2026-11-30 てじゃ「あそびばのおもちゃのリングのインタラクトする場所もなんか変な感じ」：
    //  くぐる判定の見えない四角い箱（1.6m四方・リングの上18〜52cm）が、持つときにさわる所も兼ねていて、何もない所で手が反応していた。
    //  → さわる所はリングの形に並べた小さい箱（子の Grab、穴はさわれない）。くぐる判定は箱をやめて、ふわふわの位置をここで見る
    [Tooltip("ふわふわ（spawner.balls）の位置を見て、くぐったかを調べる")]
    public FuwaPlaygroundSpawner spawner;
    [Tooltip("くぐった判定の穴の半径(m)。リングの内側 0.765")]
    public float holeRadius = 0.8f;
    [Tooltip("判定の高さ（リングの面から穴の向き(上)へ）。前の箱と同じ 0.175〜0.525 を少し広げた")]
    public float zMin = 0.1f, zMax = 0.55f;
    private bool[] _inside;
    private Vector3[] _prev;
    private bool[] _valid;

    private void Start()
    {
        if (ring != null) { _mat = ring.material; _baseGlow = _mat.GetFloat("_Glow"); }
    }

    private void FixedUpdate()
    {
        if (spawner == null) return;
        FuwaSharedBall[] balls = spawner.balls;
        if (balls == null) return;
        if (_inside == null || _inside.Length != balls.Length) { _inside = new bool[balls.Length]; _prev = new Vector3[balls.Length]; _valid = new bool[balls.Length]; }
        float zMid = (zMin + zMax) * 0.5f;
        for (int i = 0; i < balls.Length; i++)
        {
            FuwaSharedBall b = balls[i];
            if (b == null || !b.IsFlying()) { _inside[i] = false; _valid[i] = false; continue; }
            Vector3 p = transform.InverseTransformPoint(b.transform.position);   // z ＝ 穴の向き
            bool inR = p.x * p.x + p.y * p.y < holeRadius * holeRadius;
            bool inside = inR && p.z > zMin && p.z < zMax;
            bool hit = inside && !_inside[i];
            // 速くて1回で判定の高さを飛びこえた時：前の位置と今の位置の間で、まん中の面を穴の中で通ったか
            if (!hit && _valid[i] && !inside && !_inside[i] && (_prev[i].z - zMid) * (p.z - zMid) < 0f)
            {
                float t = (zMid - _prev[i].z) / (p.z - _prev[i].z);
                Vector3 c = Vector3.Lerp(_prev[i], p, t);
                hit = c.x * c.x + c.y * c.y < holeRadius * holeRadius;
            }
            _inside[i] = inside; _prev[i] = p; _valid[i] = true;
            if (hit) Fire();
        }
    }

    private void Fire()
    {
        if (Time.time - _last < cooldown) return;
        _last = Time.time;
        // 2026-11-27 てじゃ「打ち上がる方向はリングの向き関係なく上固定に」：花火の向きを毎回まっすぐ上に戻してから上げる
        if (fxUpright != null) fxUpright.rotation = Quaternion.identity;
        if (fireworks != null) foreach (ParticleSystem p in fireworks) if (p != null) { p.Clear(true); p.Play(true); }
        if (sfx != null && sfx.clip != null) sfx.PlayOneShot(sfx.clip);
    }

    private void Update()
    {
        if (_mat == null) return;
        float t = (Time.time - _last) / glowSeconds;
        if (t > 1.2f) return;
        float k = t < 0f || t > 1f ? 0f : Mathf.Sin(t * Mathf.PI) * (0.6f + 0.4f * Mathf.Cos(t * 30f));
        _mat.SetFloat("_Glow", Mathf.Lerp(_baseGlow, glowMax, k));
    }
}
