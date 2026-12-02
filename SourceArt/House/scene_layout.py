# Reads a Unity scene (YAML) and prints the world bounds of objects under the Level: rooms' floors,
# walls, doors, passages, stairs. ProBuilder meshes: bounds of m_Positions moved by the transform chain.
# usage: python -I scene_layout.py <scene.unity>
import re
import sys
import math

text = open(sys.argv[1], encoding='utf-8').read()
docs = re.split(r'\n--- ', text)
objs = {}
for d in docs:
    m = re.match(r'!u!(\d+) &(-?\d+)( stripped)?', d)
    if m:
        objs[m.group(2)] = (m.group(1), d, bool(m.group(3)))

go_name, go_comps, tr = {}, {}, {}
for fid, (cls, d, stripped) in objs.items():
    if cls == '1':
        n = re.search(r'm_Name: (.*)', d)
        go_name[fid] = n.group(1).strip() if n else '?'
        go_comps[fid] = re.findall(r'component: \{fileID: (-?\d+)\}', d)
    elif cls in ('4', '224') and not stripped:
        g = re.search(r'm_GameObject: \{fileID: (-?\d+)\}', d).group(1)
        f = re.search(r'm_Father: \{fileID: (-?\d+)\}', d).group(1)
        p = re.search(r'm_LocalPosition: \{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}', d)
        r = re.search(r'm_LocalRotation: \{x: ([^,]+), y: ([^,]+), z: ([^,]+), w: ([^}]+)\}', d)
        s = re.search(r'm_LocalScale: \{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}', d)
        tr[fid] = dict(go=g, father=f, pos=tuple(map(float, p.groups())), rot=tuple(map(float, r.groups())),
                       scale=tuple(map(float, s.groups())))

tr_of_go = {t['go']: fid for fid, t in tr.items()}


def qrot(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    # q * v * q^-1
    ix = w * vx + y * vz - z * vy
    iy = w * vy + z * vx - x * vz
    iz = w * vz + x * vy - y * vx
    iw = -x * vx - y * vy - z * vz
    return (ix * w + iw * -x + iy * -z - iz * -y,
            iy * w + iw * -y + iz * -x - ix * -z,
            iz * w + iw * -z + ix * -y - iy * -x)


def to_world(tfid, v):
    while tfid and tfid != '0' and tfid in tr:
        t = tr[tfid]
        v = tuple(v[i] * t['scale'][i] for i in range(3))
        v = qrot(t['rot'], v)
        v = tuple(v[i] + t['pos'][i] for i in range(3))
        tfid = t['father']
    return v


def path(tfid):
    names = []
    while tfid and tfid != '0' and tfid in tr:
        names.append(go_name.get(tr[tfid]['go'], '?'))
        tfid = tr[tfid]['father']
    return '/'.join(reversed(names))


def pb_bounds(gofid):
    for c in go_comps.get(gofid, []):
        if c in objs and objs[c][0] == '114' and 'm_Positions' in objs[c][1]:
            d = objs[c][1]
            block = d.split('m_Positions:')[1]
            pts = re.findall(r'- \{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}', block.split('m_Textures0')[0])
            if not pts:
                return None
            t = tr_of_go[gofid]
            w = [to_world(t, tuple(map(float, p))) for p in pts]
            mn = tuple(min(p[i] for p in w) for i in range(3))
            mx = tuple(max(p[i] for p in w) for i in range(3))
            return mn, mx
    return None


filt = sys.argv[2] if len(sys.argv) > 2 else ''
for gofid, name in go_name.items():
    t = tr_of_go.get(gofid)
    if not t:
        continue
    p = path(t)
    if (filt and filt not in p) or (not filt and not p.startswith("Level")):
        continue
    b = pb_bounds(gofid)
    wp = to_world(t, (0, 0, 0))
    if b:
        (x0, y0, z0), (x1, y1, z1) = b
        print(f'{p} | x {x0:.2f}..{x1:.2f} y {y0:.2f}..{y1:.2f} z {z0:.2f}..{z1:.2f}')
    else:
        print(f'{p} | pos ({wp[0]:.2f}, {wp[1]:.2f}, {wp[2]:.2f})')
