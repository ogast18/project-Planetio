# opens OUT/*.blend, points the textures at the project's files and saves into Blender/
import bpy, sys, glob, os
src, dst = sys.argv[sys.argv.index("--") + 1:]
for f in sorted(glob.glob(src + "/*_T?.blend")):
    bpy.ops.wm.open_mainfile(filepath=f)
    for im in list(bpy.data.images):
        if im.packed_file: 
            n = im.name.split(".png")[0] + ".png"
            im.unpack(method="REMOVE"); im.filepath = "//../Assets/Models/Hulls/" + n
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(dst, "Hull_" + os.path.basename(f)), compress=True, relative_remap=False)
    print("SAVED", f, [i.filepath for i in bpy.data.images])
