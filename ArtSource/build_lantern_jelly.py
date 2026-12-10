# Builds the Lantern Jelly (8-frame pulse) in the current Blender scene and renders its sprites.
# Run inside Blender 4.3+:  exec(open(r"<repo>/ArtSource/build_lantern_jelly.py").read()); build(); render_all(r"<repo>")
# 1 Blender unit = 1 Unity unit. Front view: camera looks along +Y, X right, Z up. Frame = 5.12 x 5.12 units = 512 px.
# Every animated mesh has one shape key per frame (f1..f8, stepped), so frames stay hand-editable in the .blend.
import bpy, bmesh, os
from math import sin, cos, pi, radians
from mathutils import Vector, Matrix

N = 8
FRAME_UNITS = 5.12
RES = 512
OUTLINE = 0.095

# ---- palette (sRGB hex) ----
OUTLINE_C, SHADOW, BASE, LIGHT, RIM = "1c0823", "c01273", "ff2f8f", "ff6fb3", "ffd0e8"
INNER, INNER_RIM = "4a0c46", "8a1868"
EYE, PUPIL, CORE, CORE_HOT = "fff3d6", "1c0823", "ff9ad6", "fff0fa"


# ---- motion ----
def squeeze(t):  # 0 relaxed .. 1 contracted; quick squeeze, slow release
    t %= 1.0
    tau = 0.36
    w = 0.5 * t / tau if t < tau else 0.5 + 0.5 * (t - tau) / (1 - tau)
    return 0.5 - 0.5 * cos(2 * pi * w)

def bob(t):  # the body rises just after each squeeze
    return 0.13 * (squeeze(t - 0.12) - 0.5)

def lerp(a, b, k): return a + (b - a) * k


# ---- helpers ----
def srgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1.0]

def new_mat(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    return m, nt, nt.nodes.new("ShaderNodeOutputMaterial")

def flat_mat(name, hexcol, cull=False):
    m, nt, out = new_mat(name)
    e = nt.nodes.new("ShaderNodeEmission")
    e.inputs[0].default_value = srgb(hexcol)
    nt.links.new(e.outputs[0], out.inputs[0])
    m.use_backface_culling = cull
    return m

# Flat 3-tone cel shading from the normal (no lights needed), plus a bright rim just inside the silhouette
def toon_mat(name, shadow, base, light, rim, rim_at, lo=0.0, hi=0.80, ldir=(-0.45, -0.55, 0.75)):
    m, nt, out = new_mat(name)
    n, l = nt.nodes.new, nt.links.new
    geo = n("ShaderNodeNewGeometry")
    dot = n("ShaderNodeVectorMath"); dot.operation = "DOT_PRODUCT"
    dot.inputs[1].default_value = Vector(ldir).normalized()
    l(geo.outputs["Normal"], dot.inputs[0])
    mr = n("ShaderNodeMapRange")
    mr.inputs[1].default_value, mr.inputs[2].default_value = -1, 1
    l(dot.outputs["Value"], mr.inputs[0])
    ramp = n("ShaderNodeValToRGB"); cr = ramp.color_ramp; cr.interpolation = "CONSTANT"
    cr.elements[0].position, cr.elements[0].color = 0.0, srgb(shadow)
    cr.elements[1].position, cr.elements[1].color = (lo + 1) / 2, srgb(base)
    e3 = cr.elements.new((hi + 1) / 2); e3.color = srgb(light)
    l(mr.outputs[0], ramp.inputs[0])
    face = n("ShaderNodeVectorMath"); face.operation = "DOT_PRODUCT"
    face.inputs[1].default_value = (0, -1, 0)
    l(geo.outputs["Normal"], face.inputs[0])
    lt = n("ShaderNodeMath"); lt.operation = "LESS_THAN"; lt.inputs[1].default_value = rim_at
    l(face.outputs["Value"], lt.inputs[0])
    mix = n("ShaderNodeMix"); mix.data_type = "RGBA"
    fac = next(s for s in mix.inputs if s.name == "Factor" and s.type == "VALUE")
    cols = [s for s in mix.inputs if s.type == "RGBA"]
    cols[1].default_value = srgb(rim)
    l(lt.outputs[0], fac); l(ramp.outputs[0], cols[0])
    em = n("ShaderNodeEmission")
    l(next(s for s in mix.outputs if s.type == "RGBA"), em.inputs[0])
    l(em.outputs[0], out.inputs[0])
    return m

def mesh_obj(name, frames, faces, mats, face_mats=None, smooth=True, outline=True, glow=False):
    """frames: list of N vertex lists (or 1 for a static mesh)"""
    me = bpy.data.meshes.new(name)
    me.from_pydata(frames[0], [], faces)
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces) if outline else None
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me)
    COL.objects.link(ob)
    for mt in mats: me.materials.append(mt)
    for i, p in enumerate(me.polygons):
        p.use_smooth = smooth
        if face_mats: p.material_index = face_mats[i]
    if len(frames) > 1:
        ob.shape_key_add(name="Basis")
        for f, verts in enumerate(frames):
            k = ob.shape_key_add(name=f"f{f + 1}")
            for i, v in enumerate(verts): k.data[i].co = v
            for g in range(N):
                k.value = 1.0 if g == f else 0.0
                k.keyframe_insert("value", frame=g + 1)
        step_keys(me.shape_keys)
    if outline:
        me.materials.append(M["outline"])
        so = ob.modifiers.new("Outline", "SOLIDIFY")
        so.thickness, so.offset, so.use_flip_normals = OUTLINE, 1.0, True
        so.use_rim = False
        so.material_offset = len(me.materials) - 1
    ob["glow"] = glow
    return ob

def step_keys(idb):
    if idb.animation_data and idb.animation_data.action:
        for fc in idb.animation_data.action.fcurves:
            for kp in fc.keyframe_points: kp.interpolation = "CONSTANT"


# ---- bell ----
SEG, TILT = 96, radians(10)
BELL_Z = 0.02  # height of the rim

DOME, LIP, UNDER = 30, 9, 8

def bell_profile(k):
    W, H = lerp(1.95, 1.62, k), lerp(2.02, 2.36, k)
    flare = lerp(0.10, -0.20, k)         # rim flares when relaxed, tucks in when squeezed
    pts = []
    for i in range(DOME):                # dome, top -> rim
        u = i / (DOME - 1)
        a = u * pi / 2
        pts.append((W * sin(a) ** 0.92 + flare * u ** 3, H * max(cos(a), 0) ** 0.80, 0))
    r0 = pts[-1][0]
    for i in range(1, LIP + 1):          # fat rolled lip
        a = pi * i / LIP
        pts.append((r0 - 0.15 + 0.15 * cos(a), -0.17 * sin(a), 0))
    r1 = pts[-1][0]
    for i in range(1, UNDER):            # dark underside
        u = i / (UNDER - 1)
        pts.append((r1 * (1 - u) + 0.001, 0.65 * sin(u * pi / 2), 1))
    return pts

def bell_frame(f):
    t = f / N
    prof = bell_profile(squeeze(t))
    rot, verts = Matrix.Rotation(-TILT, 3, "X"), []
    n = len(prof)
    for j in range(SEG):
        th = 2 * pi * j / SEG
        for i, (r, z, _) in enumerate(prof):
            if i < DOME + LIP:           # scalloped skirt, fading out up the dome and toward the sides
                z -= 0.085 * cos(9 * (th + pi / 2)) * abs(sin(th)) ** 0.7 * min(1, i / (DOME - 1)) ** 4
            v = rot @ Vector((r * cos(th), r * sin(th), z))
            verts.append((v.x, v.y, v.z + BELL_Z + bob(t)))
    return verts, prof

def build_bell():
    frames = [bell_frame(f)[0] for f in range(N)]
    prof = bell_profile(0); n = len(prof)
    faces, fm = [], []
    for j in range(SEG):
        a, b = j * n, ((j + 1) % SEG) * n
        for i in range(n - 1):
            faces.append((a + i, a + i + 1, b + i + 1, b + i))
            fm.append(1 if prof[i + 1][2] else 0)
    return mesh_obj("Bell", frames, faces, [M["body"], M["inner"]], fm)


# ---- tentacles ----
def tentacle_frames(x0, length, rad, y, phase):
    S, R, frames = 24, 20, []
    for f in range(N):
        t, side = f / N, (1 if x0 > 0 else -1)
        path = []
        for i in range(S + 1):
            s = i / S
            k = squeeze(t - 0.10 - 0.42 * s - phase)     # the squeeze travels down the arm
            spread = lerp(0.62, -0.22, k) * s ** 1.15
            wave = 0.26 * sin(2 * pi * (t - 0.75 * s - phase)) * s
            curl = 0.22 * s ** 3
            x = lerp(x0, x0 * 0.86, squeeze(t)) + side * (spread + wave + curl)
            L = length * lerp(0.95, 1.04, squeeze(t - 0.3))
            path.append(Vector((x, y, BELL_Z + 0.30 + bob(t - 0.05) - s * (L + 0.30))))
        verts = []
        tip_r = rad * 0.56
        tan_tip = (path[-1] - path[-2]).normalized()
        for i, p in enumerate(path):
            tan = (path[min(i + 1, S)] - path[max(i - 1, 0)]).normalized()
            rings = [(p, rad + (tip_r - rad) * (i / S))]
            if i == S:                                     # half-sphere cap
                rings += [(p + tan_tip * (tip_r * sin(c)), max(0.004, tip_r * cos(c))) for c in (radians(d) for d in range(10, 91, 10))]
            nx = tan.cross(Vector((0, 1, 0))).normalized()
            for pos, r in rings:
                for q in range(R):
                    a = 2 * pi * q / R
                    verts.append(tuple(pos + nx * (r * cos(a)) + Vector((0, 1, 0)) * (r * sin(a))))
        frames.append(verts)
    faces = [(i * R + q, i * R + (q + 1) % R, (i + 1) * R + (q + 1) % R, (i + 1) * R + q) for i in range(S + 9) for q in range(R)]
    faces.append(tuple((S + 9) * R + q for q in range(R)))
    faces.append(tuple(reversed(range(R))))
    return frames, faces

def build_tentacles():
    for name, x0, L, rad, y, ph in (("Outer", 1.16, 1.62, 0.31, 0.10, 0.06), ("Inner", 0.50, 2.02, 0.33, 0.75, 0.0)):
        for side in (-1, 1):
            fr, fa = tentacle_frames(side * x0, L, rad, y, ph)
            mesh_obj(f"Tentacle{name}{'L' if side < 0 else 'R'}", fr, fa, [M["arm" if name == "Outer" else "arm_back"]])


# ---- lantern core ----
CORE_POS = Vector((0, -0.9, -0.25))

def disc(cx, cz, rx, rz, y, n=48):
    return [(cx + rx * cos(2 * pi * i / n), y, cz + rz * sin(2 * pi * i / n)) for i in range(n)]

def build_core():
    sizes = [lerp(0.46, 0.54, squeeze(f / N - 0.15)) for f in range(N)]
    for name, mul, mat, glow, y in (("CoreOutline", 1.0, "outline", False, 0.02), ("CoreGlass", 0.0, "core", True, 0.0), ("CoreHot", -0.0, "corehot", True, -0.02)):
        grow = {"CoreOutline": OUTLINE, "CoreGlass": 0.0, "CoreHot": 0.0}[name]
        sc = 0.60 if name == "CoreHot" else 1.0
        fr = [disc(0, CORE_POS.z + bob(f / N - 0.06), (sizes[f] + grow) * sc, (sizes[f] + grow) * sc, CORE_POS.y + y) for f in range(N)]
        mesh_obj(name, fr, [tuple(range(48))], [M[mat]], outline=False, glow=glow)


# ---- face ----
def clip_poly(pts, p, nrm):
    """keep the side of the line through p where dot(q-p, nrm) <= 0  (x,z)"""
    out = []
    d = [(q[0] - p[0]) * nrm[0] + (q[1] - p[1]) * nrm[1] for q in pts]
    for i in range(len(pts)):
        j = (i + 1) % len(pts)
        if d[i] <= 0: out.append(pts[i])
        if (d[i] <= 0) != (d[j] <= 0):
            u = d[i] / (d[i] - d[j])
            out.append((lerp(pts[i][0], pts[j][0], u), lerp(pts[i][1], pts[j][1], u)))
    return out

EYE_X, EYE_Z, EYE_RX, EYE_RZ = 0.68, 0.80, 0.47, 0.53

def build_face():
    root = bpy.data.objects.new("Face", None); COL.objects.link(root)
    for f in range(N):
        t = f / N; k = squeeze(t)
        root.location = (0, 0, bob(t) + BELL_Z + 0.16 * k)
        root.scale = (lerp(1.0, 0.90, k), 1, lerp(1.0, 1.05, k))
        root.keyframe_insert("location", frame=f + 1); root.keyframe_insert("scale", frame=f + 1)
    step_keys(root)
    for side in (-1, 1):
        s = "L" if side < 0 else "R"
        slope = radians(22)                                     # angry lid: low at the nose, high outside
        def eye(g, lid_up):
            e = [(side * EYE_X + (EYE_RX + g) * cos(2 * pi * i / 64), EYE_Z + (EYE_RZ + g) * sin(2 * pi * i / 64)) for i in range(64)]
            nrm = (-side * sin(slope), cos(slope))
            return clip_poly(e, (side * EYE_X, EYE_Z + lid_up), nrm)
        def add(name, pts, y, mat, glow=False):
            ob = mesh_obj(name + s, [[(x, y, z) for x, z in pts]], [tuple(range(len(pts)))], [M[mat]], outline=False, glow=glow)
            ob.parent = root
        add("EyeRing", eye(0.085, 0.30), -3.00, "outline")      # dark socket + heavy brow
        add("Eye", eye(0.0, 0.14), -3.02, "eye", True)
        px, pz = side * (EYE_X - 0.10), EYE_Z - 0.10
        pupil = clip_poly([(px + 0.235 * cos(2 * pi * i / 40), pz + 0.32 * sin(2 * pi * i / 40)) for i in range(40)],
                          (side * EYE_X, EYE_Z + 0.14), (-side * sin(slope), cos(slope)))
        add("Pupil", pupil, -3.04, "pupil")
        add("Glint", [(px - 0.06 + 0.095 * cos(2 * pi * i / 24), pz + 0.08 + 0.095 * sin(2 * pi * i / 24)) for i in range(24)], -3.06, "eye", True)

def build_spots():
    root = bpy.data.objects.new("Spots", None); COL.objects.link(root)
    for f in range(N):
        t = f / N; k = squeeze(t)
        root.location = (0, 0, bob(t) + BELL_Z); root.scale = (lerp(1, 0.88, k), 1, lerp(1, 1.14, k))
        root.keyframe_insert("location", frame=f + 1); root.keyframe_insert("scale", frame=f + 1)
    step_keys(root)
    for i, (x, z, r) in enumerate(((0.62, 1.52, 0.16), (0.34, 1.73, 0.10))):
        ob = mesh_obj(f"Spot{i}", [disc(x, z, r, r * 0.82, -2.9)], [tuple(range(48))], [M["spot"]], outline=False)
        ob.parent = root


def build():
    global COL, M
    for ob in list(bpy.data.objects): bpy.data.objects.remove(ob)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.actions):
        for x in list(coll): coll.remove(x)
    for c in list(bpy.data.collections): bpy.data.collections.remove(c)
    sc = bpy.context.scene
    COL = bpy.data.collections.new("LanternJelly"); sc.collection.children.link(COL)
    M = {
        "outline": flat_mat("Outline", OUTLINE_C, cull=True),
        "body": toon_mat("Body", SHADOW, BASE, LIGHT, RIM, 0.31, lo=-0.02, hi=0.90),
        "arm": toon_mat("Arm", SHADOW, BASE, LIGHT, RIM, 0.68, lo=0.22, hi=1.1),
        "arm_back": toon_mat("ArmBack", "8f0d60", SHADOW, BASE, "ff8fc6", 0.68, lo=0.22, hi=1.1),
        "inner": toon_mat("Inner", INNER, INNER, INNER, INNER_RIM, -0.9),
        "eye": flat_mat("Eye", EYE), "pupil": flat_mat("Pupil", PUPIL),
        "core": flat_mat("Core", CORE), "corehot": flat_mat("CoreHot", CORE_HOT), "spot": flat_mat("Spot", LIGHT),
    }
    build_bell(); build_tentacles(); build_core(); build_face(); build_spots()
    for ob in COL.objects:      # flat cards must show whichever way their polygon winds
        if ob.type == "MESH" and not ob.modifiers:
            for i, mt in enumerate(ob.data.materials):
                if mt == M["outline"]: ob.data.materials[i] = M["pupil"]
    cam = bpy.data.cameras.new("SpriteCam"); cam.type = "ORTHO"; cam.ortho_scale = FRAME_UNITS
    co = bpy.data.objects.new("SpriteCam", cam); sc.collection.objects.link(co)
    co.location, co.rotation_euler = (0, -12, 0.09), (pi / 2, 0, 0)
    sc.camera = co
    sc.frame_start, sc.frame_end, sc.render.fps = 1, N, 10
    sc.render.resolution_x = sc.render.resolution_y = RES
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.view_settings.view_transform = "Standard"   # exact palette colors, no filmic curve
    sc.view_settings.look = "None"
    sc.render.dither_intensity = 0
    try: sc.eevee.taa_render_samples = 64
    except AttributeError: pass
    sc.frame_set(1)


def render_all(repo, folder="Assets/Art/Juice/Enemies/LanternJelly"):
    sc, col = bpy.context.scene, bpy.data.collections["LanternJelly"]
    out = os.path.join(repo, folder); os.makedirs(out, exist_ok=True)
    meshes = [o for o in col.objects if o.type == "MESH"]
    original = [(o, [m for m in o.data.materials]) for o in meshes]
    white, white_shell = flat_mat("_white", "ffffff"), flat_mat("_white_shell", "ffffff", cull=True)
    hold, nt, o = new_mat("_hold")
    nt.links.new(nt.nodes.new("ShaderNodeHoldout").outputs[0], o.inputs[0])

    def run(tag, pick=None, outlines=True):
        """pick(object, is_outline_shell) -> replacement material, or None to keep the original"""
        for ob, mats in original:
            for mod in ob.modifiers: mod.show_render = outlines
            for i, mt in enumerate(mats):
                ob.data.materials[i] = (pick and pick(ob, bool(ob.modifiers) and i == len(mats) - 1)) or mt
        for f in range(1, N + 1):
            sc.frame_set(f)
            sc.render.filepath = os.path.join(out, f"LanternJelly_{tag}_{f}.png")
            bpy.ops.render.render(write_still=True)

    run("Body")
    # Emissive mask: eyes + core white, everything else only masks them out
    run("Glow", lambda ob, shell: white if ob.get("glow") else hold, outlines=False)
    # Hit flash: solid white silhouette that keeps its dark eye sockets
    run("Flash", lambda ob, shell: None if ob.name.startswith(("EyeRing", "Pupil")) else white_shell if shell else white)

    for ob, mats in original:
        for mod in ob.modifiers: mod.show_render = True
        for i, mt in enumerate(mats): ob.data.materials[i] = mt
    for m in (white, white_shell, hold): bpy.data.materials.remove(m)
    sc.frame_set(1)
