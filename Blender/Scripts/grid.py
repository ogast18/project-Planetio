import bpy, sys
a = sys.argv[sys.argv.index("--") + 1:]; out, cols = a[0], int(a[1]); fs = a[2:]
ims = [bpy.data.images.load(f) for f in fs]; w, h = ims[0].size; rows = (len(ims) + cols - 1) // cols
W, H = w * cols, h * rows; px = [0.0] * (W * H * 4)
import numpy as np
P = np.zeros((H, W, 4), dtype=np.float32)
for i, im in enumerate(ims):
    r, c = i // cols, i % cols; A = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)
    P[H - (r + 1) * h:H - r * h, c * w:(c + 1) * w] = A
o = bpy.data.images.new("g", W, H); o.pixels = P.ravel(); o.filepath_raw = out; o.file_format = "PNG"; o.save()
