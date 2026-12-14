# スタートのキノコ（ベニテングタケ風、イボなし）。ふわふわが待っている所で、撃つとポヨンと揺れる。
# 傘はポヨン用に「傘の付け根（軸のてっぺん）」を原点にして作る（スクリプトが傘をつぶして揺らすので、付け根が軸から離れない）。
# 書き出し（Unity 座標、メートル）：
#   'StartCap'  … 傘（submesh0 = 赤い傘の表、submesh1 = 白いヒダ）。原点＝傘の付け根
#   'StartStem' … 軸（つば・根元のふくらみつき）。原点＝地面
# 使い方：Blenderで exec(open(r'...\Tools\start_mushroom.py', encoding='utf-8').read())
import json, math
OUT = globals().get('OUT', r'D:\UnityProject\FLUFF\Tools\start_mushroom.json')

SEG = 48                        # 傘（ヒダのすじ24本に合わせて48のまま。ヒダの外の輪と傘のふちの点をそろえる）
SSEG = 32                       # 軸（2026-11-22 軽量化 48→32）
CAP_R, CAP_H = 0.40, 0.30       # 傘の半径・高さ
STEM_TOP = 0.50                 # 軸のてっぺん（＝傘の付け根の高さ）

class M:
    def __init__(self, nsub=1): self.V = []; self.T = [[] for _ in range(nsub)]
    def v(self, p): self.V.append(tuple(p)); return len(self.V) - 1

def lathe(m, sub, prof, seg=SEG, wob=None, flip=False):
    # prof：[(半径, 高さ)] 上から下へ。外側を向いた面を作る（flip で内向き）
    rings = []
    for (r, y) in prof:
        ring = []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            rr = r * (1 + (wob(a, y) if wob else 0))
            ring.append(m.v((rr * math.cos(a), y, rr * math.sin(a))))
        rings.append(ring)
    for k in range(len(rings) - 1):
        A, B = rings[k], rings[k + 1]
        for i in range(seg):
            j = (i + 1) % seg
            q = (A[i], A[j], B[j], B[i])
            # Unity の表向き：外から見て時計回り
            if not flip: m.T[sub] += [q[0], q[1], q[2], q[0], q[2], q[3]]
            else: m.T[sub] += [q[0], q[2], q[1], q[0], q[3], q[2]]
    return rings

def cap_fan(m, sub, ring, center, flip=False):
    c = m.v(center)
    n = len(ring)
    for i in range(n):
        j = (i + 1) % n
        if not flip: m.T[sub] += [c, ring[i], ring[j]]
        else: m.T[sub] += [c, ring[j], ring[i]]

# ---- 傘：てっぺんからふちへ、丸いドーム→ふちは少し内側に巻きこむ ----
cap = M(2)
prof = []
N = 10                          # 傘の段（2026-11-22 軽量化 18→10、なめらかな丸なので足りる）
for k in range(N + 1):
    t = k / N                                  # 0=てっぺん 1=ふち
    ang = t * math.pi * 0.5
    r = CAP_R * math.sin(ang)
    y = 0.06 + CAP_H * math.cos(ang) ** 1.15   # 付け根より少し上から始まる丸み
    prof.append((r, y))
# ふちの巻きこみ：外→内へ少し下がる
prof += [(CAP_R * 0.985, 0.035), (CAP_R * 0.95, 0.02)]
wob = lambda a, y: 0.003 * math.sin(a * 5 + 0.7)   # ほぼきれいな丸
rings = lathe(cap, 0, prof, wob=wob)
cap_fan(cap, 0, rings[0], (0, prof[0][1], 0), flip=True)   # てっぺんのふた（上向き）
# ヒダ（2026-12-14 ふわふわキットで直した形をこっちにも。てじゃ「これFLUFF側にも適応しちゃいたいな」）：
#  前は半径方向にほんの少しゆがむだけのすじでほぼ見えなかった → メッシュの丸い波のひだ20本（1本を4分割、ぐるり80分割）。
#  高さ = 下面の高さ UnderY(r) − Wave × Depth(r)。Wave は 0=谷 1=山（山が下へ出る）、丸い波で頂点を共有してなめらかな陰影に。
#  ふちは傘の表のふちの48点と同じ位置の点を置き、いちばん外の輪（80点）と角度順のジッパーでつなぐ（すき間なし・T字頂点なし）。
#  谷を頂点の色で少し暗く（ひだの材質の「頂点の色をかける」をオンにして使う）。三角形は全部下向き。
GILL_N, GILL_DIV = 20, 4
GSEG = GILL_N * GILL_DIV
UNDER = [(0.0, 0.085), (0.05, 0.078), (0.09, 0.07), (0.20, 0.05), (0.30, 0.035), (0.38, 0.02)]
def under_y(r):
    for (r0, y0), (r1, y1) in zip(UNDER, UNDER[1:]):
        if r <= r1: return y0 + (y1 - y0) * (r - r0) / (r1 - r0)
    return UNDER[-1][1]
def sstep(t): t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)
def ilerp(a, b, x): return (x - a) / (b - a)
def depth(r): return max(0.0, min(0.020 * sstep(ilerp(0.372, 0.33, r)) * sstep(ilerp(0.075, 0.13, r)), under_y(r) - 0.0235))
cap.C = [None] * len(cap.V)
def gv(p, c):
    i = cap.v(p); cap.C.append(c); return i
def tri_down(a, b, c):
    A, B, Cc = cap.V[a], cap.V[b], cap.V[c]
    u = [B[k] - A[k] for k in range(3)]; w = [Cc[k] - A[k] for k in range(3)]
    ny = u[2] * w[0] - u[0] * w[2]          # Cross(b−a, c−a).y
    cap.T[1] += [a, b, c] if ny < 0 else [a, c, b]
GR = [0.365, 0.345, 0.32, 0.29, 0.26, 0.23, 0.20, 0.17, 0.14, 0.115, 0.095, 0.075, 0.055]
grings = []
for r in GR:
    ring = []
    for k in range(GSEG):
        a = 2 * math.pi * k / GSEG
        wave = 0.5 - 0.5 * math.cos(2 * math.pi * (k % GILL_DIV) / GILL_DIV)
        d = depth(r)
        rr = r * (1 + wob(a, 0))
        col = 1.0 + (0.88 - 1.0) * min(1.0, (1 - wave) * d / 0.020)
        ring.append(gv((rr * math.cos(a), under_y(r) - wave * d, rr * math.sin(a)), col))
    grings.append(ring)
for A, B in zip(grings, grings[1:]):
    for k in range(GSEG):
        j = (k + 1) % GSEG
        tri_down(A[k], A[j], B[j]); tri_down(A[k], B[j], B[k])
gc = gv((0, 0.085, 0), 1.0)
for k in range(GSEG): tri_down(gc, grings[-1][k], grings[-1][(k + 1) % GSEG])
# ふち：傘の表のいちばん下の輪（48点）と同じ位置の点 ↔ ひだのいちばん外の輪（80点）を角度順に
rim = [gv(cap.V[i], 1.0) for i in rings[-1]]
na, nb = len(rim), GSEG
ia = ib = 0
while ia < na or ib < nb:
    ta = (ia + 1) / na; tb = (ib + 1) / nb
    if ib >= nb or (ia < na and ta <= tb):
        tri_down(rim[ia % na], rim[(ia + 1) % na], grings[0][ib % nb]); ia += 1
    else:
        tri_down(rim[ia % na], grings[0][(ib + 1) % nb], grings[0][ib % nb]); ib += 1

# ---- 軸：根元のふくらみ → まっすぐ少し細く → つば（スカート）→ てっぺん ----
stem = M(1)
sprof = [(0.065, STEM_TOP + 0.08), (0.068, STEM_TOP), (0.072, 0.42), (0.075, 0.30), (0.082, 0.16),
         (0.11, 0.08), (0.125, 0.045), (0.115, 0.015), (0.09, 0.0)]
srings = lathe(stem, 0, sprof, seg=SSEG, wob=lambda a, y: 0.03 * math.sin(a * 3 + 1.2) * (1 if y < 0.1 else 0.3))
cap_fan(stem, 0, srings[0], (0, STEM_TOP + 0.08, 0), flip=True)
# つば（2026-11-18 てじゃ「スタートのキノコはこのかたちのままでいいけど、ツバだけ良くしたい」）：
#  前は付け根から横に張り出す短いえり。大きいキノコと同じく、付け根は軸にぴったり → 下へ垂れながら広がる うすい膜、すそは横にも上下にも波うつ
def lathe_y(m, sub, prof, seg=SEG, flip=False):
    # prof：[(半径, 高さ, 波の効き)]。すそほど波（半径と高さ）が強い
    rings = []
    for (r, y, w) in prof:
        ring = []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            rr = r * (1 + w * (0.07 * math.sin(a * 7 + 0.3) + 0.03 * math.sin(a * 11 + 1.1)))
            yy = y + w * 0.012 * math.sin(a * 5 + 0.8)
            ring.append(m.v((rr * math.cos(a), yy, rr * math.sin(a))))
        rings.append(ring)
    for k in range(len(rings) - 1):
        A, B = rings[k], rings[k + 1]
        for i in range(seg):
            j = (i + 1) % seg
            q = (A[i], A[j], B[j], B[i])
            if not flip: m.T[sub] += [q[0], q[1], q[2], q[0], q[2], q[3]]
            else: m.T[sub] += [q[0], q[2], q[1], q[0], q[3], q[2]]
    return rings
skirt = [(0.071, 0.418, 0.0), (0.075, 0.405, 0.05), (0.083, 0.385, 0.25), (0.094, 0.36, 0.5), (0.106, 0.333, 0.75), (0.117, 0.31, 0.9), (0.124, 0.295, 1.0)]
so = lathe_y(stem, 0, skirt, seg=SSEG * 2)   # つばの波（7・11周期）は64で足りる（前は96）
skirt_in = [(r - 0.005, y - 0.003, w) for r, y, w in skirt]
si = lathe_y(stem, 0, skirt_in, seg=SSEG * 2, flip=True)
# すその厚み（外と内のいちばん下の輪をつなぐ）
# 2026-12-14 キットで直した分：前は帯が全部内向きで、下や外から見ると裏になって「すそが閉じてない」ように見えた
#  → 帯専用の頂点にして、外・下向きに並べ直す
A = [stem.v(stem.V[i]) for i in so[-1]]; B = [stem.v(stem.V[i]) for i in si[-1]]
for i in range(len(A)):
    j = (i + 1) % len(A)
    stem.T[0] += [A[i], B[j], B[i], A[i], A[j], B[j]]
# 軸の底のふた（2026-12-14 キットで直した分：y=0 の輪が開いていた）。頂点を分けて下向き
bot = [stem.v(stem.V[i]) for i in srings[-1]]
cap_fan(stem, 0, bot, (0, 0.0, 0), flip=False)

def shift(m, dy):
    m.V = [(x, y + dy, z) for x, y, z in m.V]

out = {'StartCap': {'v': cap.V, 't': cap.T, 'c': [1.0 if c is None else c for c in cap.C]}, 'StartStem': {'v': stem.V, 't': stem.T}}
json.dump(out, open(OUT, 'w'))

try:
    import bpy
    coll = bpy.data.collections.get('StartMush') or bpy.data.collections.new('StartMush')
    if coll.name not in bpy.context.scene.collection.children: bpy.context.scene.collection.children.link(coll)
    for o in list(coll.objects): bpy.data.objects.remove(o)
    for name, d, dy in (('StartCap', out['StartCap'], STEM_TOP), ('StartStem', out['StartStem'], 0)):
        faces = []
        for sub in d['t']:
            for i in range(0, len(sub), 3): faces.append((sub[i], sub[i + 2], sub[i + 1]))
        me = bpy.data.meshes.new(name); me.from_pydata([(p[0], p[2], p[1] + dy) for p in d['v']], [], faces); me.update()
        o = bpy.data.objects.new(name, me); coll.objects.link(o); o.location = (400, 400, 0)
except ImportError:
    pass
print({k: (len(v['v']), [len(s) // 3 for s in v['t']]) for k, v in out.items()})
