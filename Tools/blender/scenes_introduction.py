"""Mises en scène de l'introduction : nos modèles, posés et éclairés, photographiés pour que trismega les redessine.

Usage : blender -b --factory-startup -P scenes_introduction.py -- <Assets/Models/Generated> <dossier de sortie> [scène…]
Scènes : temoin, etoile, fievre, epees, carte, route, miroir (toutes par défaut). Les trois cases de la première vie n'ont pas de
modèle : trismega les dessine d'après une phrase.

Consigne donnée avec chaque photo (« Retouche d'une image ») : « Redraw this 3D render as an illustration, keeping the same
composition, same camera, same people, same clothes, same colours, same places. Scene: … Style: painted comic book panel in full
colour, clean black ink outlines, flat cel shading in broad angular facets, muted cinematic palette of night blues with warm amber
light. No hatching, no engraving, no mist, no text, no frame, no religious symbol. »
Le héros est toujours « seen strictly from behind », capuche relevée : son visage appartient au joueur.
"""
import bpy,sys,math,random
from mathutils import Vector,Matrix
R, OUT, *SCENES = sys.argv[sys.argv.index('--')+1:]
R, OUT = R.rstrip('/')+'/', OUT.rstrip('/')+'/'
rad=math.radians
ACTS=None
def reset(bg,amb):
    global ACTS
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc=bpy.context.scene; sc.render.engine='BLENDER_EEVEE'; sc.view_settings.view_transform='Standard'
    sc.world=bpy.data.worlds.new('w'); sc.world.use_nodes=True
    b=sc.world.node_tree.nodes['Background'].inputs; b[0].default_value=(*bg,1); b[1].default_value=amb
    ACTS=None
def imp(path):
    old=set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=R+path+'.glb'); new=[o for o in bpy.data.objects if o not in old]
    for o in [o for o in new if o.name.startswith('Icosphere')]: new.remove(o); bpy.data.objects.remove(o)
    return new
def put(path,at,turn=0,scale=1,anim=None,moment=0,hold=None):
    global ACTS
    if anim and ACTS is None:
        for o in imp('characters/personnages_animations'): bpy.data.objects.remove(o)
        ACTS={a.name.split('|')[-1]:a for a in bpy.data.actions}
        for a in ACTS.values(): a.use_fake_user=True
    new=imp(path); e=bpy.data.objects.new('p',None); bpy.context.scene.collection.objects.link(e)
    for o in new:
        if o.parent is None: o.parent=e
    e.location=at; e.rotation_euler=(0,0,rad(turn)); e.scale=(scale,)*3 if not isinstance(scale,tuple) else scale
    if anim:
        rig=next(o for o in new if o.type=='ARMATURE'); a=ACTS[anim]; rig.animation_data_create()
        for t in list(rig.animation_data.nla_tracks): rig.animation_data.nla_tracks.remove(t)
        rig.animation_data.action=a
        if a.slots: rig.animation_data.action_slot=a.slots[0]
        # fige le geste : la scène n'a qu'une image
        bpy.context.scene.frame_set(int(a.frame_range[0]+(a.frame_range[1]-a.frame_range[0])*moment)); bpy.context.view_layer.update()
        pose={b.name:b.matrix_basis.copy() for b in rig.pose.bones}; rig.animation_data.action=None
        for b in rig.pose.bones: b.matrix_basis=pose[b.name]
        bpy.context.view_layer.update()
        if hold:
            for side,item,fix in hold:
                bn=next((b for b in rig.pose.bones if b.name.lower() in (f'handslot.{side}',f'handslot_{side}')),None)
                if not bn: print('MAINS',[b.name for b in rig.pose.bones]); continue
                w=imp(item); h=bpy.data.objects.new('h',None); bpy.context.scene.collection.objects.link(h)
                for o in w:
                    if o.parent is None:o.parent=h
                h.matrix_world=rig.matrix_world@bn.matrix@Matrix.Rotation(rad(fix),4,'X')
    return e
def mat(name,c,emit=0):
    m=bpy.data.materials.new(name); m.use_nodes=True; p=m.node_tree.nodes['Principled BSDF']; p.inputs['Base Color'].default_value=(*c,1); p.inputs['Roughness'].default_value=.9
    if emit: p.inputs['Emission Color'].default_value=(*c,1); p.inputs['Emission Strength'].default_value=emit
    return m
def box(at,size,c,emit=0,rot=(0,0,0)):
    bpy.ops.mesh.primitive_cube_add(size=1,location=at,rotation=[rad(x) for x in rot]); o=bpy.context.object; o.scale=size; o.data.materials.append(mat('b',c,emit)); return o
def sheet(pts,c,emit=0):
    me=bpy.data.meshes.new('s'); me.from_pydata(pts,[],[(i,i+1,i+3,i+2) for i in range(0,len(pts)-2,2)]); o=bpy.data.objects.new('s',me); bpy.context.scene.collection.objects.link(o); me.materials.append(mat('s',c,emit)); return o
def light(kind,at,power,c,size=.3,aim=None):
    l=bpy.data.lights.new('l',kind); l.energy=power; l.color=c
    if kind!='SUN': l.shadow_soft_size=size
    o=bpy.data.objects.new('l',l); bpy.context.scene.collection.objects.link(o); o.location=at
    if aim is not None: o.rotation_euler=(Vector(aim)-Vector(at)).to_track_quat('-Z','Y').to_euler()
def shoot(name,at,aim,lens,w,h,roll=0):
    sc=bpy.context.scene; c=bpy.data.objects.new('c',bpy.data.cameras.new('c')); sc.collection.objects.link(c); c.data.lens=lens; c.data.clip_start=.02; c.data.clip_end=1e4; c.location=at
    c.rotation_euler=(Vector(aim)-Vector(at)).to_track_quat('-Z','Y').to_euler(); sc.camera=c
    sc.render.resolution_x,sc.render.resolution_y=w,h; sc.render.image_settings.file_format='JPEG'; sc.render.image_settings.quality=92; sc.render.filepath=OUT+name+'.jpg'; bpy.ops.render.render(write_still=True); print('FAIT',name)
K=.72
def room(walls):
    put('house/croisee_floor',(0,0,0))
    for w in walls: put('house/croisee_'+w,(0,0,0))
BIG=(1216,960); WIDE=(1216,704); TALL=(896,1072)
def fievre(py='Sit_Nod',my=.5,pg='Sit_Listen',mg=.3,nom='3_fever',ty=212,tg=146):
    reset((.10,.12,.2),.55); room(['south','east','west'])
    put('house/bed_green',(0,2.85,0))
    V=[];F=[];n,m=40,60
    for j in range(m):
        for i in range(n):
            u=i/(n-1)*2-1; y=.80+j/(m-1)*1.98; x=u*.60
            z=.80+.10*math.exp(-(x/.24)**2)*min(1,max(0,(y-1.25)/.3))+.16*math.exp(-(x/.30)**2-((y-2.25)/.26)**2)+.012*math.sin(x*21+y*9)+.010*math.sin(x*9-y*17)-max(0,abs(u)-.80)**1.3*3; V.append((x,y,z))
    for j in range(m-1):
        for i in range(n-1): a=j*n+i; F.append((a,a+1,a+n+1,a+n))
    me=bpy.data.meshes.new('couv'); me.from_pydata(V,[],F); o=bpy.data.objects.new('couv',me); bpy.context.scene.collection.objects.link(o); me.materials.append(mat('c',(.08,.20,.10)))
    for f in me.polygons: f.use_smooth=True
    box((0,.72,.72),(1.06,.07,.62),(.22,.12,.06)); box((-.5,.72,.82),(.1,.1,.86),(.22,.12,.06)); box((.5,.72,.82),(.1,.1,.86),(.22,.12,.06))
    put('characters/encapuchonne_gris',(0,2.25,.50),0,K*.60,'Idle_A',0)
    put('characters/ysane',(.80,1.62,.14),ty,K,py,my); put('characters/garin',(-.84,1.55,.2),tg,K,pg,mg)
    put('tavern/floor_dresser',(1.9,-2.7,.1),180); put('tavern/wall_garlands',(-1.5,-2.85,2.2),180)
    box((1.12,2.0,.42),(.45,.45,.75),(.2,.11,.06)); box((1.06,1.95,.88),(.07,.07,.16),(1,.65,.25),5)
    light('POINT',(.95,2.5,1.35),60,(1,.62,.3)); light('POINT',(-1.6,-1.5,2.0),60,(.55,.7,1)); light('POINT',(-.9,3.3,1.9),30,(.75,.82,1))
    shoot(nom,(.0,4.15,1.66),(0,1.4,.98),41,*BIG)
def epees():
    reset((.75,.62,.5),.7)
    box((0,0,-.5),(80,80,1),(.10,.2,.07)); 
    for i in range(-3,4): put('village/fence',(i*2.0,4.3,0),0,2.2)
    put('village/home_a',(-4.2,7.5,0),20,4.2);
    put('characters/garin',(.55,1.25,0),-32,K,'Guard_Sword',.2,[('r','weapons/epee_bois',-70)])
    put('characters/encapuchonne_gris',(-.95,-.15,0),150,K*.6,'Guard_Sword',.2,[('r','weapons/epee_bois',-70)])
    light('SUN',(0,0,5),4,(1,.8,.55),aim=(2.5,2,0)) ; light('POINT',(-1,-2,3),120,(.7,.8,1))
    shoot('3_swords',(-1.0,-3.3,1.2),(-.1,1.0,.9),40,*WIDE)
def carte():
    reset((.10,.11,.17),.6); room(['north','west','east'])
    put('house/table',(0,1.0,.1)); put('house/wall_mementos',(-1.6,2.8,1.6)); put('tavern/wall_garlands',(1.5,2.8,2.25))
    box((0,.98,.965),(1.05,.62,.01),(.75,.62,.4))
    put('characters/ysane',(.35,1.75,.12),-8,K,'Sit_Point',.5); put('characters/encapuchonne_gris',(-.82,.35,.12),205,K*.62,'Idle_A',0)
    light('POINT',(.72,1.0,1.6),55,(1,.62,.3)); light('POINT',(1.5,-1.5,2.4),40,(.6,.7,1))
    box((.72,1.18,1.06),(.1,.1,.2),(1,.6,.2),5)
    shoot('3_lesson',(.15,-1.35,1.8),(-.12,1.2,1.06),34,*WIDE)
def village(night):
    rnd=random.Random(4); g=(.05,.10,.09) if night else (.12,.24,.08)
    box((0,0,-.5),(400,400,1),g)
    return rnd
def etoile():
    reset((.012,.022,.07),1.6); r=village(True)
    for i,(m,x,y,t,s) in enumerate([('home_a',-3.2,0,15,2.6),('home_b',-.2,-1.6,-10,2.6),('home_a',3.1,-.4,-25,2.6),('home_b',-2.6,4,40,2.6),('home_a',2.9,4.2,-50,2.6),('belfry',.3,3.4,0,3.0),('tavern',-6.2,3.6,60,2.6),('home_b',5.9,3,-70,2.6)]): put('village/'+m,(x,y,0),t,s)
    for i in range(-5,6): put('village/fence',(i*1.75,-4.4,0),0,1.8)
    for i in range(60):
        x=r.uniform(-26,26); y=r.uniform(8,34)
        put('nature/pine_a' if i%2 else 'nature/pine_b',(x,y,0),r.uniform(0,360),r.uniform(2.6,4.6))
    for x,y,s in((-18,48,22),(6,58,26),(28,50,20)): put('nature/hill_a',(x,y,-1),x*7,s)
    light('SUN',(0,0,5),1.1,(.5,.65,1),aim=(3,3,0)); light('POINT',(-.2,-3.6,1.2),160,(1,.6,.25),.1)
    a,b=Vector((9,14,24)),Vector((.6,4,7.2)); d=(b-a)
    bpy.ops.mesh.primitive_cone_add(vertices=6,radius1=.3,radius2=0,depth=d.length,location=(a+b)/2); o=bpy.context.object; o.rotation_euler=(-d).to_track_quat('Z','Y').to_euler(); o.data.materials.append(mat('c',(.25,.65,1),6))
    light('POINT',b,2500,(.3,.65,1),.3)
    shoot('2_star',(-1.2,-15,5.2),(0,5,5.6),26,*TALL)
def route():
    from mathutils import noise
    reset((.55,.66,.85),.9); r=random.Random(5)
    def road(y): return 7*math.sin(y*.055)*min(1,max(0,y)/18)+3*math.sin(y*.021)*min(1,max(0,y)/30)
    def h(x,y):
        d=max(0,y-2); z=-min(16,d*.42)+(noise.noise(Vector((x*.05,y*.05,3)))*3.2*min(1,d/14))
        z+=max(0,abs(x-road(y))-24)*.16+max(0,y-150)*.04
        k=max(0,1-abs(x-road(y))/3.5); return z*(1-k*.0)
    sc=bpy.context.scene; V=[];F=[];nx,ny=70,95
    for j in range(ny):
        y=-14+j*j*.03+j*.6
        for i in range(nx):
            x=(i-nx/2)*(1.1+j*.055)+r.uniform(-.2,.2); V.append((x,y,h(x,y)))
    for j in range(ny-1):
        for i in range(nx-1):
            a=j*nx+i; F+=[(a,a+1,a+nx+1),(a,a+nx+1,a+nx)]
    me=bpy.data.meshes.new('g'); me.from_pydata(V,[],F); o=bpy.data.objects.new('g',me); sc.collection.objects.link(o)
    for c in((.15,.29,.08),(.20,.34,.09),(.11,.23,.08)): me.materials.append(mat('g',c))
    for f in me.polygons: f.material_index=int((noise.noise(f.center*.06)+.5)*2.99)%3
    from mathutils.bvhtree import BVHTree
    T=BVHTree.FromPolygons(V,F)
    def z(x,y):
        q=T.ray_cast(Vector((x,y,99)),Vector((0,0,-1)))[0]; return q.z if q else h(x,y)
    pts=[]
    for i in range(420):
        y=-6+i*.35; w=.95
        for q in(-w,w): pts.append((road(y)+q,y,z(road(y)+q,y)+.10))
    sheet(pts,(.50,.37,.21))
    for i in range(230):
        y=8+150*r.random()**1.1; side=r.choice((-1,1)); x=road(y)+side*r.uniform(5,14+y*.45)
        put(r.choice(('nature/pine_a','nature/pine_b','nature/broadleaf_a','nature/broadleaf_b')),(x,y,z(x,y)-.05),r.uniform(0,360),r.uniform(2.6,4.4))
    put('props/ruin_tower',(24,58,z(24,58)),30,9)
    for m,x,y,q in(('castle',road(140)-3,146,9),('city_tower',road(140)-13,138,7),('city_tower',road(140)+9,138,7),('house_slate',road(140)-7,133,6),('house_slate',road(140)+3,132,6),('house_wide',road(140)-1,130,6)): put('capital/'+m,(x,y,z(x,y)),0,q)
    for i in range(26):
        x=-190+i*15+r.uniform(-5,5); q=r.uniform(26,62)*(.75+.5*abs(i-13)/13); y=r.uniform(215,280)
        bpy.ops.mesh.primitive_cone_add(vertices=7,radius1=q*.95,depth=q,location=(x,y,q/2-16),rotation=(0,0,r.uniform(0,6))); o=bpy.context.object; o.data.materials.append(mat('m',(.30,.38,.55))); o.data.materials.append(mat('n',(.85,.9,1)))
    put('village/fence',(-3.3,.1,0),0,2.2); put('village/fence',(3.3,.1,0),0,2.2)
    put('characters/encapuchonne_gris',(-.35,-1.2,.05),183,K,'Idle_A',0)
    light('SUN',(0,0,5),3.6,(1,.76,.48),aim=(-3.2,-1.2,0)); light('SUN',(0,0,5),1.1,(.6,.75,1),aim=(1,3,-1))
    shoot('4_road',(1.0,-5.4,2.75),(.4,20,-1.6),27,*BIG)
def miroir():
    reset((.12,.14,.22),.6); room(['north','west','east'])
    put('house/bed_green',(1.75,2.85,.1)); put('house/rug_blue',(.2,.6,.1)); put('house/chest',(-1.55,2.35,.1)); put('tavern/wall_coats',(-1.6,2.8,1.75)); put('house/toy_box',(-2.9,2.2,.1))
    box((.1,2.62,1.18),(.92,.09,2.05),(.20,.11,.06)); box((.1,2.56,1.18),(.74,.03,1.85),(.10,.38,.75),1.3)
    light('POINT',(.1,1.8,1.4),60,(.35,.65,1)); light('POINT',(2.8,.2,2.2),90,(1,.75,.45))
    shoot('4_mirror',(-.5,-.9,1.55),(.3,2.6,1.15),24,*TALL)
def temoin():
    reset((.006,.012,.035),1); r=random.Random(11)
    ms=[mat('h%d'%k,c,e) for k,(c,e) in enumerate((((.02,.10,.30),.5),((.03,.20,.55),.7),((.06,.38,.85),.9),((.35,.75,1),1.0)))]
    # Une présence qui monte et s'incline : de grands éclats à six pans, serrés au coeur, épars au bord.
    for i in range(170):
        t=r.random(); z=.6+t*15; w=(1.1+3.6*math.sin(min(1,t*1.15)*math.pi)**1.2)*math.sqrt(r.random()); a=r.uniform(0,6.283); core=1-w/5
        rr=r.uniform(.35,1.25)*(.55+.6*core)
        bpy.ops.mesh.primitive_cylinder_add(vertices=6,radius=rr,depth=rr*.16,location=(math.cos(a)*w+1.2*math.sin(t*2.2)-.8,13+math.sin(a)*w*.7,z),rotation=(rad(90+r.uniform(-28,28)),rad(r.uniform(-30,30)),0))
        bpy.context.object.data.materials.append(ms[min(3,max(0,int(core*3.2+r.uniform(-.6,.9))))])
    box((0,10,-.5),(120,80,1),(.02,.05,.10))
    put('characters/encapuchonne_gris',(-.2,2.2,0),180,K,'Idle_A',0); light('POINT',(0,9,4),1800,(.3,.65,1),1); light('POINT',(3,5,9),900,(.6,.85,1),.5)
    shoot('2_witness',(0,-7,1.0),(0,12,6.6),24,*BIG)
for n in SCENES or ('temoin','etoile','fievre','epees','carte','route','miroir'): globals()[n]()
