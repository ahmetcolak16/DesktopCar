import bpy,math,sys
from pathlib import Path
from mathutils import Vector
root=Path(__file__).resolve().parent.parent
if (root/'work/fastready').exists() and 'fast' not in Path(bpy.app.binary_path).parts: raise SystemExit(0)
for car in ['Misket','Kivilcim']:
 bpy.ops.wm.read_factory_settings(use_empty=True)
 sc=bpy.context.scene
 bpy.ops.import_scene.gltf(filepath=str(root/'outputs'/(car+'.glb')))
 pivot=bpy.data.objects.new('Turntable',None);sc.collection.objects.link(pivot)
 for ob in list(sc.objects):
  if ob!=pivot and ob.parent==None:ob.parent=pivot
 sc.render.engine='CYCLES';sc.cycles.device='CPU';sc.cycles.use_adaptive_sampling=False;sc.cycles.samples=64;sc.cycles.use_denoising=False;sc.cycles.max_bounces=1
 sc.render.film_transparent=True;sc.render.resolution_x=sc.render.resolution_y=100;sc.render.resolution_percentage=100
 sc.render.image_settings.file_format='PNG';sc.render.image_settings.color_mode='RGBA';sc.render.filter_size=.65
 sc.view_settings.view_transform='Standard'
 sc.world=bpy.data.worlds.new('Softbox');sc.world.use_nodes=True;sc.world.node_tree.nodes['Background'].inputs[0].default_value=(.59,.65,.76,1)
 bpy.ops.object.light_add(type='SUN',location=(-4,-5,9));sun=bpy.context.object;sun.rotation_euler=(-sun.location).to_track_quat('-Z','Y').to_euler();sun.data.energy=2.15;sun.data.angle=.14
 bpy.ops.object.camera_add(location=(0,-8,9.8));cam=bpy.context.object;sc.camera=cam;cam.data.type='ORTHO';cam.data.ortho_scale=5.05
 cam.rotation_euler=(Vector((0,0,.70))-cam.location).to_track_quat('-Z','Y').to_euler()
 for i in range(48):
  pivot.rotation_euler.z=math.radians(90-i*7.5)
  sc.render.filepath=str(root/'work'/'frames'/car/f'{i:02}.png')
  bpy.ops.render.render(write_still=True)



