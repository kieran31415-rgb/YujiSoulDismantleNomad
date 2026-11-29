import numpy as np
def metrics(x,y,f):
    """(top, back, half, bridge) in model metres; y from the eyes, depths measured from the nose bridge"""
    s=(np.abs(x)<0.006)&(np.abs(y)<0.008);bridge=f[s].max()
    d=f-bridge
    top=y[(np.abs(x)<0.02)&(d<-0.06)&(d>-0.20)].max()
    s=(np.abs(x)<0.02)&(y>0.02)&(y<0.08);back=d[s].min()
    s=(y>0.03)&(y<0.07)&(d<-0.07)&(d>-0.15);half=np.abs(x[s]).max()
    return top,back,half,bridge
