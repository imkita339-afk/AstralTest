"""Build the six 3D states from the revised Gravihammer concept.

Run in Blender background mode with --python-exit-code 1. Blender Z is up,
the front is -Y, and each export has its own root at the base of the grip.
"""

import json
import math
from collections import Counter, deque
from pathlib import Path
import struct
import sys
import zlib

import bpy
import numpy as np
from mathutils import Euler, Vector
from mathutils.geometry import delaunay_2d_cdt


ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path(__file__).resolve().parent))
import gravihammer_profiles as guide

PAINT_HEIGHT = {}
INLAY_SIGNAL = {}
OUTPUT = ROOT / "Docs/Models/Gravihammer-v3"
TEXTURES = OUTPUT / "Textures"
GLB = OUTPUT / "GLB"
FBX = OUTPUT / "FBX"
TAU = math.tau
SIZE = 768
for folder in (TEXTURES, GLB, FBX):
    folder.mkdir(parents=True, exist_ok=True)


def write_png(path, pixels):
    """Store bottom-up UV pixels as an ordinary RGB PNG."""
    def chunk(kind, data):
        crc = zlib.crc32(kind + data)
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", crc)

    height, width, channels = pixels.shape
    if channels != 3:
        raise ValueError("Expected an RGB texture")
    header = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    scanlines = b"".join(b"\0" + row.tobytes() for row in pixels[::-1])
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(scanlines, 6)) + chunk(b"IEND", b""))


def surface(name, color, metal=0, roughness=.5, glow=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Emission Color"].default_value = (*color, 1)
    bsdf.inputs["Emission Strength"].default_value = glow
    return mat


def load_map(mat, suffix, data, srgb=False):
    path = TEXTURES / f"{mat.name}-{suffix}.png"
    write_png(path, np.rint(np.clip(data, 0, 1) * 255).astype(np.uint8))
    shader = mat.node_tree.nodes.new("ShaderNodeTexImage")
    shader.label = suffix
    shader.image = bpy.data.images.load(str(path))
    shader.image.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    return shader


def textured(name, fallback, color, height, metallic, roughness, emission=None):
    mat = surface(name, fallback, metallic, roughness)
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = nodes.get("Principled BSDF")
    base = load_map(mat, "BaseColor", color, srgb=True)
    base.location = (-680, 250)
    links.new(base.outputs["Color"], bsdf.inputs["Base Color"])
    dy, dx = np.gradient(height)
    normal = np.stack((-dx * 7, -dy * 7, np.ones_like(height)), axis=-1)
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    image_normal = load_map(mat, "Normal", normal * .5 + .5)
    image_normal.location = (-680, -40)
    normal_node = nodes.new("ShaderNodeNormalMap")
    normal_node.location = (-325, -40)
    links.new(image_normal.outputs["Color"], normal_node.inputs["Color"])
    links.new(normal_node.outputs["Normal"], bsdf.inputs["Normal"])
    rough = np.clip(roughness + (height - .45) * .12, .15, .94)
    orm = np.stack((np.ones_like(rough), rough, np.full_like(rough, metallic)), axis=-1)
    image_orm = load_map(mat, "ORM", orm)
    image_orm.location = (-680, -325)
    channels = nodes.new("ShaderNodeSeparateColor")
    channels.location = (-325, -325)
    links.new(image_orm.outputs["Color"], channels.inputs["Color"])
    links.new(channels.outputs["Green"], bsdf.inputs["Roughness"])
    links.new(channels.outputs["Blue"], bsdf.inputs["Metallic"])
    if emission is not None:
        image_emit = load_map(mat, "Emission", emission, srgb=True)
        image_emit.location = (-680, -610)
        links.new(image_emit.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = .55
    return mat


def mix(low, high, amount):
    weight = np.clip(amount, 0, 1)[..., None]
    return np.asarray(low) * (1 - weight) + np.asarray(high) * weight


def blade_curves(stations):
    return guide.contours(stations, np.linspace(0,1,(len(stations)-1)*4+1))


def inside_outline(x, y, polygon):
    inside = np.zeros_like(x,dtype=bool)
    for a,b in zip(polygon,np.roll(polygon,1,axis=0)):
        if abs(b[1]-a[1]) > 1e-8:
            cross = (a[1]>y) != (b[1]>y)
            inside ^= cross & (x < a[0]+(y-a[1])*(b[0]-a[0])/(b[1]-a[1]))
    return inside


def blade_paint(art, frame, stations, u, v, left=False):
    x0,y0,x1,y1 = guide.BLADE_RECTS[frame]
    tile = art[y0:y1+1,x0:x1+1].copy()
    cy,cx = np.mgrid[y0:y1+1,x0:x1+1]
    curves = blade_curves(stations)
    contour = np.concatenate((curves[:,0],curves[::-1,1]))
    valid = inside_outline(cx,cy,contour)
    if frame == "wine":
        valid &= ~((cx < 343) & (cy > 575) & (cy < 652))
        if left:
            # Match landmarks of the separately painted opposite ironstone bit.
            right = [(402,524), (356,536), (330,578), (321,655), (403,737), (426,612)]
            left_xy = [(118,542), (172,551), (210,586), (231,669), (175,765), (109,631)]
            transform = np.linalg.lstsq(np.column_stack((right,np.ones(6))),left_xy,rcond=None)[0]
            location = np.stack((cx,cy,np.ones_like(cx)),axis=-1) @ transform
            lx,ly = location[...,0],location[...,1]
            ix,iy = lx.astype(int),ly.astype(int)
            fx,fy = (lx-ix)[...,None],(ly-iy)[...,None]
            tile = ((art[iy,ix]*(1-fx)+art[iy,ix+1]*fx)*(1-fy)
                    +(art[iy+1,ix]*(1-fx)+art[iy+1,ix+1]*fx)*fy)
            valid &= ((tile[...,0]-tile[...,1] > .04)
                      & ~((lx>209)&(ly>581)&(ly<643)))
    else:
        valid &= (cx-754)**2 + (cy-645)**2 > 60**2
    # Pad only from the interior of the mineral. Hidden areas behind the hub
    # and padding at sharp tips therefore cannot bring in sky, VFX or fittings.
    for _ in range(2):
        valid &= (np.roll(valid,1,0) & np.roll(valid,-1,0)
                  & np.roll(valid,1,1) & np.roll(valid,-1,1))
    border = valid & ~(np.roll(valid,1,0) & np.roll(valid,-1,0)
                       & np.roll(valid,1,1) & np.roll(valid,-1,1))
    fill = deque(map(tuple,np.argwhere(border)))
    while fill:
        row,col = fill.popleft()
        for yy,xx in ((row-1,col),(row+1,col),(row,col-1),(row,col+1)):
            if 0 <= yy < valid.shape[0] and 0 <= xx < valid.shape[1] and not valid[yy,xx]:
                valid[yy,xx] = True
                tile[yy,xx] = tile[row,col]
                fill.append((yy,xx))
    return tile,np.stack((u*(x1-x0), (1-v)*(y1-y0)),axis=-1)


def material_library():
    rng = np.random.default_rng(381421)
    v, u = np.mgrid[:SIZE, :SIZE] / (SIZE - 1)

    def cloud(scale):
        grid = rng.random((scale + 1, scale + 1))
        x, y = u * (scale - .001), v * (scale - .001)
        ix, iy = x.astype(int), y.astype(int)
        fx, fy = x - ix, y - iy
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        lower = grid[iy, ix] * (1 - fx) + grid[iy, ix + 1] * fx
        upper = grid[iy + 1, ix] * (1 - fx) + grid[iy + 1, ix + 1] * fx
        return lower * (1 - fy) + upper * fy

    slow, mid, fine = cloud(5), cloud(19), cloud(77)
    n = .55 * slow + .30 * mid + .15 * fine
    grain = rng.random(u.shape)
    reference = bpy.data.images.load(str(ROOT / "Docs/Concepts/Weapons/Gravihammer-v3/gravihammer-progression-reworked.png"))
    reference.colorspace_settings.name = "Non-Color"
    width, height = reference.size
    if (width, height) != (1536, 1024):
        raise ValueError("The painted surface guides require the approved 1536 x 1024 sheet")
    pixels = np.empty(width * height * 4, dtype=np.float32)
    reference.pixels.foreach_get(pixels)
    art = pixels.reshape(height, width, 4)[::-1, :, :3]
    bpy.data.images.remove(reference)

    def mineral(name, stations, frame, metal, rough, grain_depth, wing=False, hot=False, left=False):
        # Unwrap each painted face into a rectangular strip. Keep the metal rims,
        # hardware, cast shadows and effects outside the sampled material region.
        s = np.clip(u, .023, .965)
        t = .045 + .90*v
        point = guide.painted_xy(stations, s, t, wing)
        tile = art
        if frame in guide.BLADE_RECTS:
            tile,point = blade_paint(art,frame,stations,u,v,left)
        x, y = point[..., 0], point[..., 1]
        ix, iy = np.minimum(x.astype(int),tile.shape[1]-2),np.minimum(y.astype(int),tile.shape[0]-2)
        fx, fy = (x-ix)[..., None], (y-iy)[..., None]
        color = ((tile[iy, ix]*(1-fx) + tile[iy, ix+1]*fx)*(1-fy)
                 + (tile[iy+1, ix]*(1-fx) + tile[iy+1, ix+1]*fx)*fy)
        lum = color @ [.23, .58, .19]
        # Lift the deepest painted shadows slightly; broad highlights and the
        # changing silhouette are supplied by the actual convex mesh and lights.
        color = np.clip(color * .90 + .024 + (fine[..., None]-.5)*.023, 0, 1)
        furrow = np.clip((lum - .10)*1.8, 0, 1)
        relief = .38 + grain_depth * (furrow + .13*fine + .035*grain)
        emission = None
        if hot:
            fissure = np.clip((color[..., 0] - color[..., 2] - .22)*2.8, 0, 1)
            emission = color * fissure[..., None] * 1.4
        elif frame == "opal" and stations is guide.OPAL_PAINT:
            blue = np.clip((color[..., 2] - color[..., 0] - .17)*3.4, 0, 1)
            emission = color * blue[..., None] * .55
        mat = textured(name, (.25,.20,.26), color, relief, metal, rough, emission)
        PAINT_HEIGHT[mat.name] = furrow.astype(np.float32)
        if stations is guide.CRYSTAL_PAINT:
            INLAY_SIGNAL[name] = (lum - .85*(np.max(color,axis=-1)-np.min(color,axis=-1))).astype(np.float32)
        elif stations is guide.OPAL_PAINT:
            INLAY_SIGNAL[name] = (lum + .8*(color[...,2]-color[...,0])).astype(np.float32)
        return mat

    slate = mineral("01-Stratified-Slate", guide.SLATE_PAINT, "slate", .12, .65, .95)
    moon = mineral("02-Opal-Laminate", guide.OPAL_PAINT, "opal", .36, .29, .38, wing=True)
    slag = mineral("03-Fired-Ceramic", guide.EMBER_PAINT, "opal", .14, .63, .80, wing=True, hot=True)
    crystal = mineral("04-Petrol-Crystal", guide.CRYSTAL_PAINT, "opal", .37, .22, .46, wing=True)
    red = mineral("05-Wine-Ironstone", guide.AXE, "wine", .23, .53, .72)
    spin = mineral("06-Violet-Laminate", guide.SPIN, "violet", .48, .33, .64)
    slate_left = mineral("13-Stratified-Slate-Left", guide.SLATE_LEFT_PAINT,"slate",.12,.65,.95)
    red_left = mineral("14-Wine-Ironstone-Left",guide.AXE,"wine",.23,.53,.72,left=True)

    belt = np.exp(-((v-.49-.16*np.sin(TAU*u) - .12*(mid-.5))/.13)**2)
    clouds = np.clip((n-.32)*2.3, 0, 1)
    core_color = mix((.12,.028,.24), (.55,.20,.77), .37*clouds + .58*belt*clouds)
    hot = np.clip((mid-.48)*2.5, 0, 1) * belt
    core_color = mix(core_color, (.97,.39,.29), hot**1.6*.88)
    stars = np.zeros_like(u)
    for _ in range(155):
        sx, sy = rng.random(2)
        size = rng.uniform(.0007,.0026)
        dx = np.minimum(abs(u-sx), 1-abs(u-sx))
        stars += np.exp(-(dx**2 + (v-sy)**2)/size**2) * rng.uniform(.25,1)
    core_color = mix(core_color, (1,.79,.68), stars)
    core_light = np.clip(core_color*(.45 + .65*belt[...,None]) + stars[...,None]*.65, 0, 1)
    core = textured("07-Stellar-Core", (.19,.04,.34), core_color, .5+.009*fine, .19, .24, core_light)
    bsdf = core.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Coat Weight"].default_value = .17
    bsdf.inputs["Coat Roughness"].default_value = .21
    bsdf.inputs["Specular IOR Level"].default_value = .30
    return slate, moon, slag, crystal, red, spin, core, slate_left, red_left


def mesh_object(name, vertices, faces, materials, slots, uv_coords, parent):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    if mesh.validate():
        raise ValueError(f"Invalid input mesh: {name}")
    mesh.update()
    for mat in materials:
        mesh.materials.append(mat)
    uv = mesh.uv_layers.new(name="Surface")
    for polygon, slot, coords in zip(mesh.polygons, slots, uv_coords):
        polygon.material_index = slot
        for loop, pair in zip(polygon.loop_indices, coords):
            uv.data[loop].uv = pair
    obj = bpy.data.objects.new(name, mesh)
    parent.users_collection[0].objects.link(obj)
    obj.parent = parent
    return obj


def positive_outline(points, sharp_segments):
    """Orient a side profile counterclockwise in X/Z."""
    area = sum(a[0] * b[1] - a[1] * b[0] for a, b in zip(points, points[1:] + points[:1]))
    if area >= 0:
        return points, sharp_segments
    count = len(points)
    return points[::-1], {(count - 2 - index) % count for index in sharp_segments}


def plate(name, points, center_z, depth, cheek, rim, parent, edge_ids=(), bevel=.035, edge_bevel=.11):
    points, sharp = positive_outline(list(points), set(edge_ids))
    coords = [Vector((x, z)) for x, z in points]
    count = len(coords)
    face_inset = []
    for i, center in enumerate(coords):
        previous, following = coords[i-1], coords[(i+1) % count]
        incoming, outgoing = (center - previous).normalized(), (following - center).normalized()
        inward_a = Vector((-incoming.y, incoming.x))
        inward_b = Vector((-outgoing.y, outgoing.x))
        direction = (inward_a + inward_b).normalized()
        width = edge_bevel if i in sharp or (i-1) % count in sharp else bevel
        shortest_edge = min((center - previous).length, (following - center).length)
        offset = min(width / max(.19, direction.dot(inward_a)), shortest_edge * .34)
        face_inset.append(center + direction * offset)

    xs, zs = zip(*points)
    min_x, min_z = min(xs), min(zs)
    span_x, span_z = max(xs) - min_x, max(zs) - min_z
    vertices = [(p.x, y, p.y + center_z) for y, profile in
                [(-depth/2, face_inset), (-depth*.16, coords),
                 (depth*.16, coords), (depth/2, face_inset)] for p in profile]

    def face_uv(poly):
        return [(.03 + .94 * (vertices[k][0] - min_x) / span_x,
                 .03 + .94 * (vertices[k][2] - center_z - min_z) / span_z) for k in poly]

    front = tuple(range(count))
    back = tuple(range(4*count-1, 3*count-1, -1))
    faces, slots, uv = [front, back], [0, 0], [face_uv(front), face_uv(back)]
    for band in range(3):
        for i in range(count):
            j = (i + 1) % count
            face = (band*count+j, band*count+i, (band+1)*count+i, (band+1)*count+j)
            faces.append(face)
            slots.append(1 if i in sharp else 0)
            if band != 1:
                uv.append(face_uv(face))
                continue
            u0, u1 = i / count, (i + 1) / count
            uv.append([(u1, .3), (u0, .3), (u0, .7), (u1, .7)])
    return mesh_object(name, vertices, faces, (cheek, rim), slots, uv, parent)


def part(obj, name, mat, parent, smooth=False):
    obj.name = name
    destination = parent.users_collection[0]
    for existing in list(obj.users_collection):
        existing.objects.unlink(obj)
    destination.objects.link(obj)
    obj.parent = parent
    obj.data.materials.append(mat)
    if smooth:
        for face in obj.data.polygons:
            face.use_smooth = True
    return obj


def bevel(obj, width, segments=2):
    modifier = obj.modifiers.new("Edge highlight", "BEVEL")
    modifier.width, modifier.segments = width, segments
    normal = obj.modifiers.new("Weighted corner normals", "WEIGHTED_NORMAL")
    normal.keep_sharp = True
    return obj


def box(name, xyz, scale, mat, parent, chamfer=.016, swivel=0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=xyz)
    obj = bpy.context.object
    obj.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.rotation_euler.y = swivel
    return bevel(part(obj, name, mat, parent), chamfer)


def cylinder(name, xyz, radius, height, mat, parent, axis_y=False, flat=False, sides=28):
    angle = (math.pi/2, 0, 0) if axis_y else (0, 0, 0)
    bpy.ops.mesh.primitive_cylinder_add(vertices=sides, radius=radius, depth=height, location=xyz, rotation=angle)
    obj = part(bpy.context.object, name, mat, parent)
    if not flat:
        for polygon in obj.data.polygons:
            polygon.use_smooth = len(polygon.vertices) == 4
    return bevel(obj, min(.009, height*.20))


def group(name, collection, parent=None, xyz=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    collection.objects.link(obj)
    obj.parent = parent
    obj.location = xyz
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = .11
    return obj


def tube(name, points, radius, mat, parent, sides=8):
    """Build tubular mesh for an inset, seam or small physical binding."""
    points = [Vector(p) for p in points]
    vertices, faces, uv = [], [], []
    for i, location in enumerate(points):
        tangent = (points[min(i+1,len(points)-1)] - points[max(i-1,0)]).normalized()
        axis = Vector((0, 1, 0))
        right = tangent.cross(axis).normalized()
        if right.length_squared < .5:
            right = tangent.cross(Vector((1, 0, 0))).normalized()
        up = right.cross(tangent).normalized()
        for k in range(sides):
            a = k * TAU / sides
            vertices.append(location + radius * (right * math.cos(a) + up * math.sin(a)))
    for i in range(len(points)-1):
        for k in range(sides):
            n = (k + 1) % sides
            faces.append((i*sides+k, i*sides+n, (i+1)*sides+n, (i+1)*sides+k))
            uv.append(((0, 0), (1, 0), (1, 1), (0, 1)))
    # Cap the open ends so every physical part remains watertight.
    faces.extend((tuple(reversed(range(sides))), tuple(range(len(vertices)-sides, len(vertices)))))
    uv.extend([[(.5 + .45 * math.cos(i*TAU/sides), .5 + .45 * math.sin(i*TAU/sides))
                for i in range(sides)]] * 2)
    obj = mesh_object(name, vertices, faces, (mat,), [0] * len(faces), uv, parent)
    for face in list(obj.data.polygons)[:-2]:
        face.use_smooth = True
    return obj


def circular_tube(name, root, radius, cross_section, mat, rotation):
    bpy.ops.mesh.primitive_torus_add(major_radius=radius, minor_radius=cross_section,
                                   major_segments=56, minor_segments=8)
    obj = part(bpy.context.object, name, mat, root, smooth=True)
    obj.rotation_euler = rotation
    return obj


def make_hub(root, z, radius, kind):
    square = kind == "hammer"
    open_top = kind == "boomerang"
    sides = 8 if square else 48
    ring_root = group("Hub assembly", root.users_collection[0], root, (0, 0, z))
    profile = [(radius-.086,-.107), (radius-.073,-.145), (radius-.019,-.151),
               (radius,-.117), (radius,.117), (radius-.019,.151),
               (radius-.073,.145), (radius-.086,.107)]
    verts, faces, slots, uvs = [], [], [], []
    stride = sides+1 if open_top else sides
    for ring_radius,y in profile:
        for i in range(stride):
            if open_top:
                angle = math.radians(137 + 266*i/sides)
                # The cast yoke ends in two thinned bronze horns around the core.
                near_end = min(1., min(i,sides-i)/5)
                radial = radius - (radius-ring_radius)*(.15+.85*near_end)
                depth = y*(.89+.11*near_end)
            else:
                angle = TAU*(i+(.5 if square else 0))/sides
                radial, depth = ring_radius,y*(1.15 if square else 1.)
            verts.append((radial*math.cos(angle),depth,radial*math.sin(angle)))
    for band in range(len(profile)):
        other = (band+1)%len(profile)
        for i in range(sides):
            j = i+1 if open_top else (i+1)%sides
            faces.append((band*stride+i,band*stride+j,other*stride+j,other*stride+i))
            slots.append(2 if band in (3,7) else 1 if band in (0,2,4,6) else 0)
            uvs.append(((i/sides,0),(j/sides,0),(j/sides,1),(i/sides,1)))
    if open_top:
        for i in (0,sides):
            faces.append(tuple(b*stride+i for b in range(len(profile))))
            slots.append(1)
            uvs.append([(b/len(profile),.5) for b in range(len(profile))])
    mesh_object("Horned bronze cradle" if open_top else "Faceted bronze yoke",
                verts,faces,(BRONZE,EDGE_BRONZE,DARK_BRONZE),slots,uvs,ring_root)
    angles = (0,180,270) if open_top else (0,90,180,270)
    for deg in angles:
        angle = math.radians(deg)
        x,h = math.cos(angle)*(radius-.038),math.sin(angle)*(radius-.038)
        if kind == "axe" and deg in (0,180):
            continue
        size = .105 if square else .123
        box("Forged keeper",(x,0,h),(size,.325,.112),BRONZE,ring_root,.022,-angle)
        for side in (-1,1):
            rivet(ring_root,x,side*.169,h,.030 if square else .035,side)
    collar = [(-.128,-radius-.093),(.128,-radius-.093),(.112,-radius-.013),
              (.066,-radius+.082),(-.065,-radius+.082),(-.111,-radius-.012)]
    plate("Keyed neck ferrule",collar,0,.29,BRONZE,EDGE_BRONZE,ring_root,
          edge_ids=(0,1,4),bevel=.014,edge_bevel=.020)
    for side in (-1,1):
        rivet(ring_root,0,side*.152,-radius-.013,.033,side)
    cylinder("Shaft socket",(0,0,-radius-.112),.116,.063,EDGE_BRONZE,ring_root,flat=True,sides=12)

    fx = group("Stellar core and orbit",root.users_collection[0],root,(0,0,z))
    core_radius = radius*(.62 if square else .675)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=48,ring_count=28,radius=core_radius)
    part(bpy.context.object,"Free stellar core",CORE,fx,smooth=True)
    orbit = circular_tube("Cosmetic amber orbit",fx,core_radius*1.105,.0068,AMBER,(0,0,0))
    tilt = math.radians(34 if open_top else 24)
    major = Vector((math.cos(tilt),0,math.sin(tilt)))
    minor = Vector((-math.sin(tilt)*.28,.96,math.cos(tilt)*.28))
    orbit.rotation_mode = "QUATERNION"
    orbit.rotation_quaternion = Vector((0,0,1)).rotation_difference(major.cross(minor).normalized())


def pommel(root, compact):
    sections = ([(.0,.112),(.018,.123),(.082,.121),(.105,.101)] if compact else
                [(.0,.067),(.032,.121),(.105,.141),(.160,.107),(.172,.089)])
    sides = 20 if compact else 8
    verts = [(r*math.cos(TAU*(i+.5)/sides),r*math.sin(TAU*(i+.5)/sides),h)
             for h,r in sections for i in range(sides)]
    faces, slots, uvs = [],[],[]
    for row in range(len(sections)-1):
        for i in range(sides):
            j = (i+1)%sides
            faces.append((row*sides+i,row*sides+j,(row+1)*sides+j,(row+1)*sides+i))
            slots.append(1 if row == 0 or row == len(sections)-2 else 0)
            uvs.append(((0,0),(1,0),(1,1),(0,1)))
    for row in (0,len(sections)-1):
        faces.append(tuple(row*sides+i for i in range(sides)))
        slots.append(0)
        uvs.append([(i/sides,.5) for i in range(sides)])
    mesh_object("Faceted grip pommel",verts,faces,(BRONZE,EDGE_BRONZE),slots,uvs,root)


def make_handle(root, z, leather, compact=False):
    top = z - (.46 if compact else .50)
    shaft_radius = .089 if compact else .075
    cylinder("Gunmetal shaft",(0,0,top*.5),shaft_radius,top,SHAFT,root)
    grips = [(.073,top)] if compact else [(.15,.15+top*.28),(top-.062-top*.23,top-.062)]
    for index,(lo,hi) in enumerate(grips):
        radius = shaft_radius + (.018 if compact else .021)
        cylinder(f"Leather grip {index+1}",(0,0,(lo+hi)*.5),radius,hi-lo,leather,root)
        for angle_sign in (-1,1):
            helix = []
            for i in range(129):
                t = i/128
                angle = angle_sign*(2.15 if compact else 2.85)*TAU*t + .30
                r = radius if angle_sign == 1 else radius-.002
                helix.append((r*math.cos(angle),r*math.sin(angle),lo+.013+(hi-lo-.026)*t))
            tube("Tooled leather overlap",helix,.0046,LEATHER_EDGE,root,sides=5)
        for bound in (lo,hi):
            cylinder("Grip binding",(0,0,bound),radius+.011,.035,EDGE_BRONZE,root)
        group(f"Grip_{'Main' if index == 0 else 'Offhand'}",root.users_collection[0],root,(0,0,(lo+hi)/2))
    pommel(root,compact)


def mirrored(points, sign):
    return [(x*sign, z) for x, z in points]


def section_surface(frame, stations, finish, s, t, wing=False):
    """Position and thickness of the mineral front; the back uses the same mold."""
    point = guide.painted_xy(stations, s, t, wing)
    x, z = guide.local_point(frame, point)
    texture = PAINT_HEIGHT[finish.name]
    relief = float(texture[round(float(t)*(SIZE-1)), round(float(s)*(SIZE-1))])
    cross = max(0., 4*t*(1-t))
    if frame == "slate":
        # Fractured corners, broad steep top facet and a heavy rectangular section.
        x = .349 + .635*s + .020*(1-cross)*np.cos(s*8) + .007*np.sin(27*t+3*s)
        z = (t-.5)*(.728-.045*(1-s)**5) + .008*np.sin(s*14)*abs(2*t-1)**2
        depth = .170 + .099 * min(1., t/.12, (1-t)/.14) + .019*relief
    else:
        x += .075*max(0.,1-s/.20)**2
        relief_amount = .002 if finish == CRYSTAL else .009
        depth = .088 + .048*cross + .024*np.sin(np.pi*s) + relief_amount*relief - .052*max(0.,1-s/.28)
        if finish == CRYSTAL:
            # Large planar ridges run through the glass independently of its painted inclusions.
            depth += .011*(1-abs((s*3.4+t*1.8)%1*2-1))
    return float(x), float(z), float(depth)


def cast_cheek(root, name, z, frame, stations, finish, sign, wing=False):
    rows = 47 if frame == "slate" else 43
    stride = 15
    vertices, faces, slots, uvs = [], [], [], []
    for side in (-1, 1):
        for row in range(rows):
            s = np.array(row/(rows-1))
            for col in range(stride):
                t = np.array(col/(stride-1))
                x, h, depth = section_surface(frame, stations, finish, s, t, wing)
                vertices.append((sign*x, side*depth, z+h))

    def face(indices, slot, coords):
        faces.append(indices)
        slots.append(slot)
        uvs.append(coords)

    layer = rows*stride
    for side in range(2):
        base = side*layer
        for row in range(rows-1):
            for col in range(stride-1):
                a = base+row*stride+col
                quad = [a, a+stride, a+stride+1, a+1]
                uv = [(r/(rows-1), c/(stride-1)) for r,c in
                      ((row,col),(row+1,col),(row+1,col+1),(row,col+1))]
                # Split the sculpted surfaces explicitly, keeping identical geometry in FBX/glTF.
                tris = ((0,1,2),(0,2,3)) if (row+col)%2 else ((0,1,3),(1,2,3))
                for tri in tris:
                    face([quad[k] for k in tri], 0, [uv[k] for k in tri])
    outline = ([r*stride for r in range(rows)]
               + [(rows-1)*stride+c for c in range(1,stride)]
               + [r*stride+stride-1 for r in reversed(range(rows-1))]
               + list(reversed(range(1,stride-1))))
    for a,b in zip(outline, outline[1:]+outline[:1]):
        ra, ca = divmod(a, stride)
        rb, cb = divmod(b, stride)
        face([a,b,b+layer,a+layer], 0,
             [(ra/(rows-1), .06+ca/stride*.67), (rb/(rows-1), .06+cb/stride*.67),
              (rb/(rows-1), .28+cb/stride*.67), (ra/(rows-1), .28+ca/stride*.67)])
    obj = mesh_object(name, vertices, faces, (finish,),slots,uvs,root)
    for polygon in list(obj.data.polygons)[:4*(rows-1)*(stride-1)]:
        polygon.use_smooth = polygon.material_index == 0 and finish != CRYSTAL
    return obj


def hammer_head(root, z):
    for sign in (-1, 1):
        cast_cheek(root, "Hewn slate block", z, "slate", guide.SLATE, SLATE_LEFT if sign < 0 else SLATE, sign)
        pad = [(.921,-.377), (1.072,-.395), (1.18,-.305), (1.18,.309),
               (1.089,.402), (.938,.393), (.900,.324), (.899,-.298)]
        plate("Forged octagonal impact shoe", mirrored(pad, sign), z, .595, STEEL, STEEL, root,
              bevel=.047)
        for side in (-1, 1):
            for h in (-.244,.247):
                rivet(root, sign*1.028, side*.305, z+h, .032, side)
        group(f"Impact_{'Left' if sign < 0 else 'Right'}", root.users_collection[0], root, (sign*1.18, 0, z))


def rivet(root, x, y, z, radius, side):
    cylinder("Countersunk rivet seat", (x,y,z), radius*1.16, .013, DARK_BRONZE,
             root, axis_y=True, flat=True, sides=12)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=8, radius=1,
                                         location=(x,y+side*.007,z))
    obj = part(bpy.context.object, "Peened bronze pin", EDGE_BRONZE, root, smooth=True)
    obj.scale = (radius, radius*.52, radius)


def wing_tip(root, z, sign, cap, finish):
    # Wrap a solid metal shoe over both sides and across the blunt outer face.
    vertices, faces, slots, uvs = [], [], [], []
    rows = 17
    for i in range(rows):
        t = np.array(i/(rows-1))
        x,h,d = section_surface("opal", guide.WING, finish, np.array(1.), t, True)
        reach = np.interp(t,(0,.20,.48,.76,1),(.035,.095,.135,.111,.035))
        drop = .032*(1-t)
        profile = [(x-.012,-d-.009,h), (x+.032,-d-.019,h-drop),
                   (x+reach,-d*.76,h-drop), (x+reach+.020,0,h-drop+.009),
                   (x+reach,d*.76,h-drop), (x+.032,d+.019,h-drop),(x-.012,d+.009,h)]
        vertices.extend((sign*a,b,z+c) for a,b,c in profile)
    stride = 7
    for i in range(rows-1):
        for j in range(stride):
            k = (j+1)%stride
            faces.append((i*stride+j,i*stride+k,(i+1)*stride+k,(i+1)*stride+j))
            slots.append(1 if j in (1,4) else 0)
            uvs.append(((0,0),(1,0),(1,1),(0,1)))
    for row in (0,rows-1):
        faces.append(tuple(row*stride+j for j in range(stride)))
        slots.append(0)
        uvs.append([(j/stride,.5) for j in range(stride)])
    return mesh_object("Faceted wing end shoe",vertices,faces,(cap,EDGE_BRONZE if cap != STEEL else SILVER),slots,uvs,root)


def wing_rail(root, sign, z, finish, t, start, stop, radius, material, name):
    for side in (-1,1):
        path = []
        for s in np.linspace(start, stop, 30):
            x,h,depth = section_surface("opal", guide.WING, finish, s, np.array(t), True)
            path.append((sign*x, side*(depth+.001), z+h))
        tube(name,path,radius,material,root)


def inlay_on_wing(root, sign, z, finish, paint, pixel_path, material, radius):
    # Locate the painted seam in wing UVs, then bed the metal into its sculpted face.
    axis = np.linspace(0,1,128)
    ss,tt = np.meshgrid(axis,axis)
    paint_xy = guide.painted_xy(paint, np.clip(ss,.023,.965), .045+.90*tt, True)
    uv = []
    for x,y in pixel_path:
        j,i = np.unravel_index(np.argmin((paint_xy[...,0]-x)**2+(paint_xy[...,1]-y)**2), ss.shape)
        uv.append((ss[j,i],tt[j,i]))
    controls = np.asarray(sorted(uv))
    sampled = np.linspace(controls[0,0],controls[-1,0],63)
    signal = INLAY_SIGNAL[finish.name]
    heights = []
    for s in sampled:
        guess = np.interp(s,controls[:,0],controls[:,1])
        candidates = np.linspace(max(.02,guess-.13),min(.98,guess+.13),46)
        score = signal[(candidates*(SIZE-1)).astype(int),round(s*(SIZE-1))] - .32*abs(candidates-guess)
        heights.append(candidates[np.argmax(score)])
    heights = np.convolve(np.pad(heights,2,mode="edge"),[.08,.22,.40,.22,.08],mode="valid")
    for side in (-1,1):
        path = []
        for s,t in zip(sampled,heights):
            x,h,d = section_surface("opal",guide.WING,finish,s,t,True)
            path.append((sign*x,side*(d+radius*.12),z+h))
        tube("Cast surface inlay",path,radius,material,root, sides=8)


def boomerang_head(root, z, finish, cap, inlay, jagged):
    for sign in (-1,1):
        cast_cheek(root,"Swept boomerang arm",z,"opal",guide.WING,finish,sign,wing=True)
        wing_tip(root,z,sign,cap,finish)
        wing_rail(root,sign,z,finish,1.,.014,.85,.025,BRONZE,"Upper cast spine")
        wing_rail(root,sign,z,finish,.025,.00,.33,.028,BRONZE,"Short lower reinforcement")
        for s in (.35,.68):
            x,h,d = section_surface("opal",guide.WING,finish,np.array(s),np.array(.96),True)
            for side in (-1,1):
                rivet(root,sign*x,side*(d+.011),z+h,.022,side)
        if inlay:
            if jagged:
                route = [(1331,658),(1358,628),(1363,621),(1391,616),(1406,594),(1440,590)]
                inlay_on_wing(root,sign,z,finish,guide.CRYSTAL_PAINT,route,SILVER,.014)
            else:
                route = [(844,228),(853,218),(866,204),(879,193),(892,186),
                         (906,180),(919,177),(935,177),(950,180),(964,185)]
                inlay_on_wing(root,sign,z,finish,guide.OPAL_PAINT,route,OPAL,.006)
        x,h,_ = section_surface("opal",guide.WING,finish,np.array(1.),np.array(.48),True)
        group(f"Impact_{'Left' if sign < 0 else 'Right'}",root.users_collection[0],root,
              (sign*(x+.155),0,z+h-.032*.52+.009))


def cast_blade(root, z, sign, frame, stations, mineral, steel):
    curves = blade_curves(stations)
    count = len(curves)
    inner, seam, cutting = (curves[:,k] for k in range(3))
    points = [*inner,*seam,*cutting]
    # The deep hooks double back in projection. Triangulate their actual outline
    # with a constrained edge at the metal bevel, independently of the UV atlas.
    cheek = list(range(count)) + list(reversed(range(count,2*count)))
    bevel_loop = list(range(count,2*count)) + list(reversed(range(2*count,3*count)))
    x0,y0,x1,y1 = guide.BLADE_RECTS[frame]
    ys,xs = np.mgrid[y0+2:y1:5,x0+2:x1:5]
    inside = inside_outline(xs,ys,np.concatenate((inner,cutting[::-1])))
    points.extend(np.column_stack((xs[inside],ys[inside])))
    constraints = {tuple(sorted((a,b))) for loop in (cheek,bevel_loop)
                   for a,b in zip(loop,loop[1:]+loop[:1])}
    verts2d,_,triangles,_,_,_ = delaunay_2d_cdt(
        [Vector(p) for p in points],sorted(constraints),[],0,1e-5)
    centers = np.asarray(verts2d)[np.asarray(triangles)].mean(axis=1)
    in_stone = inside_outline(*centers.T,np.concatenate((inner,seam[::-1])))
    in_metal = inside_outline(*centers.T,np.concatenate((seam,cutting[::-1])))
    front = [(tuple(tri),int(metal)) for tri,stone,metal in zip(triangles,in_stone,in_metal)
             if stone or metal]
    if not front or any(len(tri) != 3 for tri,_ in front):
        raise ValueError(f"Invalid cutting bevel triangulation: {frame}")
    edges = Counter(tuple(sorted((a,b))) for tri,_ in front for a,b in zip(tri,tri[1:]+tri[:1]))
    border = [edge for edge,count in edges.items() if count == 1]
    uv, xyz = [],[]
    def distance(p, line):
        a,b = line[:-1],line[1:]
        d = b-a
        t = np.clip(np.sum((p-a)*d,axis=1)/np.maximum(1e-8,np.sum(d*d,axis=1)),0,1)
        return np.min(np.linalg.norm(p-(a+t[:,None]*d),axis=1))
    for position in verts2d:
        p = np.array(position)
        u,v = (p[0]-x0)/(x1-x0),(y1-p[1])/(y1-y0)
        x,h = guide.local_point(frame,p)
        edge_dist, seam_dist = distance(p,cutting),distance(p,seam)
        inner_dist = distance(p,inner)
        is_bevel = bool(inside_outline(p[0],p[1],np.concatenate((seam,cutting[::-1]))))
        relief = PAINT_HEIGHT[mineral.name][round(np.clip(v,0,1)*(SIZE-1)),round(np.clip(u,0,1)*(SIZE-1))]
        depth = .084 + .043*min(1.,inner_dist/16.) + .009*relief
        if is_bevel or edge_dist < .001:
            # At the shared UV seam the two materials retain a common height.
            depth = .009 + (depth-.009)*edge_dist/max(.001,edge_dist+seam_dist)
        depth *= min(1.,.26+min(np.linalg.norm(p-cutting[0]),np.linalg.norm(p-cutting[-1]))/17.)
        uv.append((u,v))
        xyz.append((sign*x,depth,z+(sign*h if frame == "violet" else h)))
    mesh_verts = [(x,side*d,h) for side in (-1,1) for x,d,h in xyz]
    n = len(xyz)
    faces,slots,uvs = [],[],[]
    for offset in (0,n):
        for tri,material in front:
            faces.append(tuple(i+offset for i in tri))
            slots.append(material)
            uvs.append([uv[i] for i in tri])
    for a,b in border:
        faces.append((a,b,b+n,a+n))
        slots.append(int(distance(np.asarray(verts2d[a]),cutting)<.01 and distance(np.asarray(verts2d[b]),cutting)<.01))
        uvs.append((uv[a],uv[b],(uv[b][0],uv[b][1]+.10),(uv[a][0],uv[a][1]+.10)))
    name = "Swept Damascus horn" if frame == "violet" else "Bearded ironstone cheek"
    obj = mesh_object(name,mesh_verts,faces,(mineral,steel),slots,uvs,root)
    for face in list(obj.data.polygons)[:2*len(front)]:
        face.use_smooth = True
    # Keep a clean, ground bevel break across the polished cutting edge.
    mat_edges = {}
    for tri,slot in front:
        for a,b in zip(tri,tri[1:]+tri[:1]):
            key = tuple(sorted((a,b)))
            mat_edges[key] = mat_edges.get(key,0) | (slot+1)
    for edge in obj.data.edges:
        a,b = edge.vertices
        if (a < n) == (b < n) and mat_edges.get(tuple(sorted((a%n,b%n)))) == 3:
            edge.use_edge_sharp = True


def axe_head(root, z, rotating):
    for sign in (-1,1):
        if rotating:
            cast_blade(root,z,sign,"violet",guide.SPIN,LAMINATE,VIOLET_STEEL)
            for side in (-1,1):
                rivet(root,sign*.36,side*.161,z+sign*.026,.044,side)
            frame,stations = "violet",guide.SPIN
        else:
            cast_blade(root,z,sign,"wine",guide.AXE,IRONSTONE_LEFT if sign < 0 else IRONSTONE,CHAMPAGNE)
            box("Keyed blade socket",(sign*.367,0,z+.028),(.149,.348,.396),BRONZE,root,.023,sign*.056)
            for side in (-1,1):
                rivet(root,sign*.366,side*.18,z-.038,.034,side)
            frame,stations = "wine",guide.AXE
        x,h = max(guide.local_point(frame,p) for p in blade_curves(stations)[:,2])
        impact = (sign*x,0,z+(sign*h if rotating else h))
        group(f"Impact_{'Left' if sign < 0 else 'Right'}",root.users_collection[0],root,impact)


def build_variant(scene, name, kind, title, finish=None, cap=None, inlay=None, jagged=False):
    collection = bpy.data.collections.new(name)
    scene.collection.children.link(collection)
    root = group("Weapon root", collection)
    root["stage"] = title
    root["art_reference"] = "gravihammer-progression-reworked.png"
    z = {"boomerang":.88, "hammer":2.25, "axe":2.48, "rotation":2.30}[kind]
    make_handle(root, z, TAN if kind == "hammer" else WINE if kind == "axe" else PLUM, kind == "boomerang")
    if kind == "hammer":
        hammer_head(root, z)
    elif kind == "boomerang":
        boomerang_head(root, z, finish, cap, inlay, jagged)
    else:
        axe_head(root, z, kind == "rotation")
    make_hub(root,z,{"boomerang":.397,"hammer":.422,"axe":.374,"rotation":.380}[kind],kind)
    group("Core_Origin", collection, root, (0, 0, z))
    return root


def validate_meshes(collection):
    import bmesh
    triangles = 0
    for obj in collection.all_objects:
        if obj.type != "MESH":
            continue
        mesh = obj.data
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        is_closed = all(edge.is_manifold for edge in bm.edges)
        bm.normal_update()
        volume = bm.calc_volume(signed=True)
        if not is_closed or volume <= 1e-8:
            bm.free()
            raise ValueError(f"{collection.name}/{obj.name}: invalid closed part ({volume})")
        bm.to_mesh(mesh)
        bm.free()
        if not mesh.uv_layers:
            raise ValueError(f"{obj.name} has no UVs")
        mesh.calc_loop_triangles()
        triangles += len(mesh.loop_triangles)
    return triangles


def export_variant(name, root):
    collection = root.users_collection[0]
    count = validate_meshes(collection)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in collection.objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.gltf(filepath=str(GLB / f"{name}.glb"), export_format="GLB",
                              use_selection=True, export_apply=True, export_animations=False)
    bpy.ops.export_scene.fbx(filepath=str(FBX / f"{name}.fbx"), use_selection=True,
                             bake_anim=False, add_leaf_bones=False, use_mesh_modifiers=True,
                             object_types={"MESH", "EMPTY"}, axis_forward="-Z", axis_up="Y",
                             apply_unit_scale=True, path_mode="COPY", embed_textures=True)
    return {"name": name, "meshParts": sum(o.type == "MESH" for o in collection.all_objects),
            "sourceTriangles": count}


def facing(obj, at):
    obj.rotation_euler = (Vector(at) - obj.location).to_track_quat("-Z", "Y").to_euler()


def lamp(scene, name, xyz, look, power, color, size):
    data = bpy.data.lights.new(name, "AREA")
    data.energy, data.color = power, color
    data.shape, data.size = "DISK", size
    light = bpy.data.objects.new(name, data)
    scene.collection.objects.link(light)
    light.location = xyz
    facing(light, look)


def label(scene, content, xyz, font, mat, size):
    curve = bpy.data.curves.new(content, "FONT")
    curve.body, curve.size, curve.align_x = content, size, "CENTER"
    if font:
        curve.font = font
    obj = bpy.data.objects.new(content, curve)
    scene.collection.objects.link(obj)
    obj.location = xyz
    obj.rotation_euler.x = math.pi / 2
    curve.materials.append(mat)


def present(scene, variants):
    # Use the same meshes for the render and the exports. The authored parts stay editable.
    slots = [(-3.19,.38),(0,1.02),(3.48,1.02),
             (-3.16,-3.38),(.39,-3.38),(3.48,-2.53)]
    angles = [(9,-11,-13),(5,0,-2),(5,0,-2),
              (5,-12,-6),(5,-12,-4),(5,0,-2)]
    for root, (x,z), euler in zip(variants, slots, angles):
        root.location = (x, 0, z)
        root.rotation_euler = Euler(tuple(math.radians(v) for v in euler))

    font_path = Path("C:/Windows/Fonts/georgia.ttf")
    font = bpy.data.fonts.load(str(font_path)) if font_path.exists() else None
    ink = surface("Preview labels", (.76, .64, .49), roughness=.84, glow=1.5)
    for index, root in enumerate(variants):
        label_z = 3.35 if index < 3 else .115
        label(scene, root["stage"] if font else root.users_collection[0].name,
              ((index%3-1)*3.48, .14, label_z), font, ink, .25)

    cam_data = bpy.data.cameras.new("Orthographic gallery")
    cam = bpy.data.objects.new("Orthographic gallery", cam_data)
    scene.collection.objects.link(cam)
    cam.location, cam.rotation_euler = (0, -22, .045), (math.pi/2, 0, 0)
    cam_data.type, cam_data.ortho_scale = "ORTHO", 10.92
    scene.camera = cam
    scene.world.use_nodes = True
    world = scene.world.node_tree
    ambience = world.nodes.get("Background")
    ambience.inputs["Color"].default_value = (.19, .21, .33, 1)
    ambience.inputs["Strength"].default_value = .24
    backdrop = world.nodes.new("ShaderNodeBackground")
    backdrop.inputs["Color"].default_value = (.012, .009, .023, 1)
    selection = world.nodes.new("ShaderNodeMixShader")
    camera_ray = world.nodes.new("ShaderNodeLightPath")
    world.links.new(camera_ray.outputs["Is Camera Ray"], selection.inputs[0])
    world.links.new(ambience.outputs[0], selection.inputs[1])
    world.links.new(backdrop.outputs[0], selection.inputs[2])
    world.links.new(selection.outputs[0], world.nodes.get("World Output").inputs["Surface"])
    lamp(scene, "Warm key", (-3,-6,6), (0,0,0), 1030, (1,.78,.65), 3.9)
    lamp(scene, "Neutral fill", (5,-5,2), (0,0,-.8), 480, (.75,.80,1), 5)
    lamp(scene, "Violet rim", (.8,2,5), (0,0,0), 910, (.72,.57,1), 4)
    lamp(scene, "Lower softbox", (-2,-4,-5), (0,0,-1), 195, (1,.68,.65), 4)
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 28
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1800, 1300
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = str(OUTPUT / "Model-Sheet.png")
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.exposure = -.23
    scene.render.film_transparent = False
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                area.spaces.active.region_3d.view_perspective = "CAMERA"
                area.spaces.active.overlay.show_overlays = False
                area.spaces.active.shading.color_type = "MATERIAL"


def main():
    scene = bpy.context.scene
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for empty in list(bpy.data.collections):
        bpy.data.collections.remove(empty)
    scene.name = "Astral | Gravihammer progression"
    scene.unit_settings.system = "METRIC"
    bpy.context.preferences.filepaths.save_version = 0
    variants = (
        ("01-Gravihammer", "hammer", "I  Гравимолот", ()),
        ("02-Boomerang", "boomerang", "II  Бумеранг", (MOON, EDGE_BRONZE, OPAL, False)),
        ("03-Airburst", "boomerang", "III  Взрыв", (SLAG, COPPER, None, False)),
        ("04-Axe", "axe", "II  Топор", ()),
        ("05-Rotation", "rotation", "III  Вращение", ()),
        ("06-Ricochet", "boomerang", "III  Рикошет", (CRYSTAL, STEEL, SILVER, True)),
    )
    data, roots = [], []
    for name, kind, title, args in variants:
        root = build_variant(scene, name, kind, title, *args)
        roots.append(root)
        data.append(export_variant(name, root))
    present(scene, roots)
    bpy.ops.object.select_all(action="DESELECT")
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT / "Gravihammer-Progression.blend"))
    (OUTPUT / "manifest.json").write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
    bpy.ops.render.render(write_still=True)


SLATE, MOON, SLAG, CRYSTAL, IRONSTONE, LAMINATE, CORE, SLATE_LEFT, IRONSTONE_LEFT = material_library()
def fitting_material(name, low, high, metal, rough, leather=False):
    rng = np.random.default_rng(1842)
    v,u = np.mgrid[:SIZE,:SIZE] / SIZE
    def noise(freq):
        values = rng.random((freq+1,freq+1))
        x,y = u*freq,v*freq
        ix,iy = x.astype(int),y.astype(int)
        fx,fy = x-ix,y-iy
        return ((values[iy,ix]*(1-fx)+values[iy,ix+1]*fx)*(1-fy)
                +(values[iy+1,ix]*(1-fx)+values[iy+1,ix+1]*fx)*fy)
    coarse, fine = noise(8), noise(60)
    grain = .55*coarse+.24*fine+.21*rng.random(u.shape)
    if leather:
        crease = np.exp(-18*abs(np.sin(TAU*(v*3.1+u*.9+.19*fine))))
        grain = grain*.9-crease*.25 + .09
    else:
        grain += .05*np.sin(640*v+15*fine+3*np.cos(17*u))
    return textured(name, (.25,.13,.07), mix(low,high,grain), .31+.35*grain, metal,rough)


BRONZE = fitting_material("08-Hammered-Bronze",(.30,.135,.073),(.78,.49,.28),.66,.39)
EDGE_BRONZE = surface("Cut bronze", (.47,.234,.107), .73, .30)
DARK_BRONZE = surface("Oxidized bronze recess",(.12,.053,.028),.65,.44)
SHAFT = surface("Blackened gunmetal", (.045, .047, .064), .72, .36)
STEEL = fitting_material("09-Strike-Steel",(.23,.222,.25),(.56,.52,.53),.74,.39)
COPPER = surface("Oxidized copper", (.46, .19, .083), .73, .37)
CHAMPAGNE = surface("Champagne steel bevel", (.78, .60, .36), .72, .30)
VIOLET_STEEL = surface("Violet-silver bevel", (.56, .38, .70), .76, .27)
TAN = fitting_material("10-Saddle-Hide",(.19,.064,.037),(.52,.266,.16),.02,.54,True)
WINE = fitting_material("11-Burgundy-Hide",(.16,.033,.068),(.47,.14,.21),.02,.52,True)
PLUM = fitting_material("12-Plum-Hide",(.105,.039,.115),(.32,.15,.30),.02,.55,True)
LEATHER_EDGE = surface("Impressed leather seam",(.038,.015,.021),.03,.60)
AMBER = surface("Amber orbit", (1,.22,.021), .09,.23,4.8)
OPAL = surface("Opal inlay", (.21, .70, 1), .3, .31, .8)
SILVER = surface("Silver inlay", (.68, .78, .82), .83, .28)

main()
