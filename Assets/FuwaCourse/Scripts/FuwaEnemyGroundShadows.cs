using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

// まもの（FuwaEnemy・FuwaMama・FuwaDemoMonster）の足元のうそ影を「地面のシェーダー自身」に描かせる（PCだけ）。
// 2026-12-02 てじゃ「まものの影は確かにきになるね」：今までの箱のデカール（FuwaEnemyShadows が作る Shadow、深度頼み）はアバターや靴に乗り、段差で欠けた。
// プレイヤー・ふわふわ（FuwaPlayerShadows・FuwaSharedBallShadows）と同じく、毎フレーム真下の地面の位置・半径・濃さを _UdonFuwaEB/_UdonFuwaEQ で渡す
// （FuwaPlayerBlob.cginc。色・ぼかしはふわふわと同じ _UdonFuwaBBColor/_UdonFuwaBBParam）。
// スマホ・Quest は今までの箱のまま（ここは何もしない）。PC では箱を消す。
// 影を出さない時：見た目が消えている（倒された・巣にかくれてる・エリアが隠れてる）、自分から遠い、巣の床の下にもぐりかけ（床が見た目より上にある）
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FuwaEnemyGroundShadows : UdonSharpBehaviour
{
    [Tooltip("影をつける見た目（今までの箱 Shadow の親）")]
    public Transform[] bodies;
    [Tooltip("bodies と同じ順の今までの箱（スマホ・Quest用。PCでは消す）")]
    public Renderer[] boxes;
    [Tooltip("影の直径(m)")]
    public float[] sizes;
    [Tooltip("じっとしている時の、見た目の位置から地面までの高さ(m)。地面がこの半分より上に来たら床の下にもぐりかけ＝影なし。0.1 未満なら見ない（ママ）")]
    public float[] restGaps;

    public LayerMask groundMask = (1 << 0) | (1 << 11);
    [Tooltip("見た目の位置のこれだけ上から真下へ線を飛ばす(m)。まものの当たりはトリガーなので当たらない。ママは当たりの中から飛ぶので当たらない")]
    public float rayUp = 0.35f;
    public float maxDistance = 8f;
    [Tooltip("地面にいる時の濃さ")]
    public float nearAlpha = 0.85f;   // 箱（0.6）と同じくらいの暗さ。地面の色に混ぜてから光を当てるので、同じ値だと薄く見えた
    [Tooltip("farHeight 跳ねた時の濃さ・大きさの倍率")]
    public float farAlpha = 0.4f;
    public float farSizeK = 1.3f;
    public float farHeight = 3f;
    [Tooltip("自分からこれより遠いまものの影は出さない(m)。手前 viewFade m で薄くする")]
    public float maxView = 40f;
    public float viewFade = 5f;

    private Vector4[] _eb = new Vector4[16];
    private Vector4[] _eq = new Vector4[16];
    private int _idEB, _idEQ, _idEBCount;
    private bool _recv = true;

    private void Start()
    {
#if UNITY_ANDROID || UNITY_IOS
        _recv = false;
#endif
        if (!_recv) { enabled = false; return; }
        _idEB = VRCShader.PropertyToID("_UdonFuwaEB");
        _idEQ = VRCShader.PropertyToID("_UdonFuwaEQ");
        _idEBCount = VRCShader.PropertyToID("_UdonFuwaEBCount");
        if (boxes != null) for (int i = 0; i < boxes.Length; i++) if (boxes[i] != null) boxes[i].enabled = false;
        VRCShader.SetGlobalVectorArray(_idEB, _eb);
        VRCShader.SetGlobalVectorArray(_idEQ, _eq);
        VRCShader.SetGlobalFloat(_idEBCount, 0f);
    }

    private void LateUpdate()
    {
        if (bodies == null) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        Vector3 me = lp != null ? lp.GetPosition() : Vector3.zero;
        int c = 0;
        for (int i = 0; i < bodies.Length && c < 16; i++) if (UpdateOne(i, c, me)) c++;
        VRCShader.SetGlobalVectorArray(_idEB, _eb);
        VRCShader.SetGlobalVectorArray(_idEQ, _eq);
        VRCShader.SetGlobalFloat(_idEBCount, c);
    }

    private bool UpdateOne(int i, int slot, Vector3 me)
    {
        Transform t = bodies[i];
        if (t == null || !t.gameObject.activeInHierarchy) return false;
        Vector3 p = t.position;
        float dx = p.x - me.x, dz = p.z - me.z;
        float dist = Mathf.Sqrt(dx * dx + dz * dz + (p.y - me.y) * (p.y - me.y));
        if (dist > maxView) return false;
        RaycastHit hit;
        if (!Physics.Raycast(p + Vector3.up * rayUp, Vector3.down, out hit, maxDistance + rayUp, groundMask, QueryTriggerInteraction.Ignore)) return false;
        float gap = restGaps != null && i < restGaps.Length ? restGaps[i] : 0f;
        // 巣の床の下にもぐりかけ：床（＝線が当たった所）が見た目のすぐ下より上にある
        if (gap >= 0.1f && hit.point.y > p.y - gap * 0.5f) return false;
        float h = Mathf.Clamp01(Mathf.Max(0f, p.y - gap - hit.point.y) / Mathf.Max(0.01f, farHeight));
        float size = (sizes != null && i < sizes.Length ? sizes[i] : 0.55f) * Mathf.Lerp(1f, farSizeK, h);
        float a = Mathf.Lerp(nearAlpha, farAlpha, h) * Mathf.Clamp01((maxView - dist) / Mathf.Max(0.01f, viewFade));
        if (a <= 0.001f) return false;
        _eb[slot] = new Vector4(hit.point.x, hit.point.y, hit.point.z, size * 0.5f);
        _eq[slot] = new Vector4(0f, 1f, 1f, a);
        return true;
    }
}
