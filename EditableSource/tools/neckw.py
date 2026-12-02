import numpy as np
# jawline in (depth d, height y): chin bottom -> jaw angle; nothing above it may move when joining the neck
def jawline(d):return np.interp(d,[-0.125,-0.10,-0.06,-0.02,0.0],[-0.085,-0.098,-0.118,-0.135,-0.14])
def ycut(d):return jawline(d)-0.045          # where the head ends: 4.5cm down the neck
def neck_weight(P):
    y,d=P[:,1],P[:,2]
    w=np.clip((jawline(d)-0.012-y)/0.030,0,1)   # 0 within 1.2cm of the jaw, 1 at 4.2cm below
    return w*w*(3-2*w)
