"""R66 'Cube' prototype (offline preview, 1:1 design for the C# ShrineCube).

Clip reference (JJK S02E15, Sukuna dicing the girl): the body turns black, a tight white grid (a 3D lattice cut
through it, a few cm apart) and a bright white rim appear on it, then from the head down it bursts into hundreds of
small black chunks with white L/Z edges and speed streaks that fly off and vanish (~0.45s sweep, ~0.65s total);
blood is thrown the way the pieces go.
"""
import math, os, sys, struct, subprocess
import numpy as np
from PIL import Image
sys.path.insert(0,'/home/claude/fuga/proto')
from fuga_proto import Camera, clip_project
import body as BODY

def V(*a): return np.array(a,float)
def norm(v): n=np.linalg.norm(v); return v/n if n>1e-12 else v
def smooth(x): x=min(max(x,0),1); return x*x*(3-2*x)
UP=V(0,1,0)
B_SPLAT,B_SOLID,B_GLOW,B_LINE=range(4)
BATCH_TEX=["blood",None,"glow","blade"]
TEXFILE={"blood":"cube_blood","glow":"fuga_glow","blade":"fx_blade"}

# ---------------- tuning (same names as the C#) ----------------
CELL=.030          # grid spacing (the size of each cube)
FRONT_DELAY=.07    # grid shows alone this long before the head starts to go
SWEEP=.40          # head-to-feet break-up time
JITTER=.035        # ragged front (s)
PIECE_LIFE=(.30,.55)
LINE_PX=1.35       # grid line width in pixels (min)
LINE_MIN=.0016     # metres
RIM_K=2.4          # rim width vs grid line
MAX_PIECES=600
SURF=.0025         # lines lifted off the surface

class Fx:
    def __init__(s): s.v=[[] for _ in BATCH_TEX]; s.uv=[[] for _ in BATCH_TEX]; s.c=[[] for _ in BATCH_TEX]; s.t=[[] for _ in BATCH_TEX]
    def quad(s,b,p,uv,c):
        k=len(s.v[b]); s.v[b]+=list(p); s.uv[b]+=list(uv); s.c[b]+=[c]*4 if np.ndim(c)==1 else list(c)
        s.t[b]+=[k,k+1,k+2,k,k+2,k+3]
    def seg(s,b,a,bb,eye,w,c,c2=None):
        d=bb-a; m=(a+bb)*.5
        side=np.cross(d,m-eye); n=np.linalg.norm(side)
        if n<1e-12: return
        side=side/n*w
        c2=c if c2 is None else c2
        s.quad(b,[a-side,a+side,bb+side,bb-side],[(0,0),(1,0),(1,1),(0,1)],[c,c,c2,c2])

class Cube:
    def __init__(s,tris,eye,rng):
        s.rng=rng
        centre=tris.reshape(-1,3).mean(0)
        f=centre-eye; f[1]=0; s.fwd=norm(f); s.right=norm(np.cross(UP,s.fwd))
        s.axes=[UP,s.right,s.fwd]
        s.tris=tris
        n=np.cross(tris[:,1]-tris[:,0],tris[:,2]-tris[:,0]); s.nrm=n/(np.linalg.norm(n,axis=1,keepdims=True)+1e-12)
        cen=tris.mean(1)
        ys=tris[:,:,1]; s.top=ys.max(); s.bottom=ys.min()
        # cells
        key=np.floor(np.stack([cen@a for a in s.axes],1)/CELL).astype(int)
        cells={}
        for i,k in enumerate(map(tuple,key)):
            cells.setdefault(k,[]).append(i)
        s.cell_of=np.zeros(len(tris),int); s.cells=[]
        for ci,(k,idx) in enumerate(cells.items()):
            s.cell_of[idx]=ci
            c=cen[idx].mean(0); nn=norm(s.nrm[idx].sum(0))
            h=(s.top-c[1])/max(s.top-s.bottom,.1)
            tb=FRONT_DELAY+SWEEP*h+rng.uniform(-JITTER,JITTER)
            s.cells.append(dict(p=c,n=nn,tb=max(.0,tb)))
        s.tbreak=np.array([s.cells[c]['tb'] for c in s.cell_of])
        # grid segments: three families of planes CELL apart
        segs=[];segcell=[]
        for ti,t in enumerate(tris):
            off=s.nrm[ti]*SURF
            for a in s.axes:
                d=t@a/CELL
                lo,hi=math.floor(d.min())+1,math.floor(d.max())
                for k in range(lo,hi+1):
                    pts=[]
                    for e in range(3):
                        p,q=t[e],t[(e+1)%3]; dp,dq=d[e],d[(e+1)%3]
                        if (dp-k)*(dq-k)<0:
                            u=(k-dp)/(dq-dp); pts.append(p+(q-p)*u)
                    if len(pts)==2: segs.append((pts[0]+off,pts[1]+off)); segcell.append(ti)
        s.segs=np.array(segs); s.segtri=np.array(segcell)
        # edge adjacency (welded at 1mm)
        q=np.round(tris*1000).astype(np.int64)
        edges={}
        for ti in range(len(tris)):
            for e in range(3):
                a=tuple(q[ti,e]);b=tuple(q[ti,(e+1)%3]); k=(a,b) if a<b else (b,a)
                edges.setdefault(k,[]).append((ti,e))
        s.edges=[]
        for k,lst in edges.items():
            ti,e=lst[0]; other=lst[1][0] if len(lst)>1 else -1
            s.edges.append((ti,other,tris[ti,e],tris[ti,(e+1)%3]))
        s.pieces=[]; s.spawned=np.zeros(len(s.cells),bool)
        s.splats=[]; s.drops=[]
        print("tris",len(tris),"cells",len(s.cells),"grid segs",len(s.segs),"edges",len(s.edges))

    def spawn(s,t):
        for ci,c in enumerate(s.cells):
            if s.spawned[ci] or c['tb']>t: continue
            s.spawned[ci]=True
            r=s.rng
            if len(s.cells)>MAX_PIECES and r.random()>MAX_PIECES/len(s.cells): continue
            jitter=norm(s.fwd+r.normal(0,.45,3)*V(1,.6,1))
            v=jitter*r.uniform(1.6,4.2)+c['n']*r.uniform(.3,1.1)+UP*r.uniform(0,.6)
            size=CELL*r.uniform(.7,1.05)
            path=r.integers(0,8)
            s.pieces.append(dict(p=c['p'].copy(),v=v,t0=t,life=r.uniform(*PIECE_LIFE),size=size,
                axis=norm(r.normal(0,1,3)),spin=math.radians(r.uniform(250,700)),q0=r.uniform(0,6.28),path=path,
                streak=r.random()<.45))
            if r.random()<.16:
                s.drops.append(dict(p=c['p'].copy(),v=v*r.uniform(.7,1.1),t0=t,life=r.uniform(.35,.6),size=r.uniform(.006,.016)))

    def step(s,dt,t):
        s.spawn(t)
        for P in s.pieces+s.drops:
            # they hang in a dense cloud for an instant, then fling away (ease-in), as in the clip
            age=t-P['t0']; ramp=.22+.78*smooth(age/.12)
            P['v']=P['v']+V(0,-3.0,0)*dt; P['v']*=math.exp(-.6*dt); P['p']=P['p']+P['v']*dt*ramp

    def build(s,fx,cam,t,world_out):
        eye=cam.pos
        px=2*math.tan(math.radians(80)/2)/cam.H
        alive=s.tbreak>t
        world_out.append((s.tris[alive],np.tile(V(.018,.018,.022),(alive.sum(),1))))
        flash=1+.6*max(0,1-t/.06)
        # splats
        for sp in s.splats:
            g=smooth((t-sp['t0'])/.10)
            if g<=0: continue
            c=V(1,1,1,1)
            hw=sp['size']*(.35+.65*g)
            u=sp['u']*hw; w=sp['w']*hw*.75
            p=sp['p']
            fx.quad(B_SPLAT,[p-u-w,p+u-w,p+u+w,p-u+w],[(0,0),(1,0),(1,1),(0,1)],c)
        # grid lines
        live=alive[s.segtri]
        for (a,b) in s.segs[live]:
            dist=np.linalg.norm((a+b)*.5-eye)
            w=max(LINE_MIN,dist*px*LINE_PX*.5)*flash
            fx.seg(B_LINE,a,b,eye,w,V(1.15,1.15,1.15,.95))
        # rim: silhouette edges of the remaining body, and the torn front
        for (ti,oi,a,b) in s.edges:
            fa=np.dot(s.nrm[ti],(a+b)*.5-eye)<0
            fb=oi<0 or np.dot(s.nrm[oi],(a+b)*.5-eye)<0
            if oi<0: fb=False
            if fa==fb: continue
            ref=ti if fa else oi
            if not alive[ref]: continue
            off=s.nrm[ref]*SURF*1.5
            dist=np.linalg.norm((a+b)*.5-eye)
            w=max(LINE_MIN,dist*px*LINE_PX*.5)*RIM_K*flash
            fx.seg(B_GLOW,a+off,b+off,eye,w*3,V(1,1,1,.14*flash))
            fx.seg(B_LINE,a+off,b+off,eye,w,V(1.2,1.2,1.2,1))
        # pieces
        SHARD=[(0,1),(1,2),(0,1,2),(1,2,3),(2,3,0),(3,0,1),(0,1,2),(2,3)]
        for P in s.pieces:
            a=(t-P['t0'])/P['life']
            if a<0 or a>=1: continue
            fade=1-smooth((a-.55)/.45)
            ang=P['q0']+P['spin']*(t-P['t0'])
            R=rot(P['axis'],ang)
            hs=P['size']*.5*(.75+.25*fade)
            C=[P['p']+R@V(x,y,0)*hs for (x,y) in ((-1,-1),(1,-1),(1,1),(-1,1))]
            fx.quad(B_SOLID,C,[(0,0),(1,0),(1,1),(0,1)],V(.01,.01,.012,fade))
            dist=np.linalg.norm(P['p']-eye)
            w=max(LINE_MIN*1.1,dist*px*1.6*.5)
            for e in SHARD[P['path']]:
                fx.seg(B_LINE,C[e],C[(e+1)%4],eye,w,V(1.35,1.35,1.35,fade))
            if P['streak'] and t-P['t0']<.16:
                k=1-(t-P['t0'])/.16
                vd=norm(P['v']); L=np.linalg.norm(P['v'])*.045*k
                side=norm(np.cross(vd,P['p']-eye))
                for m in (-1,0,1):
                    o=P['p']+side*m*hs*.7
                    fx.seg(B_LINE,o-vd*(hs+L),o-vd*hs,eye,w*.55,V(1,1,1,.55*k*fade),V(1,1,1,0))
        for D in s.drops:
            a=(t-D['t0'])/D['life']
            if a<0 or a>=1: continue
            fade=1-smooth((a-.5)/.5)
            along=norm(D['v'])*D['size']*(1.5+1.5*min(1,np.linalg.norm(D['v'])/3))
            fx.seg(B_LINE,D['p']-along,D['p']+along*.3,eye,D['size']*.45,V(.32,.012,.02,fade*.95))

def rot(ax,a):
    x,y,z=ax; c,s=math.cos(a),math.sin(a); C=1-c
    return np.array([[c+x*x*C,x*y*C-z*s,x*z*C+y*s],[y*x*C+z*s,c+y*y*C,y*z*C-x*s],[z*x*C-y*s,z*y*C+x*s,c+z*z*C]])

# ---------------- world: floor + back wall (raycast targets for the splats) ----------------
WALL_Z=2.4
def world_geo():
    tris=[];cols=[]
    def quad(a,b,c,d,col):
        tris.append([a,b,c]);tris.append([a,c,d]);cols.extend([col,col])
    G=1.0
    for i in range(-6,6):
        for j in range(-4,3):
            sh=.20+.025*((i+j)%2); quad(V(i,0,j),V(i+G,0,j),V(i+G,0,j+G),V(i,0,j+G),V(sh*.85,sh,sh*.97))
    for i in range(-6,6):
        for j in range(0,4):
            sh=.24+.02*((i+j)%2); quad(V(i,j,WALL_Z),V(i,j+G,WALL_Z),V(i+G,j+G,WALL_Z),V(i+G,j,WALL_Z),V(sh*.8,sh*.95,sh*.95))
    return np.array(tris),np.array(cols)
def raycast(o,d):
    best=None
    if d[2]>1e-6:
        t=(WALL_Z-o[2])/d[2]; p=o+d*t
        if t>0 and 0<p[1]<4: best=(t,p,V(0,0,-1))
    if d[1]<-1e-6:
        t=-o[1]/d[1]
        if t>0 and (best is None or t<best[0]): best=(t,o+d*t,V(0,1,0))
    return best
def place_splats(cube,t0,rng):
    """Blood thrown the way the pieces go. One big splat where the spray meets the first surface behind the body
    (from the chest), a smaller one off to the side of it, and one on the floor running from the feet the same way.
    The texture's source end (left) sits toward the body; on a wall hit square-on the spray runs downward a little."""
    out=[]
    for k,(height,size,side) in enumerate(((1.25,1.55,0),(.95,.95,rng.choice([-1,1])*.35))):
        o=V(0,height,0)
        d=norm(cube.fwd+cube.right*side+UP*rng.uniform(-.12,.05))
        h=raycast(o,d)
        if not h or h[0]>7: continue
        dist,p,n=h
        flat=d-n*np.dot(d,n)
        if np.linalg.norm(flat)<.35: flat=flat+V(0,-.5,0)-n*np.dot(V(0,-.5,0),n)   # square-on: let it run down
        u=norm(flat); w=norm(np.cross(n,u))
        size*=1+.08*dist
        out.append(dict(p=p+n*.004+u*size*.30,u=u,w=w,size=size,t0=t0+.12+.06*k+dist/6.0))
    # floor: from under the feet, thrown along fwd
    out.append(dict(p=V(0,.003,0)+cube.fwd*.55,u=cube.fwd,w=cube.right,size=1.1,t0=t0+.40))
    return out

def load_textures():
    out={};names=[]
    for n in ["blood","glow","blade"]:
        a=np.array(Image.open(os.path.join('/home/claude/fuga/proto/fx',TEXFILE[n]+'.png')).convert('RGBA')).astype(np.float32)/255
        out[n]=a[::-1].copy();names.append(n)
    return names,out

def render(cube,cam,t,path,names,texs,world,bg=(.10,.13,.13)):
    W,H=cam.W,cam.H
    ys=np.linspace(0,1,H)[:,None]; top=np.array([.05,.07,.07]); hor=np.array(bg)
    sky=np.repeat((top[None,:]*(1-ys)+hor[None,:]*ys)[:,None,:],W,1).astype(np.float32)
    fx=Fx(); wl=[]
    cube.build(fx,cam,t,wl)
    wt,wc=world
    allt=np.concatenate([wt]+[x[0] for x in wl]); allc=np.concatenate([wc]+[x[1] for x in wl])
    wv=cam.to_view(allt.reshape(-1,3)).reshape(-1,3,3)
    wp=clip_project(cam,wv,np.repeat(allc[:,None,:],3,1))
    tex_index={n:i for i,n in enumerate(names)}
    fxt=[];fxid=[]
    for b in range(len(BATCH_TEX)):
        if not fx.t[b]: continue
        v=np.array(fx.v[b]);uv=np.array(fx.uv[b],float);c=np.array(fx.c[b])
        idx=np.array(fx.t[b]).reshape(-1,3)
        tv=cam.to_view(v[idx].reshape(-1,3)).reshape(-1,3,3)
        pr=clip_project(cam,tv,np.concatenate([uv[idx],c[idx]],-1))
        if len(pr)==0: continue
        pr=np.array(pr)
        fxt.append(pr); fxid+=[tex_index[BATCH_TEX[b]] if BATCH_TEX[b] else -1]*len(pr)
    fxt=np.concatenate(fxt,0) if fxt else np.zeros((0,3,10))
    with open('/tmp/cframe.bin','wb') as f:
        f.write(struct.pack('ii',W,H));f.write(sky.tobytes())
        f.write(struct.pack('i',len(names)))
        for n in names:
            a=texs[n]; f.write(struct.pack('iiii',a.shape[1],a.shape[0],0,0)); f.write(a.astype(np.float32).tobytes())
        wp=np.array(wp)
        f.write(struct.pack('i',len(wp)));f.write(wp.astype(np.float32).tobytes())
        f.write(struct.pack('i',len(fxt)))
        for tri,tid in zip(fxt,fxid):
            f.write(struct.pack('i',tid));f.write(tri.astype(np.float32).tobytes())
    subprocess.run(['/home/claude/fuga/proto/raster','/tmp/cframe.bin','/tmp/cframe.out'],check=True)
    img=np.fromfile('/tmp/cframe.out',np.float32).reshape(H,W,3)
    Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8)).save(path)

if __name__=="__main__":
    out=sys.argv[1]; view=sys.argv[2]; times=sys.argv[3]
    W,H=(int(sys.argv[4]),int(sys.argv[5])) if len(sys.argv)>5 else (640,480)
    rng=np.random.default_rng(3)
    names,texs=load_textures()
    tris=BODY.build()
    if view=="player": cam=Camera(V(.15,1.62,-1.9),math.radians(-4),math.radians(-6),80,W,H); eye=cam.pos
    elif view=="close": cam=Camera(V(.1,1.45,-1.25),math.radians(-2),math.radians(-8),60,W,H); eye=V(.15,1.62,-1.9)
    elif view=="low": cam=Camera(V(-.9,.55,-.9),math.radians(40),math.radians(22),70,W,H); eye=V(0,1.62,-1.9)
    else: cam=Camera(V(-2.4,1.3,.4),math.radians(80),math.radians(-4),70,W,H); eye=V(0,1.62,-1.9)
    cube=Cube(tris,eye,rng)
    cube.splats=place_splats(cube,0,rng)
    world=world_geo()
    os.makedirs(out,exist_ok=True)
    dt=1/240.; t=0.; k=0
    if times=="-":
        end=1.1; step=1/30.*float(os.environ.get('SLOW','1')); tn=0
        while t<=end:
            if t>=tn-1e-9: render(cube,cam,t,'%s/%04d.png'%(out,k),names,texs,world); k+=1; tn+=step
            cube.step(dt,t); t+=dt
    else:
        ts=[float(x) for x in times.split(',')]
        while t<=max(ts)+1e-6:
            for tt in ts:
                if abs(t-tt)<dt*.5: render(cube,cam,t,'%s/t_%05.3f.png'%(out,t),names,texs,world)
            cube.step(dt,t); t+=dt
    print('done')
