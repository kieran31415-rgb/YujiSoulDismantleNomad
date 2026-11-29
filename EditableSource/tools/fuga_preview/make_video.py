import math, os, sys
import numpy as np
import fuga_proto as F
from PIL import Image
U = 40.0
names, texs = F.load_textures()
eye = F.V(0, 1.7, 0)
fuga = F.Fuga(F.V(.25, 1.45, .5), F.V(0, 0, U), eye)
world = F.world_scene(fuga)
fps = 20
T = fuga.flight + F.END + .2
W, Hh = 640, 480
n = int(T * fps)
for i in range(n):
    t = i / fps
    # look slightly up as the pillar rises
    tau = t - fuga.flight
    pitch = 14 + 16 * F.smooth((tau - .2) / 1.2) - 10 * F.smooth((tau - (F.FOLD + .6)) / 1.5)
    cam = F.Camera(eye, 0.0, math.radians(pitch), 92, W, Hh)
    F.render(fuga, t, cam, "vid/%04d.png" % i, names, texs, world)
print(fuga.flight)
