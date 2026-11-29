"""Blood splat texture for the cube (R66). Travel direction is +U (left -> right): a dense, ragged mass near the
source that tears into blots, then spatter and streaked drops thrown outward. Dark maroon, like the reference."""
import numpy as np
from PIL import Image, ImageFilter
rng=np.random.default_rng(11)
N=512
yy,xx=np.mgrid[0:N,0:N].astype(np.float32)
u=xx/N; v=yy/N
def noise(scale,seed):
    r=np.random.default_rng(seed); g=r.random((N//scale+3,N//scale+3)).astype(np.float32)
    im=Image.fromarray((g*255).astype(np.uint8)).resize(((N//scale+3)*scale,(N//scale+3)*scale),Image.BICUBIC)
    return np.asarray(im,np.float32)[scale:scale+N,scale:scale+N]/255
def fbm(seed):
    return (noise(64,seed)*.45+noise(24,seed+1)*.3+noise(9,seed+2)*.17+noise(4,seed+3)*.08)
SX,SY=.16,.5     # source
dx=u-SX; dy=v-SY
r=np.sqrt(dx*dx+dy*dy); ang=np.arctan2(dy,dx)
# 1. mass: a fan-shaped density thrown right, strongest close to the source
fan=np.exp(-(ang/0.75)**2)*(dx>-0.08)
core=np.exp(-((dx-.13)/.21)**2-(dy/.19)**2)
dens=np.clip(core*1.25+fan*np.exp(-r/.40)*.95,0,2)
n=fbm(1)
mass=(dens*(.55+.9*n))>.78
# holes and fingers torn outward: radial streak noise
radial=noise(6,9)
fingers=(dens*(.4+.9*n)+.25*(radial-.5))>.70
a=(mass|fingers).astype(np.float32)
# 2. spatter: drops scattered in the fan, elongated along their flight line (radial)
A=np.zeros((N,N),np.float32)
def drop(cx,cy,rad,elong,theta):
    x0,x1=int(max(0,cx-rad*elong-3)),int(min(N,cx+rad*elong+4)); y0,y1=int(max(0,cy-rad*elong-3)),int(min(N,cy+rad*elong+4))
    if x0>=x1 or y0>=y1: return
    X=xx[y0:y1,x0:x1]-cx; Y=yy[y0:y1,x0:x1]-cy
    c,s=np.cos(theta),np.sin(theta)
    p=X*c+Y*s; q=-X*s+Y*c
    d=np.sqrt((p/elong)**2+q*q)
    m=np.clip((rad-d)/.8+.5,0,1)
    A[y0:y1,x0:x1]=np.maximum(A[y0:y1,x0:x1],m)
for i in range(2600):
    t=rng.uniform(0,1)**1.25
    th=rng.normal(0,.55)*(.5+.6*t)
    dist=N*(.16+.66*t)
    cx=N*SX+dist*np.cos(th); cy=N*SY+dist*np.sin(th)
    rad=rng.lognormal(0.05,.6)*(1.6-1.1*t)
    el=1+rng.uniform(0,1)*(1+3*t) if rng.random()<.55 else 1+rng.uniform(0,.4)
    drop(cx,cy,min(rad,6),el,th+rng.normal(0,.12))
# a few big satellite blots near the mass edge
for i in range(40):
    th=rng.normal(0,.6); dist=N*rng.uniform(.18,.36)
    drop(N*SX+dist*np.cos(th),N*SY+dist*np.sin(th),rng.uniform(4,10),1+rng.uniform(0,.8),th)
a=np.maximum(a,A)
edge=np.minimum.reduce([u,1-u,v,1-v]); a*=np.clip(edge/.025,0,1)
a=np.asarray(Image.fromarray((a*255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(.6)),np.float32)/255
# colour: deep maroon, darker clotted patches, faint wet sheen
n3=fbm(20); n4=noise(5,30)
dark=np.array([.09,.004,.009]); base=np.array([.22,.012,.018]); wet=np.array([.33,.03,.035])
mix=np.clip((n3-.35)*2.2,0,1)[...,None]
col=dark*(1-mix)+base*mix+(wet-base)*np.clip((n4-.8)*4,0,1)[...,None]*.6
alpha=a*.97
img=Image.fromarray((np.clip(np.dstack([col,alpha[...,None]]),0,1)*255).astype(np.uint8),'RGBA')
img.save('blood_splat.png')
bg=Image.new('RGBA',img.size,(110,125,130,255)); bg.alpha_composite(img); bg.convert('RGB').save('blood_check.png')
print('ok')
