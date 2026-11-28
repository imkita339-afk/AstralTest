"""WasteTank authoring used by both the full environment export and --waste-tank."""
import math
import random

import bpy
from mathutils import Vector


TAU = math.tau
CAST, ENAMEL, BAND, BRASS, STEEL, GASKET, IRON, OCHRE = range(8)


def materials(art, library, specs):
    # The native shaders share the packed flow/streak map. The Blender source
    # uses a tinted transmission material so it is also legible without Unity.
    flow = 'env_v2_TankFlow.png'
    metal = 'env_v2_TankMetal'
    settings = [
        ('TankMetal', (.32, .22, .16), .36, .55, 1, metal+'_BaseColor.png', metal+'_Normal.png', None),
        ('TankGlass', (.60, .82, .77), .10, 0, .16, flow, 'env_v2_Glass_Normal.png', 'WasteTankGlass'),
        ('TankFluid', (.22, .58, .19), .18, 0, .70, flow, 'env_v2_Waste_Normal.png', 'WasteTankLiquid'),
        ('TankSuspension', (.60, .78, .19), .36, 0, .90, flow, 'env_v2_Waste_Normal.png', 'WasteTankSuspension'),
    ]
    for key, color, rough, metallic, alpha, albedo, normal, shader in settings:
        name = 'env_v2_' + key
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        library[key] = mat
        specs[key] = dict(name=name, color=color, roughness=rough, metallic=metallic, alpha=alpha,
                          emission=0, albedo=albedo, normal=normal)
        mat.diffuse_color = (*color, alpha)
        mat.use_nodes = True
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        nodes.clear()
        output = nodes.new('ShaderNodeOutputMaterial')
        bs = nodes.new('ShaderNodeBsdfPrincipled')
        links.new(bs.outputs['BSDF'], output.inputs['Surface'])
        bs.inputs['Base Color'].default_value = (*color, 1)
        bs.inputs['Metallic'].default_value = metallic
        bs.inputs['Roughness'].default_value = rough
        if shader:
            specs[key].update(shader=shader, linear_albedo=True)
            mat.surface_render_method = 'DITHERED'
            bs.inputs['Alpha'].default_value = alpha
            bs.inputs['Transmission Weight'].default_value = .55 if key == 'TankGlass' else .12
            bs.inputs['IOR'].default_value = 1.49 if key == 'TankGlass' else 1.34
        else:
            specs[key]['metallic_map'] = metal+'_MetallicSmoothness.png'
            for filename, space, target in [(albedo, 'sRGB', 'Base Color'), (normal, 'Non-Color', 'Normal'),
                                            (specs[key]['metallic_map'], 'Non-Color', 'Metallic')]:
                texture = nodes.new('ShaderNodeTexImage')
                old_image = bpy.data.images.get(filename)
                if old_image and old_image.users == 0:
                    bpy.data.images.remove(old_image)
                texture.image = bpy.data.images.load(str(art/'Textures'/filename), check_existing=False)
                texture.image.colorspace_settings.name = space
                if target == 'Normal':
                    bump = nodes.new('ShaderNodeNormalMap')
                    bump.inputs['Strength'].default_value = .62
                    links.new(texture.outputs['Color'], bump.inputs['Color'])
                    links.new(bump.outputs['Normal'], bs.inputs[target])
                elif target == 'Metallic':
                    channels = nodes.new('ShaderNodeSeparateColor')
                    links.new(texture.outputs['Color'], channels.inputs[0])
                    links.new(channels.outputs['Red'], bs.inputs[target])
                    invert = nodes.new('ShaderNodeMath')
                    invert.operation = 'SUBTRACT'
                    invert.inputs[0].default_value = 1
                    links.new(texture.outputs['Alpha'], invert.inputs[1])
                    links.new(invert.outputs[0], bs.inputs['Roughness'])
                else:
                    links.new(texture.outputs['Color'], bs.inputs[target])


def strip_v(row, t):
    # Inset both ends to leave a gutter for the lower mips.
    return (row + .055 + .89 * t) / 8


def plated(ob, row):
    """Planar fabricator UVs for the relatively small feet, nuts and braces."""
    data = ob.data
    uv = data.uv_layers.active or data.uv_layers.new(name='TankTrim')
    for face in data.polygons:
        axis = max(range(3), key=lambda k: abs(face.normal[k]))
        u, v = [(1, 2), (0, 2), (0, 1)][axis]
        points = [data.vertices[i].co for i in face.vertices]
        low, high = min(p[v] for p in points), max(p[v] for p in points)
        for li, p in zip(face.loop_indices, points):
            uv.data[li].uv = ((4+648*(.45+p[u]*.27))/1024, strip_v(row, (p[v]-low)/max(high-low, .00001)))
    return ob


def lid_uv(ob):
    data=ob.data
    uv=data.uv_layers.active
    for face in data.polygons:
        if abs(face.normal.z)<.30: continue
        for li in face.loop_indices:
            p=data.vertices[data.loops[li].vertex_index].co
            uv.data[li].uv=((840+p.x*207)/1024,(840+p.y*207)/1024)
    return ob


def build(mesh, sweep, ellipsoid):
    def ring(name, profile, row, segments=40, center=(0, 0), material='TankMetal'):
        vertices, faces = [], []
        for radius, z in profile:
            for i in range(segments):
                a = TAU*i/segments
                vertices.append((center[0]+radius*math.cos(a), center[1]+radius*math.sin(a), z))
        count = len(profile)
        distances = [0.]
        for j in range(count):
            distances.append(distances[-1]+math.dist(profile[j], profile[(j+1)%count]))
            for i in range(segments):
                k = (i+1)%segments
                faces.append((j*segments+i, j*segments+k, ((j+1)%count)*segments+k, ((j+1)%count)*segments+i))
        ob = mesh(name, vertices, faces, material, smooth=segments>8)
        uv = ob.data.uv_layers.new(name='TankTrim')
        for j in range(count):
            v1, v2 = (distances[k]/distances[-1] for k in (j, j+1))
            if row == BAND:
                # Put the stencil on the upright band face between the two chamfers.
                band_v = [.03,.09,.16,.85,.93,.97,.98,1.]
                v1, v2 = band_v[j:j+2]
            if row is not None:
                v1, v2 = strip_v(row, v1), strip_v(row, v2)
            for i in range(segments):
                face = ob.data.polygons[j*segments+i]
                for li, value in zip(face.loop_indices, [(i/segments,v1),((i+1)/segments,v1),
                                                         ((i+1)/segments,v2),(i/segments,v2)]):
                    u=1-value[0] if row == BAND else value[0]
                    uv.data[li].uv = ((4+648*u)/1024,value[1]) if row is not None else value
        # Split the shading across shoulders, preserve a continuous highlight
        # around the circumference and across the shallow curves of the dome.
        def section(j):
            return Vector(profile[(j+1)%count])-Vector(profile[j])
        sharp = {j for j in range(count) if section(j-1).angle(section(j)) > math.radians(43)}
        for edge in ob.data.edges:
            j, k = (index//segments for index in edge.vertices)
            if j == k and j in sharp:
                edge.use_edge_sharp = True
        return ob

    def rail(name, angle, levels, row):
        # Chamfered cross-sections with a changing width and stand-off.
        ca, sa = math.cos(angle), math.sin(angle)
        outline = [(-1,-.68),(-.72,-1),(.72,-1),(1,-.68),(1,.68),(.72,1),(-.72,1),(-1,.68)]
        vertices, faces = [], []
        for z, radius, depth, width in levels:
            for x, y in outline:
                r, t = radius+x*depth, y*width
                vertices.append((r*ca-t*sa, r*sa+t*ca, z))
        for j in range(len(levels)-1):
            for i in range(8):
                k = (i+1)%8
                faces.append((j*8+i, j*8+k, (j+1)*8+k, (j+1)*8+i))
        faces += [tuple(reversed(range(8))), tuple((len(levels)-1)*8+i for i in range(8))]
        return plated(mesh(name, vertices, faces, 'TankMetal'), row)

    def nut(name, x, y, z, radius, height, row):
        ring(name, [(radius*.80,z),(radius,z+.006),(radius,z+height-.007),
                    (radius*.82,z+height),(.009,z+height),(.009,z)], row, 6, (x,y))

    # Load-bearing sump with a shadow gap between the six cast feet.
    ring('Recessed drain casting', [(.08,.032),(.58,.032),(.68,.072),(.705,.19),(.79,.23),
                                   (.79,.285),(.64,.312),(.08,.23)], CAST)
    for i in range(6):
        a = TAU*(i+.5)/6
        rail('Flared cast pedestal', a, [(0,.69,.12,.145),(.035,.69,.125,.15),
             (.08,.68,.105,.135),(.145,.65,.08,.088),(.225,.69,.09,.088)], CAST)
    ring('Base plinth and machined shoulder', [(.62,.19),(.82,.19),(.865,.22),(.88,.255),
          (.88,.289),(.856,.305),(.846,.322),(.75,.322)], CAST, 48)
    ring('Base shoulder witness line', [(.848,.28),(.878,.28),(.878,.294),(.848,.297)], STEEL)
    ring('Lower bolted collar', [(.672,.307),(.823,.307),(.852,.328),(.857,.377),(.842,.410),
                                (.783,.423),(.742,.450),(.675,.450)], OCHRE)
    ring('Lower cushioned glass seat', [(.664,.409),(.737,.409),(.75,.424),(.747,.457),
                                       (.724,.473),(.677,.473)], GASKET)
    ring('Ground and polished borosilicate sleeve', [(.683,.422),(.713,.422),(.720,.448),
         (.720,.480),(.715,.500),(.715,1.962),(.722,1.982),(.722,2.010),
         (.711,2.030),(.683,2.030),(.678,2.004),(.682,1.968),(.682,.481),(.677,.449)],
         None, 64, material='TankGlass')
    ring('Upper cushioned glass seat', [(.669,1.965),(.722,1.965),(.749,1.984),
         (.749,2.026),(.73,2.043),(.668,2.043)], GASKET)
    ring('Machined head underside', [(.658,2.006),(.779,2.006),(.817,2.022),(.829,2.049),
                                    (.813,2.063),(.66,2.063)], BRASS)
    # Exposed vertical face is UV-mapped over the stencilled blue-gray service band.
    ring('Removable pressure band', [(.816,2.040),(.855,2.053),(.867,2.073),(.867,2.143),
                                     (.852,2.164),(.823,2.166),(.807,2.145)], BAND, 48)
    ring('Head joint lip', [(.772,2.146),(.822,2.146),(.838,2.159),(.835,2.176),(.785,2.18)], STEEL)
    lid_uv(ring('Pressed enamel head', [(.091,2.398),(.205,2.396),(.339,2.381),(.494,2.342),
         (.627,2.285),(.721,2.222),(.763,2.196),(.791,2.191),(.795,2.175),
         (.765,2.163),(.71,2.172),(.46,2.29),(.09,2.348)], ENAMEL, 48))
    ring('Rolled circumferential weld', [(.688,2.229),(.700,2.229),(.706,2.233),
         (.707,2.240),(.701,2.244)], STEEL, 48)
    for i in range(4):
        a=TAU*(i+.12)/4
        points=[(r*math.cos(a),r*math.sin(a),z) for r,z in
                [(.335,2.382),(.409,2.365),(.510,2.339),(.600,2.300),(.653,2.270)]]
        lid_uv(plated(sweep('Pressed radial swage',points,[.004,.016,.021,.015,.004],'TankMetal',8,2,.44),ENAMEL))
    for i in range(4):
        a = TAU*(i+.49)/4
        rail('Offset tension strap', a, [(.402,.748,.031,.073),(.495,.750,.032,.068),
             (.57,.739,.025,.043),(1.87,.739,.025,.043),(1.946,.749,.032,.066),
             (2.071,.750,.035,.071)], IRON)
        for z in (.413,1.977):
            rail('Socket and keeper', a, [(z,.753,.038,.076),(z+.013,.765,.044,.082),
                 (z+.065,.764,.043,.079),(z+.077,.752,.034,.072)], OCHRE)
    for i in range(8):
        a = TAU*i/8+.105
        ca, sa = math.cos(a), math.sin(a)
        for radius, z in [(.779,.420),(.795,2.166)]:
            x, y = radius*ca, radius*sa
            ring('Steel load washer', [(.017,z-.004),(.052,z-.004),(.057,z+.002),
                 (.053,z+.010),(.017,z+.010)], IRON, 9, (x,y))
            nut('Hex retaining nut', x, y, z+.007, .043, .038, STEEL)
    ring('Valve bonnet foot', [(.060,2.371),(.189,2.371),(.201,2.386),(.199,2.409),
         (.180,2.426),(.124,2.433),(.104,2.458),(.059,2.458)], CAST, 36)
    nut('Brass packing gland', 0, 0, 2.432, .120, .060, BRASS)
    ring('Valve spindle', [(.020,2.484),(.070,2.484),(.070,2.506),(.054,2.514),
         (.054,2.579),(.075,2.584),(.075,2.607),(.020,2.607)], BRASS, 24)
    ring('Three spoke handwheel rim', [(.233,2.587),(.249,2.575),(.271,2.577),
         (.285,2.592),(.285,2.610),(.271,2.625),(.249,2.626),(.231,2.612)], IRON, 48)
    for i in range(3):
        a = TAU*i/3+.3
        points = [(r*math.cos(a+offset),r*math.sin(a+offset),z)
                  for r, offset, z in [(.030,0,2.578),(.114,.10,2.578),(.202,.16,2.593),(.247,.19,2.600)]]
        plated(sweep('Bent wheel spoke',points,[.027,.023,.018,.025],'TankMetal',7,2, .70), IRON)
    nut('Handwheel spindle nut', 0, 0, 2.591, .073, .054, BRASS)

    # A closed liquid surface. UV.y carries the distance to the contact line on
    # both the cap and the side, including the irregular capillary rise.
    radius, steps = .6805, 64
    vertices, faces, distances = [(0,0,.424)], [], [1.]
    def crest(a):
        return 1.463+.023*math.sin(3*a+.31)+.013*math.cos(2*a-.74)
    for r, capillary, base in [(radius,0,.424),(radius,1,None),(.671,.58,None),
                               (.647,.14,None),(.596,0,None),(.46,0,None),(.27,0,None),(.09,0,None)]:
        for i in range(steps):
            a = TAU*i/steps
            z = base if base is not None else 1.463+(crest(a)-1.463)*(r/radius)**2+.034*capillary
            vertices.append((r*math.cos(a),r*math.sin(a),z))
            distances.append(crest(a)+.034-z if base is not None else radius-r)
    middle = len(vertices)
    vertices.append((0,0,1.463))
    distances.append(radius)
    for i in range(steps):
        k=(i+1)%steps
        faces.append((0,1+k,1+i))
        for j in range(7):
            p=1+j*steps
            faces.append((p+i,p+k,p+steps+k,p+steps+i))
        faces.append((1+7*steps+i,1+7*steps+k,middle))
    ob=mesh('Decanted effluent and raised wetting line',vertices,faces,'TankFluid',True)
    uv=ob.data.uv_layers.new(name='ContactDistance')
    for face in ob.data.polygons:
        for li, vi in zip(face.loop_indices,face.vertices):
            uv.data[li].uv=(0 if vi in (0,middle) else ((vi-1)%steps)/steps,distances[vi])
    for edge in ob.data.edges:
        lo, hi=min(edge.vertices),max(edge.vertices)
        if any(start<=lo and hi<start+steps for start in (1,1+steps)):
            edge.use_edge_sharp=True

    rng = random.Random(49275)
    def inclusion(name, pos, scale, bubble):
        ob = ellipsoid(name,pos,scale,'TankSuspension',8 if bubble else 12,4 if bubble else 7)
        phase = rng.uniform(0,TAU)
        uv = ob.data.uv_layers.active
        for v in ob.data.vertices:
            direction=Vector(tuple(v.co[k]/scale[k] for k in range(3)))
            if not bubble:
                wobble=(.13*math.sin(5*direction.x+3*direction.z+phase)
                        +.10*math.cos(6*direction.y-4*direction.z)
                        +.07*math.sin(7*direction.z+4*direction.x))
                v.co *= 1+wobble
        for loop in uv.data:
            if bubble: loop.uv.y += 2
        return ob
    # Curled, translucent sheets of sediment taper into discrete floccules.
    # Their soft width mask is stored in the same mesh channel as the gas ID.
    for plume, (angle, height, width) in enumerate([(1.42,.64,.155),(4.47,.79,.105),(3.1,.32,.12)]):
        vertices, faces, mask = [], [], []
        steps, sides = 20, 8
        for j in range(steps+1):
            t = j/steps
            a = angle+t*(2.28 if plume==1 else -2.72)+.13*math.sin(t*8)
            r = .28+.10*math.sin(t*5.8+angle)
            z = .50+height*t+.024*math.sin(t*9+angle)
            ca, sa = math.cos(a), math.sin(a)
            spread = (.025+math.sin(math.pi*t)**.66)*width*(1+.19*math.cos(t*14+angle))
            for k in range(sides):
                b = TAU*k/sides
                lateral = math.cos(b)*spread
                deep = math.sin(b)*spread*.12
                vertices.append(((r+lateral)*ca-deep*sa,(r+lateral)*sa+deep*ca,
                                 z+lateral*.38*math.sin(t*7+angle)+deep))
                mask.append((t,4.5+.5*math.cos(b)))
        for j in range(steps):
            for k in range(sides):
                v=j*sides+k
                w=j*sides+(k+1)%sides
                faces.append((v,w,w+sides,v+sides))
        faces += [tuple(reversed(range(sides))),tuple(steps*sides+k for k in range(sides))]
        ob=mesh('Shearing sheet of mineral sediment',vertices,faces,'TankSuspension',True)
        uv=ob.data.uv_layers.new(name='SuspensionWidth')
        for face in ob.data.polygons:
            for li,vi in zip(face.loop_indices,face.vertices):uv.data[li].uv=mask[vi]
    for x,y,z,size in [(-.27,.14,.52,.151),(-.23,.21,.60,.087),(.31,-.11,.65,.104),
                       (.23,-.26,.71,.054),(-.23,-.11,.91,.061),(-.30,-.14,.97,.025),
                       (.06,.37,1.19,.039),(.02,.32,1.26,.021)]:
        inclusion('Silt aggregate',(x,y,z),(size,size*.77,size*.68),False)
    for i in range(25):
        a=rng.uniform(0,TAU)
        r=.56*math.sqrt(rng.random())
        s=rng.uniform(.012,.037)
        inclusion('Entrained gas',(r*math.cos(a),r*math.sin(a),rng.uniform(.5,1.41)),(s,s,s*1.08),True)
