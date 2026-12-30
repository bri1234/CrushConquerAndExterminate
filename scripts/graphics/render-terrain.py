"""Bake original terrain scenery from the game's orthographic camera in Blender 5.3."""

from math import cos, sin, tau
from pathlib import Path
import random
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2] / "assets/graphics/terrain"
rng = random.Random(127)
pick = rng.uniform


def material(name, color, grain=0):
    """Make a rough material with optional weathering in object space."""
    mat = bpy.data.materials.new(name)
    if not mat.node_tree:
        mat.use_nodes = True
    nodes = mat.node_tree.nodes
    surface = nodes.get("Principled BSDF")
    surface.inputs["Base Color"].default_value = (*color, 1)
    surface.inputs["Roughness"].default_value = .86
    if grain:
        link = mat.node_tree.links.new
        texture = nodes.new("ShaderNodeTexNoise")
        texture.inputs["Scale"].default_value = grain
        texture.inputs["Detail"].default_value = 6
        texture.inputs["Roughness"].default_value = .75
        ramp = nodes.new("ShaderNodeValToRGB")
        for stop, position, gain in zip(ramp.color_ramp.elements, (.29, .71), (.1, 1.65)):
            stop.position = position
            stop.color = (*(c * gain for c in color), 1)
        link(texture.outputs["Fac"], ramp.inputs[0])
        link(ramp.outputs[0], surface.inputs["Base Color"])
        bump = nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = .5
        bump.inputs["Distance"].default_value = .08
        link(texture.outputs["Fac"], bump.inputs["Height"])
        link(bump.outputs[0], surface.inputs["Normal"])
    return mat


def box(pos, size, mat, angle=0, tilt=0):
    """Create one chipped-edge wall, slab or metal member."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=pos)
    obj = bpy.context.object
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.rotation_euler = (0, tilt, angle)
    obj.data.materials.append(mat)
    bevel = obj.modifiers.new("Edge", "BEVEL")
    bevel.width = min(.016, min(size) / 5)


def mesh(name, vertices, faces, mat):
    """Add an unwrapped solid or double-sided sheet."""
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    data.materials.append(mat)
    return obj


def stone(x, y, z, radius, height, mat):
    """Make a many-sided fractured block with a sloping cap."""
    n = rng.randint(6, 9)
    phase = pick(0, tau)
    ring = [(cos(phase + tau*i/n)*pick(.84, 1.16), sin(phase + tau*i/n)*pick(.8, 1.1))
            for i in range(n)]
    verts = []
    for level, scale in [(0, .94), (.19, 1.04), (.76, .9), (.96, .72)]:
        for u, v in ring:
            verts.append((x + radius*(scale*u + pick(-.1, .1)), y + radius*v*scale,
                          z + height*(level + u*.07 + pick(-.075, .075))))
    faces = [(i, base+(i+1)%n, base+(i+1)%n+n, i+n)
             for base in range(0, 3*n, n) for i in range(base, base+n)]
    faces.append(tuple(range(3*n, 4*n)))
    obj = mesh("Sandstone", verts, faces, mat)
    bevel = obj.modifiers.new("Chips", "BEVEL")
    bevel.width = radius * .032


def cliff():
    """Build a sandstone escarpment with staggered bedding and scree."""
    for i, height in enumerate([.66, 1.23, 1.57, 1.66, 1.41, 1.18, .77]):
        x = (i-3) * .68
        y = pick(-.2, .2)
        for tier in range(3):
            stone(x, y, tier*height*.3, .73-tier*.09, height*.43, rocks[tier])
        stone(x + .17, y-.54, 0, pick(.34, .57), height*pick(.27, .7), rng.choice(rocks))
    for _ in range(63):
        r = pick(.03, .22)
        stone(pick(-2.58, 2.58), pick(-1.25, -.6), 0, r, r*pick(.7, 1.6), rng.choice(rocks))


def ruin():
    """A shell of a two-storey pumping station with a rusted cistern."""
    angle = -.31
    def part(x, y, z, w, d, h, mat, tilt=0):
        """Place one component in the station's local frame."""
        box((x*cos(angle)-y*sin(angle), y*cos(angle)+x*sin(angle), z),
            (w, d, h), mat, angle, tilt)

    part(0, 0, .08, 3.5, 2.25, .16, concrete)
    for x, height in [(-1.49, 2.38), (-.68, 2.26), (.19, 1.83), (1.45, .73)]:
        for y in [-.79, .84]:
            h = height if y > 0 else height * pick(.56, .94)
            part(x, y, h/2, .19, .21, h, concrete)
            for dx in [-.05, .035]:
                part(x+dx, y, h+.11, .018, .023, pick(.27, .48), iron, pick(-.24, .24))
    for y in [-.78, .82]:
        part(-.63, y, .43, 1.76, .16, .6, concrete)
        part(-.63, y-.09, .61, 1.76, .025, .14, paint)
        part(-.63, y, 1.25, 1.95, .18, .24, concrete)
    part(-1.49, 0, 1, .17, 1.65, 1.91, concrete)
    part(-.72, 0, 1.25, 1.82, 1.87, .14, concrete)
    part(-.68, .84, 1.57, 1.77, .16, .52, concrete)
    part(-1.11, .05, 2.18, 1.09, 1.91, .13, concrete, .14)
    for i in range(9):
        part(-.62, i*.19-.8, 2.07, pick(.45, 1.32), .035, .039, iron, .27)
    for z in [.53, .83, 1.13, 1.67, 1.95]:
        part(-1.595, -.18, z, .04, 1.08, .045, iron)
    for z, r, h, mat in [(.74, .49, 1.23, rust), (1.36, .51, .07, iron),
                         (.41, .5, .08, iron), (1.12, .5, .08, iron), (1.43, .23, .12, rust)]:
        bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=r, depth=h, location=(1.03, .22, z))
        bpy.context.object.data.materials.append(mat)
    for i in range(12):
        part(.73+i*.065, -.9, .4-i*.014, .08, .035, .44, paint if i%4 < 2 else iron, .32)
    for _ in range(66):
        x, y = pick(-1.91, 1.93), pick(-1.38, 1.26)
        r = pick(.04, .23)
        stone(x, y, .1 if abs(x)<1.5 and abs(y)<.91 else 0, r, r*pick(.55, 1.5), rng.choice([concrete, iron, *rocks]))
    part(.23, -.45, .81, 1.65, .71, .14, concrete, .73)
    part(.1, -.62, .92, 1.85, .09, .11, rust, .73)


def plant(height, spread):
    """Grow a palm or a spiky rosette with folded leaf blades."""
    if height:
        for i in range(20):
            bpy.ops.mesh.primitive_cone_add(vertices=9, radius1=.087, radius2=.115,
                                            depth=height*.063, location=(.28*(i/20)**2, 0, (i+.5)*height/20))
            bpy.context.object.data.materials.append(bark)
    for i in range(32):
        angle = i*2.4
        reach = pick(.57, 1)*spread*(1-i/48)
        lift = pick(.34, .53)*spread
        end = (i/32 - (.53 if height else .04))*spread
        verts, faces = [], []
        segments = 48 if height else 16
        for j in range(segments+1):
            t = j/segments
            width = (.127 if height else .082)*spread*(sin(t*3.1)**.71)
            if height and j%2:
                width *= pick(.04, .54)
            x = (.26 if height else 0) + cos(angle)*t*reach
            y = sin(angle)*t*reach
            z = height+t*end+4*t*(1-t)*lift*.68
            for d in (-1, 0, 1):
                offset = abs(d)*width*.62
                verts.append((x-d*width*sin(angle)+offset*cos(angle),
                              y+d*width*cos(angle)+offset*sin(angle), z-offset*pick(.62, 1.57)))
            if j:
                for k in (3*j, 3*j+1):
                    faces.append((k-3, k-2, k+1, k))
        mesh("Frond", verts, faces, rng.choice(leaves))


def brush():
    """Dry reeds and green shoots between gravel pockets on the riverbank."""
    for _ in range(22):
        x, y = pick(-.61,.61), pick(-.32,.32)
        h = pick(.15,.43)
        for material in [straw, leaves[0], leaves[2]]:
            vertices, faces = [], []
            for j in range(14):
                a = pick(0, tau)
                w = pick(.006, .021)
                d = pick(.03, .17)
                vertices.extend([(x-w, y, 0), (x+w, y, 0), (x+.067+d*cos(a), y+d*sin(a), h*pick(.34,1))])
                faces.append((3*j, 3*j+1, 3*j+2))
            mesh("Grass", vertices, faces, material)
    for _ in range(27):
        stone(pick(-.68,.68), pick(-.49,.18), 0, pick(.018,.087), pick(.03,.11), rng.choice(rocks))


def beam(start, end, radius, mat):
    """Make a branch, brace or length of pipe."""
    direction = Vector(end)-Vector(start)
    bpy.ops.mesh.primitive_cylinder_add(vertices=10, radius=radius, depth=direction.length,
                                        location=(Vector(start)+Vector(end))/2)
    obj = bpy.context.object
    obj.rotation_euler = direction.to_track_quat("Z", "Y").to_euler()
    obj.data.materials.append(mat)


def tree():
    """A wind-bent broadleaf tree."""
    beam((0,0,0), (.17,0,1.49), .141, bark)
    for i in range(9):
        a = i * 2.4
        reach = pick(.51,.91)
        tip = (reach*cos(a), reach*sin(a), pick(1.33,1.93))
        beam((.11,0,pick(.55,1.14)), tip, .052, bark)
        for j in range(3):
            end = (tip[0]+pick(-.32,.32), tip[1]+pick(-.31,.31), tip[2]+pick(.16,.42))
            beam(tip, end, .022, bark)
            for k in range(4):
                bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=pick(.23,.44),
                    location=Vector(end)+Vector((pick(-.21,.21),pick(-.21,.21),pick(-.19,.19))))
                obj = bpy.context.object
                for v in obj.data.vertices:
                    v.co *= pick(.75,1.25)
                obj.data.materials.append(rng.choice(leaves))
                vertices, faces = [], []
                for j in range(128):
                    p = rng.choice(obj.data.vertices).co + obj.location
                    a = pick(0, tau)
                    w = pick(.03,.085)
                    vertices.extend([p-Vector((w,w*.65,0)),p+Vector((w,0,.03)),
                                     p+Vector((.12*cos(a),.12*sin(a),pick(-.13,.14)))])
                    faces.append((3*j,3*j+1,3*j+2))
                mesh("Leaves",vertices,faces,rng.choice(leaves))


def tower():
    """A rusted elevated water tank with cross-braced legs."""
    for x in (-.61,.61):
        for y in (-.55,.55):
            box((x,y,.98),(.13,.14,1.96),iron)
            beam((x,y,.21),(-x,y,1.73),.041,rust)
            beam((x,y,.21),(x,-y,1.73),.041,rust)
    for z,rad,length,mat in [(1.74,1.05,.15,iron),(2.23,.94,.98,rust),(2.51,.95,.18,paint),(2.77,1,.15,iron)]:
        beam((0,0,z-length/2),(0,0,z+length/2),rad,mat)
    for i in range(10):
        box((-.48,-.97,.25+i*.23),(.4,.055,.05),iron)
    for x in (-.68,-.28):
        box((x,-.97,1.3),(.045,.052,2.6),iron)
    brush()


def desert_ledge(high):
    """Build low, wind-worn shelves with a broken rim and an apron of loose scree."""
    rng.seed(1703 if high else 613)
    shade = [material("Ochre", c, 11) for c in
             [(.19,.071,.022),(.245,.104,.039),(.315,.145,.05),(.39,.192,.075)]]

    def slab(x, y, radius, height, angle, mat):
        """Slope a chipped elliptical cap over narrower, partly buried bedding."""
        n = 12
        ring = [(cos(tau*i/n)*pick(.78,1.1), sin(tau*i/n)*pick(.74,1.12)) for i in range(n)]
        verts = []
        slope = pick(-.22,.22)
        for z,scale in [(-.12,1),(.26,1.02),(.78,.89),(1,.73)]:
            for a,b in ring:
                u = (a*scale + z*.09 + pick(-.04,.04))*radius
                v = b*scale*radius*.68
                verts.append((x + u*cos(angle) - v*sin(angle), y + v*cos(angle) + u*sin(angle),
                              height*(z + a*slope + b*.12 + pick(-.08,.08)) - .014))
        faces = [(base+i,base+(i+1)%n,base+n+(i+1)%n,base+n+i)
                 for base in range(0,3*n,n) for i in range(n)]
        faces.append(tuple(range(3*n,4*n)))
        obj = mesh("Weathered sandstone", verts, faces, mat)
        bevel = obj.modifiers.new("Worn edges", "BEVEL")
        bevel.width = radius*.035

    tilt = .36 if high else -.38
    slab(-.09,.12,.58 if high else .44,.38 if high else .22,tilt,shade[2])
    slab(.33,-.03,.39,.19 if high else .14,tilt+.23,shade[1])
    slab(-.26,-.21,.34,.16,tilt-.36,shade[3])
    for i in range(33):
        a = i*2.4
        r = pick(.43,.75)
        size = pick(.04,.18) if i < 12 else pick(.026,.078)
        slab(r*cos(a),.8*r*sin(a),size,size*pick(.42,.82),tilt+pick(-.65,.65),rng.choice(shade))


def outcrop():
    """A narrow stack of fractured stone for vertical and diagonal cliff runs."""
    for i in range(3):
        stone(.06*i, .2, .28*i, .64-.066*i, .54, rocks[i])
    for i in range(12):
        stone(pick(-.61,.61),pick(-.77,-.32),0,pick(.04,.19),pick(.11,.29),rng.choice(rocks))


def scrap():
    """Discarded drums, rusted steel and concrete on a blocked cell."""
    for x,y,z in [(-.24,.03,.35),(.21,.21,.33),(.33,-.28,.28)]:
        beam((x,y,0),(x,y,z*2),.201,rust)
        for h in (.38,1.56):
            beam((x,y,z*h),(x,y,z*h+.045),.215,iron)
        beam((x,y,z*2),(x,y,z*2+.041),.199,paint)
    box((-.23,-.33,.16),(.84,.24,.21),concrete,-.28,.18)
    for i in range(11):
        stone(pick(-.58,.59),pick(-.59,.48),0,pick(.04,.14),pick(.04,.16),rng.choice(rocks))


def thicket():
    """Broken silhouettes of summer foliage, thorny scrub or a dry hedge."""
    for i in range(14):
        x,y = pick(-.48,.46),pick(-.42,.51)
        h = pick(.23,.67)
        beam((0,0,0),(x,y,h),.028,bark)
        for mat in leaves:
            vertices, faces = [], []
            for j in range(34):
                a = pick(0,tau)
                d = pick(.08,.27)
                z = h + pick(-.124,.13)
                w = pick(.018,.069)
                vertices.extend([(x-w,y,z),(x+w,y,z+.03),(x+d*cos(a),y+d*sin(a),z+pick(.04,.22))])
                faces.append((3*j, 3*j+1, 3*j+2))
            mesh("Leaflets",vertices,faces,mat)


def escarpment():
    """Cut an irregular stepped rim into a continuous band of eroded rock."""
    for i in range(32):
        x = i*.155-2.4
        y = pick(-.11,.1)
        h = (.64 + .32*sin(i*.102)) * pick(.8,1.12)
        for tier in range(3):
            stone(x,y+tier*.15,tier*h*.26,pick(.24,.35),h*.52,rocks[tier])
        for j in range(2):
            stone(x,y-pick(.24,.55),0,pick(.07,.17),pick(.09,.32),rocks[0])


def cactus():
    """Grow a tall ribbed saguaro with an asymmetric fork and a few blossoms."""
    for x,y,z,height,r in [(0,0,0,1.85,.114),(-.32,0,.62,.65,.085),(.3,.04,.94,.67,.071)]:
        if x:
            beam((0,0,z+.045),(x,y,z+.045),r,leaves[0])
        beam((x,y,z),(x,y,z+height),r,leaves[0])
        for i in range(11):
            a = tau*i/11
            u,v = x+r*cos(a),y+r*sin(a)
            beam((u,v,z),(u,v,z+height),.014,leaves[2])
        stone(x,y,z+height-.02,r,.09,leaves[1])
        for i in range(3):
            stone(x+pick(-.04,.04),y,z+height+.03,.031,.065,paint)
    brush()


def prickly_pear():
    """Fan out dusty green pads with sunlit spines and red buds."""
    for side in (-1,0,1):
        for i in range(3):
            x = side*.16*(i+1)
            z = .17+i*.27
            bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2,radius=1,location=(x,0,z))
            obj = bpy.context.object
            obj.scale = (.136,.058,.218)
            obj.rotation_euler = (0,side*.54,pick(-.61,.61))
            obj.data.materials.append(leaves[(i+1)%3])
            for k in range(9):
                stone(x+pick(-.114,.114),-.056,z+pick(-.135,.135),.011,.023,straw)
        stone(x+side*.08,0,z+.15,.048,.095,paint)


def derrick():
    """Assemble a disused timber mine headframe with a rusted winding drum."""
    for x in (-.77,.77):
        for y in (-.55,.55):
            beam((x*1.35,y*1.4,0),(x*.58,y*.72,2.52),.083,bark)
            beam((x*1.35,y*1.4,0),(-x*.81,y,1.74),.042,rust)
            beam((x*1.35,y*1.4,0),(x*.81,-y,1.74),.035,iron)
        for i in range(8):
            box((x*.88,0,.27*i+.1),(.12,1.34,.067),bark,tilt=.17)
    for i in range(10):
        box((i*.16-.72,0,2.39),(.148,1.22,.11),bark,tilt=pick(-.18,.18))
    beam((-.34,0,2.55),(.34,0,2.55),.32,rust)
    for x in (-.35,.35):
        beam((x,0,2.55),(x+.043,0,2.55),.39,iron)
    for i in range(38):
        r = pick(.08,.38)
        stone(pick(-1.72,1.72),pick(-.96,.9),0,r,r*.79,rng.choice(rocks))
    box((0,-.84,.46),(2.14,.11,.21),rust,tilt=.36)


def conifer():
    """Layer drooping, deeply serrated fans of needles on an exposed trunk."""
    beam((0,0,0),(0,0,2.67),.076,bark)
    for j in range(12):
        h = .95+j*.158
        for k in range(7):
            a = k*tau/7+j*2.41
            r = (.93-.065*j)*pick(.69,1.19)
            vertices,faces = [],[]
            needles,tips = [],[]
            for i in range(18):
                t = i/17
                w = r*(1-t)*pick(.04,.44)
                p = Vector((r*t*cos(a),r*t*sin(a),h-r*t*.45+.071*t*t))
                d = Vector((-sin(a),cos(a),-.46))
                vertices.extend([p-w*d+Vector((0,0,-w*.94)),p+Vector((0,0,.056)),p+w*d])
                for side in (-1,1):
                    start = p + side*w*d
                    offset = Vector((cos(a),sin(a),-.8))*pick(.06,.17)
                    n = len(needles)
                    needles.extend([start, p+Vector((0,0,.022)), start+offset])
                    tips.append((n,n+1,n+2))
                if i:
                    for m in (i*3,i*3+1):
                        faces.append((m-3,m-2,m+1,m))
            mesh("Needles",vertices,faces,rng.choice(leaves))
            mesh("Twigs",needles,tips,rng.choice(leaves))


def caldera():
    """A low volcanic vent with fractured black ribs around a glowing core."""
    stone(0,0,2.1,.71,.22,lava)
    for i in range(35):
        a = i*tau/35
        h = pick(2.07,2.61)
        for j in range(4):
            r = .81+j*.36
            stone(r*cos(a),r*sin(a)*.78,0,pick(.167,.333),h*(1-j*.248),rng.choice(rocks[:2]))
            if i%3 == 0:
                stone(r*cos(a),r*sin(a)*.78,.42*h*(1-j*.245),.142,h*.4*(1-j*.231),rocks[2])
        if i%7 == 0:
            previous = (.53*cos(a),.42*sin(a),2.29)
            for k in range(16):
                angle = a + .055*sin(k*.83) + pick(-.034,.034)
                r = .69+k*.096
                point = (r*cos(angle),r*.78*sin(angle),min(2.28,2.77-k*.171))
                beam(previous,point,pick(.056,.118),lava)
                previous = point


def tenement():
    """Build a bombed brick tenement with broken floors and open windows."""
    for floor in range(4):
        z = floor*.77
        size = 5 if floor < 2 else 7-floor
        box((-.32*(5-size),0,z+.08),(.64*size,1.73,.14),concrete)
        for i in range(size):
            x = -.64*2+.64*i
            for y in (-.82,.82):
                box((x,y,z+.21),(.64,.13,.3),brick)
                box((x-.244,y,z+.54),(.16,.13,.53),brick)
                box((x+.08,y,z+.36),(.48,.16,.054),concrete)
                if i < size-1 or floor < 2:
                    box((x,y,z+.749),(.64,.13,.12),brick)
                if rng.random()<.54:
                    box((x+.02,y-.08,z+.54),(.043,.047,.35),iron)
            if i == 0 or i == 4:
                box((x-.27 if i==0 else x+.26,0,z+.42),(.14,1.66,.72),brick)
        for j in range(6):
            box((.64*size-1.6,pick(-.76,.76),z+.11),(.65,.067,.067),rust,tilt=pick(-.48,.2))
        if floor>1:
            for j in range(9):
                box((pick(-1.44,.32),pick(-.62,.62),z+.29),(.21,.76,.045),bark,pick(-1,1),pick(-.47,.47))
    for j in range(52):
        box((pick(-1.82,1.81),pick(-1.22,1.12),pick(.05,.17)),(.28,.136,.11),rng.choice([brick,concrete]),pick(0,tau),pick(0,.64))


def streetlight():
    """Make an old sodium street lamp on a chipped concrete plinth."""
    box((0,0,.13),(.31,.31,.26),concrete)
    beam((0,0,.21),(0,0,2.13),.056,iron)
    beam((0,0,2.13),(.26,0,2.41),.047,iron)
    beam((.26,0,2.41),(.84,0,2.41),.043,iron)
    box((.84,0,2.4),(.45,.28,.112),iron)
    box((.84,0,2.338),(.37,.21,.062),straw)


def parapet():
    """A battered masonry quay with dark buttresses and a chipped top edge."""
    for i in range(8):
        x = i*.61-2.135
        box((x,0,.45),(.605,.85,.9),rocks[0])
        box((x,0,.92),(.603,.87,.13),concrete)
        box((x-.26,-.47,.43),(.088,.09,.86),iron)
        for j in range(6):
            stone(x+pick(-.27,.27),pick(-.58,-.43),0,pick(.038,.133),pick(.06,.18),rocks[0])


def debris():
    """Make a low pile of broken brickwork and twisted iron."""
    for i in range(25):
        box((pick(-.54,.48),pick(-.37,.39),pick(.059,.19)),(.25,.136,.115),rng.choice([brick,concrete]),pick(0,tau),pick(0,.63))
    box((.12,0,.26),(.93,.08,.08),iron,.4,.32)


def bake(name, size, center, build):
    """Use one world unit per logical cell and 128 samples per cell."""
    for obj in list(bpy.data.objects):
        if obj.type == "MESH":
            bpy.data.objects.remove(obj, do_unlink=True)
    build()
    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, -.015))
    floor = bpy.context.object
    floor.is_shadow_catcher = True
    floor.data.materials.append(rocks[2])
    cam.data.ortho_scale = size
    cam.location = direction.normalized()*20 + Vector((0, 0, center))
    scene.render.resolution_x = scene.render.resolution_y = size*128
    scene.render.filepath = str(OUT / (name+".png"))
    bpy.ops.render.render(write_still=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 12
scene.cycles.max_bounces = 3
scene.cycles.use_denoising = True
scene.render.resolution_percentage = 100
scene.render.film_transparent = True
scene.render.image_settings.color_mode = "RGBA"
scene.world = bpy.data.worlds.new("Sky")
scene.world.color = (.39, .46, .57)
scene.view_settings.look = "AgX - Medium High Contrast"
scene.view_settings.exposure = .35
bpy.ops.object.light_add(type="SUN")
sun = bpy.context.object
sun.rotation_euler = Vector((-6, -6, 13)).to_track_quat("Z", "Y").to_euler()
sun.data.energy = 5
sun.data.angle = .08
sun.data.color = (1, .85, .65)
bpy.ops.object.camera_add()
cam = scene.camera = bpy.context.object
cam.data.type = "ORTHO"
direction = Vector((0, -(2**.5), 1))
cam.rotation_euler = direction.to_track_quat("Z", "Y").to_euler()

concrete = material("Concrete", (.39,.37,.31), 6)
iron = material("Iron", (.069,.072,.077), 4)
rust = material("Rust", (.34,.082,.026), 7)
paint = material("Paint", (.84,.38,.036), 8)
bark = material("Bark", (.24,.116,.039), 9)
straw = material("Straw", (.5,.28,.087))
leaves = [material("Leaf", c, 4) for c in [(.14,.26,.042), (.044,.139,.043), (.29,.32,.067), (.13,.225,.046)]]
brick = material("Brick", (.186,.057,.024), 13)
lava = material("Lava", (.42,.023,.001), 5)
lava.node_tree.nodes.get("Principled BSDF").inputs["Emission Color"].default_value = (1,.025,.001,1)
lava.node_tree.nodes.get("Principled BSDF").inputs["Emission Strength"].default_value = .58
requested = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
for name,seed,colors,canopy,building in [
    ("dry-river",127,[(.29,.108,.053),(.42,.175,.08),(.55,.28,.14)],lambda: plant(2.07,1.27),ruin),
    ("green-delta",314,[(.12,.139,.111),(.21,.24,.21),(.28,.334,.21)],tree,tower),
    ("ochre-desert",721,[(.065,.017,.004),(.185,.053,.008),(.41,.152,.025)],cactus,derrick),
    ("olive-grassland",316,[(.035,.023,.01),(.102,.079,.04),(.24,.189,.088)],conifer,caldera),
    ("ruined-city",822,[(.078,.051,.035),(.154,.122,.079),(.26,.22,.141)],streetlight,tenement),
]:
    if requested and name not in requested:
        continue
    OUT = ROOT / name
    OUT.mkdir(exist_ok=True, parents=True)
    rng.seed(seed)
    rocks = [material("Rock", c, 5) for c in colors]
    if name == "green-delta":
        leaves = [material("Leaf", c, 6) for c in [(.046,.123,.021),(.087,.19,.021),(.16,.26,.042),(.14,.211,.027)]]
    desert = name == "ochre-desert"
    city = name == "ruined-city"
    if desert or city or name == "olive-grassland":
        sun.rotation_euler = Vector((-5, 2, 10)).to_track_quat("Z", "Y").to_euler()
        scene.world.color = (.58,.61,.59)
        scene.view_settings.exposure = .14
        concrete = material("Limestone", (.25,.201,.137), 12)
        leaves = [material("Leaf", c, 8) for c in [(.114,.162,.026),(.067,.10,.018),(.208,.244,.045),(.139,.21,.036)]]
        if desert:
            leaves = [material("Pad", c, 9) for c in [(.123,.22,.025),(.157,.26,.038),(.318,.444,.087),(.214,.239,.027)]]
    face = cliff
    if city:
        face = parapet
    elif desert or name == "olive-grassland":
        face = escarpment
    bake("Cliff", 6, .6, face)
    bake("Station", 6, .8, building)
    bake("Tree", 6, 1, canopy)
    bake("Plant", 2, .21, debris if city else lambda: plant(0, .84))
    bake("Rocks", 2, .12, lambda: desert_ledge(False) if desert else [stone(pick(-.47,.47), pick(-.38,.38), 0, r, r*1.1, rng.choice(rocks))
                                  for r in (.37, .31, .18, .12, .1, .08, .04, .06)])
    bake("Brush", 2, .13, brush)
    bake("Outcrop", 2, .16 if desert else .44, lambda: desert_ledge(True) if desert else outcrop)
    bake("Scrap", 2, .28, scrap)
    bake("Thicket", 2, .38, prickly_pear if desert else thicket)
