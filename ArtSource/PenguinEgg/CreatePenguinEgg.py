"""Rebuild PenguinEgg with triangular facets and flat normals.
Run in a NEW file; the script resets the scene.
CLI: blender --background --factory-startup --python CreatePenguinEgg.py
"""
import bpy
from pathlib import Path
bpy.ops.wm.read_factory_settings(use_empty=True)
KIND='penguin'
"""ProjectZ collectible eggs: actual triangular geometry, flat normals, no wire overlay.
Set KIND to 'penguin' or 'cow' before executing in Blender.
"""
import bpy, bmesh, math
from mathutils import Vector
from math import sin,cos,pi,sqrt,atan2,exp

KIND=globals().get('KIND','penguin')
PREFIX='PenguinEgg' if KIND=='penguin' else 'CowEgg'
H=1.55; R=.57
scene=bpy.context.scene
scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1.0
# Replace only this asset and its presentation rig.
for cname in (PREFIX+'_Model','Studio'):
    col=bpy.data.collections.get(cname)
    if col:
        for ob in list(col.objects):
            data=ob.data
            bpy.data.objects.remove(ob,do_unlink=True)
            if isinstance(data,bpy.types.Mesh) and data.users==0:bpy.data.meshes.remove(data)
        bpy.data.collections.remove(col)
asset=bpy.data.collections.new(PREFIX+'_Model');scene.collection.children.link(asset)
rig=bpy.data.collections.new('Studio');scene.collection.children.link(rig)
root=bpy.data.objects.new(PREFIX,None);asset.objects.link(root)
root['style']='Triangular low-poly surface; flat shading; no visible grid lines'
root['front_axis']='-Y in Blender, +Z in glTF and OBJ'
root['shell_height_m']=H
root['version']='2.0 faceted' if KIND=='penguin' else '1.0 faceted'

def mat(name,hexcode,rough=.75):
    rgb=[int(hexcode[i:i+2],16)/255 for i in (0,2,4)]
    lin=[c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4 for c in rgb]
    m=bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color=(*lin,1);m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*lin,1)
    p.inputs['Metallic'].default_value=0;p.inputs['Roughness'].default_value=rough
    return m

def mesh_obj(name,verts,faces,mats,assign=None):
    me=bpy.data.meshes.new(name+'_Mesh');me.from_pydata(verts,[],faces);me.update()
    for m in mats:me.materials.append(m)
    if assign:
        for p,i in zip(me.polygons,assign):p.material_index=i
    bm=bmesh.new();bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=1e-6)
    bmesh.ops.triangulate(bm,faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(me);bm.free();me.update()
    for p in me.polygons:p.use_smooth=False
    uv=me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        coords=[]
        for li in p.loop_indices:
            v=me.vertices[me.loops[li].vertex_index].co
            coords.append((atan2(v.x,-v.y)/(2*pi)+.5,v.z/H))
        if max(u for u,v in coords)-min(u for u,v in coords)>.5:
            coords=[(u+1 if u<.5 else u,v) for u,v in coords]
        for li,co in zip(p.loop_indices,coords):uv.data[li].uv=co
    ob=bpy.data.objects.new(name,me);asset.objects.link(ob);ob.parent=root
    return ob

def point(phi,h,offset=0):
    c=2*h-1;r=R*sqrt(max(0,1-c*c))*(1-.17*c)+offset
    return Vector((r*sin(phi),-r*cos(phi),H*h))

def clip(poly,field,positive):
    out=[]
    for a,b in zip(poly,poly[1:]+poly[:1]):
        fa=field(a);fb=field(b)
        ina=fa>=0 if positive else fa<=0
        inb=fb>=0 if positive else fb<=0
        if ina:out.append(a)
        if ina!=inb:
            t=fa/(fa-fb);out.append(a+(b-a)*t)
    return out

def egg_shell(name,mats,fields):
    bm=bmesh.new();bmesh.ops.create_icosphere(bm,subdivisions=3,radius=1)
    # All base triangles become genuine planar facets, retaining an egg silhouette.
    for v in bm.verts:
        x,y,z=v.co;angle=.19
        xx=x*cos(angle)-y*sin(angle);yy=x*sin(angle)+y*cos(angle)
        v.co=(xx*R*(1-.17*z),yy*R*(1-.17*z),(z+1)*H/2)
    polys=[([v.co.copy() for v in f.verts],0) for f in bm.faces]
    bm.free()
    for field,index in fields:
        updated=[]
        for poly,oldmat in polys:
            inside=clip(poly,field,True);outside=clip(poly,field,False)
            if len(outside)>=3:updated.append((outside,oldmat))
            if len(inside)>=3:updated.append((inside,index))
        polys=updated
    verts=[];faces=[];assign=[]
    for poly,index in polys:
        start=len(verts);verts.extend(poly);faces.append(tuple(range(start,start+len(poly))));assign.append(index)
    ob=mesh_obj(name,verts,faces,mats,assign)
    ob['construction']='320 primary triangular facets; color regions split along the same surface'
    ob['pattern_edit']='Select material faces in Edit Mode; flat normals are intentional'
    return ob

def belly_field(v):
    phi=abs(atan2(v.x,-v.y));h=v.z/H
    upper=.735+.135*exp(-((phi-.43)/.27)**2)
    bottom=.075+.12*(phi/.9)**2
    return min((upper-h)*2,(h-bottom)*2,.90-phi)

if KIND=='penguin':
    dark=mat('Egg_Shell_DeepTeal','23434E')
    ivory=mat('Egg_Belly_Ivory','EFF4E9')
    wingmat=mat('Egg_Wings_Teal','305863')
    amber=mat('Egg_Beak_Amber','F5A847')
    shell=egg_shell('Egg_Shell',[dark,ivory],[(belly_field,1)])
    # Short angular flippers: closed and embedded at their attachment edges.
    outline=[(1.10,.60),(1.38,.66),(1.66,.61),(1.78,.48),(1.61,.29),(1.43,.25),(1.21,.40),(1.10,.54)]
    for side,sign in [('Left',-1),('Right',1)]:
        center=Vector((1.43,.49));verts=[];faces=[];n=len(outline)
        for back in (False,True):
            base=len(verts)
            verts.append(point(sign*center.x,center.y,-.06 if back else .07))
            for ring in (1,2):
                f=ring/2
                for p,h in outline:
                    uv=center+(Vector((p,h))-center)*f
                    verts.append(point(sign*uv.x,uv.y,-.06 if back else .008+.062*(1-f*f)))
            for i in range(n):faces.append((base,base+1+i,base+1+(i+1)%n))
            for i in range(n):faces.append((base+1+i,base+1+n+i,base+1+n+(i+1)%n,base+1+(i+1)%n))
        half=len(verts)//2
        for i in range(n):
            a=1+n+i;b=1+n+(i+1)%n;faces.append((a,b,b+half,a+half))
        mesh_obj('Egg_Wing_'+side,verts,faces,[wingmat])
    z=H*.663;verts=[]
    for x,zz in [(-.088,z),(0,z+.061),(.088,z),(0,z-.06)]:
        hit,loc,n,idx=shell.ray_cast(Vector((x,-2,zz)),Vector((0,1,0)))
        assert hit
        verts.append((x,loc.y-.006,zz))
    basey=sum(v[1] for v in verts)/4
    verts.append((0,basey-.072,z+.003));verts.append((0,basey+.035,z))
    faces=[]
    for i in range(4):faces.extend([(i,(i+1)%4,4),((i+1)%4,i,5)])
    mesh_obj('Egg_Beak_Emblem',verts,faces,[amber])
else:
    cream=mat('Cow_Shell_Ivory','F2EEDC')
    charcoal=mat('Cow_Spots_Charcoal','303743')
    pink=mat('Cow_Nose_Rose','E9989C')
    hornmat=mat('Cow_Horns_Cream','DABF83')
    centers=[(-.65,.73,.46,.18),(1.15,.65,.48,.18),(-.90,.27,.36,.14),(.70,.20,.34,.12),(2.1,.42,.56,.20),(-2.0,.59,.55,.23),(2.8,.84,.40,.12),(.38,.94,.38,.12)]
    def spots(v):
        phi=atan2(v.x,-v.y);h=v.z/H
        values=[]
        for i,(pc,hc,pw,hw) in enumerate(centers):
            du=atan2(sin(phi-pc),cos(phi-pc))/pw;dv=(h-hc)/hw
            angle=atan2(dv,du)
            values.append(1-du*du-dv*dv+.14*sin(angle*3+i))
        return max(values)
    def muzzle(v):
        h=v.z/H
        return min(1-(v.x/.275)**2-((h-.40)/.115)**2,(-v.y-.30)*4)
    shell=egg_shell('Cow_Egg_Shell',[cream,charcoal,pink],[(spots,1),(muzzle,2)])
    for side,sign in [('Left',-1),('Right',1)]:
        # A short curved horn grows out of the shell, with an ivory pointed tip.
        centers3=[Vector((sign*.34,.02,1.25)),Vector((sign*.46,.025,1.39)),Vector((sign*.51,.035,1.53))]
        radii=[.092,.070,.036];tip=Vector((sign*.49,.04,1.64));verts=[];faces=[];N=7
        for k,c in enumerate(centers3):
            tangent=((centers3[k+1] if k<2 else tip)-(centers3[k-1] if k>0 else c-Vector((sign*.10,0,.12)))).normalized()
            a=tangent.cross(Vector((0,1,0))).normalized();b=tangent.cross(a).normalized()
            for j in range(N):verts.append(c+radii[k]*(cos(2*pi*j/N)*a+sin(2*pi*j/N)*b))
        faces.append(tuple(reversed(range(N))))
        for k in range(2):
            for j in range(N):faces.append((k*N+j,k*N+(j+1)%N,(k+1)*N+(j+1)%N,(k+1)*N+j))
        verts.append(tip);ti=len(verts)-1
        for j in range(N):faces.append((2*N+j,2*N+(j+1)%N,ti))
        mesh_obj('Cow_Horn_'+side,verts,faces,[hornmat])
        outline=[(.37,-.015,1.13),(.55,-.02,1.265),(.75,-.015,1.28),(.66,-.025,1.11),(.44,-.015,1.065)]
        verts=[Vector((sign*x,y,z)) for x,y,z in outline]
        verts.extend([Vector((sign*.56,-.105,1.165)),Vector((sign*.56,.045,1.165))])
        faces=[];idx=[]
        for j in range(5):faces.extend([(j,(j+1)%5,5),((j+1)%5,j,6)]);idx.extend([1 if j in (1,2) else 0,0])
        mesh_obj('Cow_Ear_'+side,verts,faces,[charcoal,pink],idx)
    # Small nostril inlays follow the exact low-poly muzzle surface.
    for side,xx in [('Left',-.092),('Right',.092)]:
        verts=[];faces=[];N=6
        for depth in (-.003,.012):
            for j in range(N):
                x=xx+.018*cos(2*pi*j/N);z=H*.40+.023*sin(2*pi*j/N)
                hit,loc,n,idx=shell.ray_cast(Vector((x,-2,z)),Vector((0,1,0)));assert hit
                verts.append((x,loc.y+depth,z))
        faces.extend([tuple(range(N)),tuple(range(2*N-1,N-1,-1))])
        for j in range(N):faces.append((j,(j+1)%N,(j+1)%N+N,j+N))
        mesh_obj('Cow_Nostril_'+side,verts,faces,[charcoal])

def link(name,data):
    ob=bpy.data.objects.new(name,data);rig.objects.link(ob);return ob
camera=link('CAM_'+PREFIX,bpy.data.cameras.new('CAM_'+PREFIX))
camera.location=(2.35,-6.3,2.45)
camera.rotation_euler=(Vector((0,0,.81))-camera.location).to_track_quat('-Z','Y').to_euler()
camera.data.type='ORTHO';camera.data.ortho_scale=2.12 if KIND=='penguin' else 2.24
scene.camera=camera
for name,loc,power,radius,color in [
    ('LGT_Key',(-3,-4,5),1150,1.35,(1,.95,.88)),
    ('LGT_Fill',(4,-3,2.5),360,1.9,(.84,.92,1)),
    ('LGT_Rim',(2,3,4),650,1.2,(.82,.92,1))]:
    data=bpy.data.lights.new(name,'POINT');data.energy=power;data.shadow_soft_size=radius;data.color=color
    link(name,data).location=loc
world=bpy.data.worlds.get('Studio_Charcoal') or bpy.data.worlds.new('Studio_Charcoal')
world.use_nodes=True;world.node_tree.nodes['Background'].inputs['Color'].default_value=(.13,.15,.18,1)
world.node_tree.nodes['Background'].inputs['Strength'].default_value=.5;scene.world=world
scene.render.engine='BLENDER_EEVEE';scene.view_settings.view_transform='AgX';scene.view_settings.exposure=.65
scene.render.resolution_x=640;scene.render.resolution_y=640;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.render.film_transparent=True
scene['asset_notes']='Flat shaded triangular model; no wireframe or outline material. Studio is presentation only.'
for ob in bpy.context.selected_objects:ob.select_set(False)
shell.select_set(True);bpy.context.view_layer.objects.active=shell
bpy.context.view_layer.update()
audit=[]
for ob in asset.objects:
    if ob.type!='MESH':continue
    ob.data.calc_loop_triangles();bm=bmesh.new();bm.from_mesh(ob.data)
    audit.append({'name':ob.name,'vertices':len(ob.data.vertices),'triangles':len(ob.data.loop_triangles),'non_manifold_edges':sum(not e.is_manifold for e in bm.edges),'smooth_polygons':sum(p.use_smooth for p in ob.data.polygons),'non_triangle_polygons':sum(len(p.vertices)!=3 for p in ob.data.polygons),'uv_layers':len(ob.data.uv_layers)})
    bm.free()
result={'asset':PREFIX,'audit':audit,'total_triangles':sum(x['triangles'] for x in audit),'shell_dimensions':list(shell.dimensions),'render_camera':camera.name,'wireframe_modifiers':sum(m.type=='WIREFRAME' for o in asset.objects for m in o.modifiers)}


output_dir=Path(__file__).resolve().parent
bpy.ops.wm.save_as_mainfile(filepath=str(output_dir/(PREFIX+".blend")))
for ob in bpy.context.selected_objects:ob.select_set(False)
for ob in asset.objects:ob.select_set(True)
bpy.context.view_layer.objects.active=root
bpy.ops.export_scene.gltf(filepath=str(output_dir/(PREFIX+".glb")),export_format='GLB',use_selection=True,export_cameras=False,export_lights=False,export_extras=True)
print(PREFIX+": editable .blend and model-only .glb exported")
