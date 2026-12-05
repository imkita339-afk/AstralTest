"""Build the OneHanded Unity meshes and their shared finish maps from the concept.

blender --background --factory-startup --python-exit-code 1 --python Tools/Blender/build_one_handed_blades.py

Blender Z maps to Unity +Y. Both grips are at zero; the saya mouth is at zero
on its own mesh and seats at 0.22 on either katana. Distances are metres.
The checked-in Unity material and importer settings bind the exported maps.
"""
from math import cos, sin, pi, tau
from pathlib import Path
import struct
import zlib

import bpy
import numpy as np


ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "Assets/Astral/Art/Weapons/OneHanded"
CONCEPT = ROOT / "Docs/Concepts/Weapons/Sword-Katana-v1/sword-katana-progression.png"
FINISH = "OneHandedFinishes"
SWORD, KATANA, SHADOW, LACQUER, GOLD, SILK, LEATHER, LINING = range(8)
SEAT, TIP, SHEATH_LENGTH = .22, 1.74, 1.57
SIZE = 1024


def png(path, pixels):
    """Write byte-exact sRGB or data channels without Blender's view transform."""
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    height, width, channels = pixels.shape
    header = struct.pack(">IIBBBBB", width, height, 8, 6 if channels == 4 else 2, 0, 0, 0)
    rows = b"".join(b"\x00" + row.tobytes() for row in pixels[::-1])
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


# The painted broad faces are unwrapped between the two contours. Taper is in
# the mesh, so the same source can be read from either side without background pixels.
SWORD_STATIONS = [
    (466, 138, 235), (474, 128, 244), (485, 132, 252), (511, 136, 235),
    (540, 136, 228), (580, 133, 223), (640, 128, 215), (720, 120, 205),
    (800, 112, 198), (880, 103, 185), (960, 96, 177), (1040, 88, 166),
    (1120, 80, 152), (1200, 73, 141), (1280, 65, 129), (1360, 59, 117),
    (1400, 61, 107), (1440, 64, 93), (1460, 66, 85), (1486, 69, 74)]
KATANA_STATIONS = [
    (465, 428, 474), (540, 428, 472), (640, 426, 468), (720, 423, 465),
    (800, 420, 460), (880, 415, 454), (960, 407, 447), (1040, 398, 436),
    (1120, 387, 425), (1200, 376, 412), (1280, 364, 398), (1360, 349, 382),
    (1400, 341, 372), (1440, 331, 359), (1460, 325, 347), (1486, 317, 324)]
SHADOW_STATIONS = [
    (465, 728, 778), (540, 726, 775), (640, 722, 768), (720, 718, 762),
    (800, 713, 756), (880, 707, 748), (960, 698, 740), (1040, 689, 730),
    (1120, 679, 719), (1200, 669, 709), (1280, 656, 693), (1360, 642, 677),
    (1400, 634, 667), (1440, 624, 653), (1460, 618, 641), (1486, 610, 618)]


def sample_painting(source, stations, u, v):
    positions, top, bottom = np.array(stations).T
    x = positions[0] + u * (positions[-1] - positions[0])
    hi, lo = np.interp(x, positions, top), np.interp(x, positions, bottom)
    inset = np.minimum(1.3, (lo-hi)*.12)
    y = (lo-inset)*(1-v) + (hi+inset)*v
    ix, iy = x.astype(int), y.astype(int)
    fx, fy = (x-ix)[..., None], (y-iy)[..., None]
    a = source[iy, ix] * (1-fx) + source[iy, ix+1] * fx
    b = source[iy+1, ix] * (1-fx) + source[iy+1, ix+1] * fx
    return a*(1-fy) + b*fy


def bake_maps():
    painting = bpy.data.images.load(str(CONCEPT))
    painting.colorspace_settings.name = "Non-Color"
    width, height = painting.size
    if (width, height) != (1536, 1024):
        raise ValueError("The unwrapping stations expect the original 1536 x 1024 concept.")
    pixels = np.empty(width*height*4, dtype=np.float32)
    painting.pixels.foreach_get(pixels)
    source = pixels.reshape(height, width, 4)[::-1, :, :3] * 255
    # Eight panels have inset UV bounds and extended edge texels for mipmaps.
    yy, xx = np.mgrid[:SIZE//8, :SIZE]
    u = np.clip(((xx+.5)/SIZE-.012)/.976, 0, 1)
    v = np.clip(((yy+.5)/(SIZE//8)-.10)/.80, 0, 1)
    albedo = np.zeros((SIZE, SIZE, 3), np.uint8)
    emission = np.zeros_like(albedo)
    metal_smooth = np.zeros((SIZE, SIZE, 4), np.uint8)
    grain = np.random.default_rng(193).normal(0, 1, u.shape)
    for band in range(8):
        section = slice(band*SIZE//8, (band+1)*SIZE//8)
        glow = np.zeros((*u.shape, 3))
        if band in (SWORD, KATANA, SHADOW):
            sample = sample_painting(source, [SWORD_STATIONS, KATANA_STATIONS, SHADOW_STATIONS][band], u, v)
            # Lift the darkest paint and compress the painted specular stops:
            # most of the highlight still comes from the moving 3D cross section.
            rgb = 12 + sample*.86
            if band == SHADOW:
                rgb = rgb * [.96, .85, 1.08] + [13, 6, 20]
                glow = sample * (.17 + .28 * (1-v)[..., None]**3)
            elif band == KATANA:
                glow = sample * (.055 + .37 * (1-v)[..., None]**4)
            else:
                opal_mask = np.clip((sample[..., 1]-sample[..., 0]-6)/45, 0, 1)
                glow = sample * (.045 + .50*opal_mask[..., None])
            metal, gloss = .41, .62
        elif band == LACQUER:
            # Sample a continuous section of lacquer between the two bindings.
            rgb = sample_painting(source, [(670, 522, 573), (800, 518, 567),
                                  (940, 510, 557), (1080, 496, 545), (1200, 484, 528)], u, v)
            rgb = rgb*.84 + [10, 10, 20]
            metal, gloss = .18, .77
        elif band == GOLD:
            brush = 4*np.sin(v*tau*38 + .5*np.sin(u*tau*5)) + grain*1.8
            patina = 8*np.sin(u*tau*1.5 + v*2) + 4*np.cos(v*9 - u*15)
            rgb = [205, 166, 119] + (brush+patina)[..., None]
            metal, gloss = .70, .67
        elif band == SILK:
            twill = np.sin((u*85+v*3)*tau) * np.sin((u*4-v*12)*tau)
            nap = 8*np.sin(v*pi)**2 + 7*twill + 1.8*grain
            rgb = [60, 48, 102] + nap[..., None]*[.86, .8, 1.4]
            metal, gloss = .07, .36
        elif band == LEATHER:
            pebble = 7*np.sin(u*430)*np.cos(v*132) + grain*2
            rgb = [38, 34, 55] + pebble[..., None]
            metal, gloss = .06, .30
        else:
            rgb = [20, 17, 31] + grain[..., None]
            metal, gloss = .04, .27
        albedo[section] = np.clip(rgb, 0, 255).astype(np.uint8)
        emission[section] = np.clip(glow, 0, 255).astype(np.uint8)
        metal_smooth[section, :, 0] = round(255*metal)
        metal_smooth[section, :, 3] = np.clip(255*gloss + grain, 0, 255).astype(np.uint8)
    for suffix, data in (("Color", albedo), ("MetalSmooth", metal_smooth), ("Emission", emission)):
        png(ART / f"{FINISH}-{suffix}.png", data)


def blender_material():
    material = bpy.data.materials.new(FINISH)
    material.use_nodes = True
    tree = material.node_tree
    bsdf = tree.nodes.get("Principled BSDF")
    for suffix, socket in (("Color", "Base Color"), ("Emission", "Emission Color")):
        tex = tree.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(str(ART / f"{FINISH}-{suffix}.png"))
        tree.links.new(tex.outputs["Color"], bsdf.inputs[socket])
    bsdf.inputs["Metallic"].default_value = .38
    bsdf.inputs["Roughness"].default_value = .36
    bsdf.inputs["Emission Strength"].default_value = .6
    return material


def atlas_uv(band, u, v):
    return (.012+.976*u, (band+.10+.80*v)/8)


class Model:
    def __init__(self, name):
        self.name = name
        self.vertices, self.faces, self.uvs, self.smooth = [], [], [], []
        self.creases = set()

    def face(self, indices, band, coords, smooth=False):
        self.faces.append(indices)
        self.uvs.extend(atlas_uv(band, u, v) for u, v in coords)
        self.smooth.append(smooth)

    def loft(self, rings, band, *, coords=None, caps=True, smooth=False, ridges=False):
        """Join closed cross sections. coords contains one pair per profile vertex."""
        count = len(rings[0])
        start = len(self.vertices)
        for ring in rings:
            self.vertices.extend(ring)
        for k in range(len(rings)-1):
            for i in range(count):
                j = (i+1) % count
                indices = [(k,i), (k,j), (k+1,j), (k+1,i)]
                uv = ([coords[row][col] for row, col in indices] if coords is not None else
                      [(row/(len(rings)-1), (i+n)/count) for (row,_), n in zip(indices, (0,1,1,0))])
                self.face([start+row*count+col for row,col in indices], band, uv, smooth or ridges)
                if ridges:
                    self.creases.add((start+k*count+i, start+(k+1)*count+i))
        if caps:
            for k, order in ((0, reversed(range(count))), (len(rings)-1, range(count))):
                ids = list(order)
                self.face([start+k*count+i for i in ids], band,
                          [(.5+.42*cos(tau*i/count), .5+.42*sin(tau*i/count)) for i in ids])

    def export(self, material):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.materials.append(material)
        mesh.update()
        layer = mesh.uv_layers.new(name="Finish UV")
        layer.data.foreach_set("uv", np.array(self.uvs, dtype=np.float32).ravel())
        mesh.polygons.foreach_set("use_smooth", self.smooth)
        for edge in mesh.edges:
            if tuple(sorted(edge.vertices)) in self.creases:
                edge.use_edge_sharp = True
        if mesh.validate():
            raise ValueError(f"Invalid geometry in {self.name}")
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.export_scene.fbx(filepath=str(ART / (self.name+".fbx")), use_selection=True,
            axis_forward="-Z", axis_up="Y", apply_unit_scale=True, bake_space_transform=True,
            object_types={"MESH"}, bake_anim=False, add_leaf_bones=False, path_mode="RELATIVE")


def oval(z, rx, ry, x=0, n=24):
    return [(x+rx*cos(tau*i/n), ry*sin(tau*i/n), z) for i in range(n)]


def fitting(model, z0, z1, rx, ry, band=GOLD, x=0):
    bevel = min((z1-z0)*.22, .004)
    model.loft([oval(z0, rx*.93, ry*.93, x), oval(z0+bevel, rx, ry, x),
                oval(z1-bevel, rx, ry, x), oval(z1, rx*.93, ry*.93, x)], band, smooth=True)


def handle(model, katana):
    z0 = -.258 if katana else -.212
    rx, ry = (.039, .028) if katana else (.042, .030)
    model.loft([oval(z0, rx, ry), oval(-.045, rx*.98, ry*.98), oval(.17, rx, ry)], LEATHER)
    # Two padded ribbons weave over and under each other at alternate crossings.
    turns = 7 if katana else 5.5
    half_width = .0105 if katana else .012
    samples = int(turns*18)
    for hand in (-1, 1):
        rings, coords = [], []
        for k in range(samples+1):
            t = k/samples
            phase = tau*turns*t
            angle = pi/2 + hand*phase
            z = z0+.007 + (.156-z0)*t
            over = .0019*(1+hand*cos(phase))
            profile = [(-half_width, .0002), (-half_width*.77, .0016),
                       (0, .0024), (half_width*.77, .0016), (half_width, .0002),
                       (half_width*.76, -.001)]
            ring = [((rx+over+h)*cos(angle), (ry+over+h)*sin(angle), z+dz) for dz,h in profile]
            order = range(len(ring)) if hand < 0 else reversed(range(len(ring)))
            ids = list(order)
            rings.append([ring[i] for i in ids])
            coords.append([(t, (profile[i][0]/half_width+1)/2) for i in ids])
        model.loft(rings, SILK, coords=coords, smooth=True)
    fitting(model, .145, .171, rx+.008, ry+.008)
    fitting(model, z0-.006, z0+.017, rx+.008, ry+.008)
    if katana:
        fitting(model, z0-.024, z0-.005, rx+.004, ry+.005)
    else:
        # Flutes converge into a faceted, compact electrum pommel.
        rings = []
        for z, r, phase in ((-.255,.18,0), (-.244,.78,.11), (-.230,1,.22), (-.215,.75,.29)):
            rings.append([(r*(.048 if i%2 else .056)*cos(tau*i/12+phase),
                           r*(.037 if i%2 else .045)*sin(tau*i/12+phase),z) for i in range(12)])
        model.loft(rings, GOLD)


def sword_guard(model):
    # Diamond-section quillons rise away from the grip and sweep back toward the blade.
    for side in (-1, 1):
        rings = []
        for x, back, front, depth in (
                (.0001,.143,.296,.052), (.026,.146,.261,.049), (.054,.153,.229,.038),
                (.080,.164,.219,.030), (.109,.179,.221,.024), (.133,.189,.230,.018),
                (.152,.203,.243,.013), (.168,.224,.257,.009), (.177,.244,.272,.005),
                (.181,.266,.285,.002), (.180,.289,.291,.0006)):
            ridge = back + (front-back)*.44
            ring = [(side*x,0,back), (side*x,depth,ridge), (side*x,0,front), (side*x,-depth,ridge)]
            rings.append(ring if side>0 else list(reversed(ring)))
        model.loft(rings, GOLD, ridges=True)
    # The raised four-point boss catches a highlight independently of the curved arms.
    for side in (-1, 1):
        base = len(model.vertices)
        model.vertices.extend([(0,.060*side,.196), (0,.008*side,.285),
                               (.065,.033*side,.187),(0,.009*side,.147),(-.065,.033*side,.187)])
        for i in range(4):
            indices = [base, base+i+1, base+1+(i+1)%4]
            model.face(indices if side>0 else list(reversed(indices)), GOLD,
                       [(.50,.48),(.30,.24),(.58,.72)])


def sword(model):
    handle(model, False)
    sword_guard(model)
    rings, coords = [], []
    # The hollow grind and recessed fuller are modelled on both broad faces.
    section = [(1,0),(.89,.27),(.22,1),(.085,.89),(0,.69),(-.085,.89),(-.22,1),
               (-.89,.27),(-1,0),(-.89,-.27),(-.22,-1),(-.085,-.89),(0,-.69),
               (.085,-.89),(.22,-1),(.89,-.27)]
    for z, w, d, u in ((.207,.051,.022,0),(.245,.069,.025,.003),(.273,.096,.028,.010),
            (.284,.092,.027,.018),(.307,.081,.025,.041),(.348,.074,.024,.074),
            (.47,.072,.024,.15),(.79,.067,.022,.36),(1.12,.060,.020,.59),
            (1.40,.051,.017,.78),(1.54,.045,.015,.875),(1.63,.029,.011,.935),
            (1.705,.010,.006,.98),(TIP,.0007,.001,1)):
        rings.append([(x*w,y*d,z) for x,y in section])
        coords.append([(u,(x+1)/2) for x,_ in section])
    model.loft(rings, SWORD, coords=coords, ridges=True)


def katana_guard(model):
    # The four spokes and inner hub support a continuous oval rim with real openings.
    rim = [(.176,.120,.090), (.180,.125,.094), (.193,.125,.094), (.199,.120,.090),
           (.198,.113,.083), (.194,.110,.081), (.180,.110,.081), (.176,.113,.083)]
    rings = [oval(z,rx,ry,n=40) for z,rx,ry in rim]
    model.loft(rings+[rings[0]], GOLD, caps=False, smooth=True)
    fitting(model,.168,.206,.049,.037)
    for i in range(4):
        a = tau*i/4
        rings = []
        for radius, half in ((.024,.010),(.053,.0055),(.093,.0045),(.117,.007)):
            cross = [(-half,-.005),(-half,.004),(0,.007),(half,.004),(half,-.005)]
            rings.append([(radius*cos(a)-s*sin(a), radius*.75*sin(a)+s*cos(a), .187+z)
                          for s,z in reversed(cross)])
        model.loft(rings,GOLD)
    fitting(model, .199, .213, .058, .038)
    # Habaki enters the mouth; its collar finishes just outside the seated opening.
    model.loft([oval(.211,.056,.033,n=12),oval(.221,.054,.030,n=12),
                oval(.258,.050,.023,n=12)], GOLD)


def curve(t):
    return .133 * t**2.25


def katana(model, band):
    handle(model, True)
    katana_guard(model)
    section = [(1,-.44),(1,.44),(.91,.55),(.33,1),(-.77,.22),(-1,0),
               (-.77,-.22),(.33,-1),(.91,-.55)]
    rings, coords = [], []
    for t in [i/32 for i in range(33)]:
        w = .051*(1-.20*t)
        turn = max(0, (t-.89)/.11)**1.65
        edge, back = -w + 1.97*w*turn, w
        d = .021*(1-.28*t)*(1-.96*turn)
        rings.append([(curve(t)+edge+(x+1)/2*(back-edge),y*d,SEAT+(TIP-SEAT)*t)
                      for x,y in section])
        coords.append([(max(0,(t-.024)/.976),(x+1)/2) for x,_ in section])
    model.loft(rings, band, coords=coords, ridges=True)


def scabbard(model):
    def shell(z, inside=False):
        t = min(z/(TIP-SEAT), 1)
        rx, ry = .078-.012*t, .043-.008*t
        wall = .006 if inside else 0
        return oval(z, rx-wall, ry-wall, curve(t))
    stations = [i*(SHEATH_LENGTH-.009)/32 for i in range(33)]
    outer = [shell(z) for z in stations]
    coords = [[(z/SHEATH_LENGTH,(cos(tau*i/24)+1)/2) for i in range(24)] for z in stations]
    model.loft(outer,LACQUER,coords=coords,caps=False,smooth=True)
    inner = [shell(z,True) for z in reversed(stations)]
    floor = len(model.vertices)
    model.loft(inner,LINING,caps=False,smooth=True)
    # Inside floor, closed chape and annular mouth; fittings never fill the lumen.
    model.face(list(reversed(range(floor, floor+24))), LINING,
               [(.5+.4*cos(tau*i/24),.5+.4*sin(tau*i/24)) for i in reversed(range(24))])
    mouth = [shell(0,True),oval(0,.080,.046),oval(.005,.082,.048),
             oval(.023,.082,.048),oval(.028,.077,.044)]
    model.loft(mouth,GOLD,caps=False,smooth=True)
    # Two leather loops and their short belt tabs suspend the saya at the left hip.
    # Blender -X points into the coat; the bands wrap the lacquer without crossing the bore.
    for z in (.105, .205):
        model.loft([oval(z+dz, .079+lift, .044+lift, curve(z/(TIP-SEAT)))
                    for dz,lift in ((0,0),(.004,.004),(.033,.004),(.037,0))], LEATHER, caps=False, smooth=True)
        rings = []
        for x, y, shift in ((-.056,-.018,0),(-.081,-.033,0),(-.132,-.068,.012)):
            rings.append([(x,y+dy,z+shift+along) for dy,along in
                          ((-.006,0),(-.006,.037),(.006,.037),(.006,0))])
        model.loft(rings, LEATHER)
    for z, width in ((.285,.022),(1.200,.019)):
        rings = []
        for dz, lift in ((0,0),(.003,.003),(width-.003,.003),(width,0)):
            t = (z+dz)/(TIP-SEAT)
            rings.append(oval(z+dz,.078-.012*t+lift,.043-.008*t+lift,curve(t)))
        model.loft(rings,GOLD,caps=False,smooth=True)
    model.loft([oval(1.535,.066,.036,curve(1)),oval(1.54,.068,.038,curve(1)),
                oval(1.557,.067,.037,curve(1)),oval(SHEATH_LENGTH,.060,.032,curve(1))],GOLD)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    ART.mkdir(parents=True, exist_ok=True)
    bake_maps()
    material = blender_material()
    for name, builder in (("Sword",sword), ("Katana",lambda m: katana(m,KATANA)),
                          ("ShadowKatana",lambda m: katana(m,SHADOW)), ("Scabbard",scabbard)):
        model = Model(name)
        builder(model)
        model.export(material)


if __name__ == "__main__":
    main()
