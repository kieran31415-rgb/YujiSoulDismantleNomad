"""Neutral face, done anatomically: 1) close the jaw by rotating the mandible about the jaw hinge,
2) bring the lips together (small harmonic residual), 3) smooth out the grin's smile lines."""
import pickle,numpy as np,scipy.sparse as sp,scipy.sparse.linalg as sla,sys
from scipy.spatial import cKDTree
A=dict(a.split('=') for a in sys.argv[1:]);g=lambda k,d:float(A.get(k,d))
ANG=g('ang',12);HY=g('hy',-0.03);HD=g('hd',-0.11);SMOOTH=g('smooth',1.0);CORNER=g('corner',-0.002);WIDTH=g('width',0.9)
H=pickle.load(open('x/head.pkl','rb'));lab=pickle.load(open('x/skin_islands.pkl','rb'))
S=H['skin'];P0=S['P'].copy();T=S['T'][~np.isin(lab,[0,2,223])[S['T']].any(1)]
key=np.round(P0,6);_,wid,inv=np.unique(key,axis=0,return_index=True,return_inverse=True);inv=inv.reshape(-1)
W=P0[wid].copy();TW=inv[T];nW=len(W);W0=W.copy()
ss=lambda e0,e1,x:(lambda t:t*t*(3-2*t))(np.clip((x-e0)/(e1-e0),0,1))
# ---- 1) jaw rotation: the mandible turns rigidly about the hinge; the skin between it and the still neck/skull
#         stretches smoothly (harmonic), so nothing folds
y,d,x=W[:,1],W[:,2],W[:,0]
CD,CY=-0.045,-0.077                      # mouth corner (depth, height)
ysplit=np.where(d>CD,-0.079,np.interp(d,[HD,CD],[HY,CY]))
E0=np.unique(np.sort(np.r_[TW[:,[0,1]],TW[:,[1,2]],TW[:,[2,0]]],1),axis=0)
Adj0=sp.coo_matrix((np.ones(2*len(E0)),(np.r_[E0[:,0],E0[:,1]],np.r_[E0[:,1],E0[:,0]])),shape=(nW,nW)).tocsr();Adj0.data[:]=1
deg0=np.asarray(Adj0.sum(1)).ravel();Lap0=sp.diags(deg0)-Adj0
th=np.radians(ANG);ry,rd=y-HY,d-HD
R=np.c_[x,HY+ry*np.cos(th)+rd*np.sin(th),HD+rd*np.cos(th)-ry*np.sin(th)]-W
core=(ysplit-y>0.012)&(d>HD+0.005)&(y>-0.15)&(d>-0.10)          # jaw bone region (chin, lower lip, jaw line)
still=(ysplit-y<0)|(d<HD-0.03)|(y<-0.19)|(deg0==0)                # skull above the line, behind the ramus, neck
still&=~core
band=~core&~still
Dj=np.zeros((nW,3));Dj[core]=R[core]
F=np.where(band)[0];C=np.where(~band)[0]
Aff=(Lap0[F][:,F]+sp.identity(len(F))*1e-6).tocsc();Afc=Lap0[F][:,C]
for k in range(3):Dj[F,k]=sla.spsolve(Aff,-Afc@Dj[C,k])
W=W+Dj
print('jaw core',core.sum(),'band',band.sum(),'max jaw move cm',round(np.linalg.norm(Dj,axis=1).max()*100,2))
# ---- 1b) lower face toward a real resting face (the uploaded neutral reference), scaled to his skull
REFW=g('ref',0.0)
if REFW>0:
    sys.path.insert(0,'ref');from load_ref import ref_model
    Q,QT,_=ref_model();Q=Q*np.array([g('rsx',0.965),1.0,g('rsz',0.885)])
    A_,B_,C_=Q[QT[:,0]],Q[QT[:,1]],Q[QT[:,2]];dense=[Q]
    for a_,b_ in [(1/3,1/3),(.5,.5),(.5,0),(0,.5),(.2,.6),(.6,.2),(.2,.2)]:dense.append(A_*(1-a_-b_)+B_*a_+C_*b_)
    dense=np.concatenate(dense);rt=cKDTree(dense)
    y,d,x=W[:,1],W[:,2],W[:,0]
    wr=ss(-0.012,-0.042,y)                          # below the cheekbones
    wr*=ss(-0.135,-0.100,d)                         # in front of the ear
    wr*=ss(-0.185,-0.150,y)                         # above the throat
    nose=ss(g('ny0',-0.074),g('ny1',-0.063),y)*(1-ss(g('nx0',0.030),g('nx1',0.042),np.abs(x)));wr*=1-nose   # not the nose (incl. its base and nostrils)
    wr*=(deg0>0)
    dd,j=rt.query(W,k=4);ww=1/(dd+1e-4);ww/=ww.sum(1,keepdims=True);tgt_=(dense[j]*ww[:,:,None]).sum(1)
    Dr=(tgt_-W)*(wr*REFW)[:,None]
    for it in range(int(g('refsmooth',70))):                             # smooth the pull so it follows the surface, not its noise
        Dr=Dr*0.5+0.5*(Adj0@Dr)/np.maximum(deg0,1)[:,None];Dr[wr<=0]=0
    W=W+Dr
    print('toward the reference: max move cm',round(np.linalg.norm(Dr,axis=1).max()*100,2))
# ---- 2) lips: harmonic closure of the remaining gap
M=pickle.load(open('x/mouthloop.pkl','rb'));loopP=M['W'][M['loop']]
tree0=cKDTree(W0);_,li=tree0.query(loopP);loop=li;L=W[loop];n=len(loop)
i0=np.argmin(L[:,0]);i1=np.argmax(L[:,0])
def chain(a,b,step):
    out=[a];i=a
    while i!=b:i=(i+step)%n;out.append(i)
    return np.array(out)
c1=chain(i0,i1,1);c2=chain(i0,i1,-1);up,lo=(c1,c2) if L[c1,1].mean()>L[c2,1].mean() else (c2,c1)
arc=lambda c:(lambda s:s/s[-1])(np.r_[0,np.cumsum(np.linalg.norm(np.diff(L[c],axis=0),axis=1))])
xc=(L[i0,0]+L[i1,0])/2;half=(L[i1,0]-L[i0,0])/2*WIDTH
yu=np.interp(.5,arc(up),L[up,1]);yl=np.interp(.5,arc(lo),L[lo,1]);yc=g('yline',(yu+yl)/2)
# the teeth (front surface height field) hold the lips out: closed lips rest on them, they don't sink in
TP=H['teeth']['P']
# smooth front surface of the teeth: frontmost tooth point per 3mm cell, fitted with a low-order surface
sel=(np.abs(TP[:,0])<0.045)&(TP[:,1]>-0.10)&(TP[:,1]<-0.06)
cells={}
for p in TP[sel]:
    k_=(int(p[0]/0.003),int(p[1]/0.003))
    if k_ not in cells or p[2]>cells[k_][2]:cells[k_]=p
Fp=np.array(list(cells.values()))
def basis(x,y):return np.c_[np.ones_like(x),x*x,y,y*y,x*x*y,x**4]
coef=np.linalg.lstsq(basis(Fp[:,0],Fp[:,1]),Fp[:,2],rcond=None)[0]
print('tooth surface fit rms mm',round(float(np.sqrt(np.mean((basis(Fp[:,0],Fp[:,1])@coef-Fp[:,2])**2))*1000),2))
def tooth_front(q):
    x_,y_=q[:,0],q[:,1];out=basis(x_,y_)@coef
    out[(np.abs(x_)>0.045)|(y_<-0.105)|(y_>-0.055)]=-1.0
    return out
print(f'after jaw: upper {yu:.3f} lower {yl:.3f} gap {100*(yu-yl):.2f}cm')
tgt={}
for c,o in ((up,lo),(lo,up)):
    t=arc(c);to=arc(o)
    for j,ti in zip(c,t):
        xx=xc-half+2*half*ti
        edge=4*ti*(1-ti)                                      # 0 at the corners, 1 mid-mouth
        lap=0.0015*edge*(-1 if c is up else 1)                # upper lip tucks just over the lower one
        u_=(xx-xc)/half;yy=yc+CORNER*u_**2+lap+g('smirk',0.0)*max(0.0,-u_)**2.2   # smirk: his left corner (no growth side) lifts
        tf=tooth_front(np.array([[xx,yy,0]]))[0]
        dz=(L[j,2]+np.interp(ti,to,L[o,2]))/2-0.004*edge
        if tf>-0.5:dz=max(dz,tf+0.002)                   # inner lip edge rests on the teeth
        tgt[loop[j]]=np.array([xx,yy,dz])
E=np.unique(np.sort(np.r_[TW[:,[0,1]],TW[:,[1,2]],TW[:,[2,0]]],1),axis=0)
Adj=sp.coo_matrix((np.ones(2*len(E)),(np.r_[E[:,0],E[:,1]],np.r_[E[:,1],E[:,0]])),shape=(nW,nW)).tocsr();Adj.data[:]=1
deg=np.asarray(Adj.sum(1)).ravel();Lap=sp.diags(deg)-Adj
r=np.sqrt(((W[:,0]-xc)/0.07)**2+((W[:,1]-yc)/0.05)**2)
free=(r<1)&(deg>0)&(W[:,2]>-0.12)&~((np.abs(W[:,0])<0.028)&(W[:,1]>-0.052))
fixed=np.array(list(tgt.keys()));free[fixed]=False
D=np.zeros((nW,3))
for i,v in tgt.items():D[i]=v-W[i]
F=np.where(free)[0];C=np.where(~free)[0]
Aff=(Lap[F][:,F]+sp.identity(len(F))*1e-6).tocsc();Afc=Lap[F][:,C]
for k in range(3):D[F,k]=sla.spsolve(Aff,-Afc@D[C,k])
W=W+D
lipzone=np.sqrt(((W[:,0]-xc)/(half+0.012))**2+((W[:,1]-yc)/0.028)**2)<1
lipzone&=(deg>0)&(W[:,2]>-0.07)&(S['N'][wid][:,2]>0.3)   # front-facing lip skin only
tf=np.full(nW,-1.0);idx=np.where(lipzone)[0];tf[idx]=tooth_front(W[idx])
need=lipzone&(tf>-0.5)
front_face=np.zeros(nW,bool);front_face[idx]=True
loopset=np.zeros(nW,bool);loopset[loop]=True
push=need&~loopset&(W[:,2]<tf+0.007)
print('lip vertices pushed out over the teeth',int(push.sum()))
W[push,2]=tf[push]+0.007
# ---- 3) smile lines: smooth the nose-to-mouth folds and the raised cheek, keep the lips and nose
def fold_mask(P):
    m=np.zeros(len(P))
    for sx in (-1,1):
        # the whole smile zone beside the mouth: nose wing -> past the mouth corner -> cheek apple
        e=np.sqrt(((P[:,0]-sx*0.047)/0.032)**2+((P[:,1]+0.068)/0.045)**2)
        m=np.maximum(m,1-np.clip((e-0.55)/0.45,0,1))
    m=m*m*(3-2*m)
    m*=np.clip((P[:,2]+0.11)/0.03,0,1)                                   # front of the face only
    if g('nosez',1):
        nosez=(1-np.clip((np.abs(P[:,0])-0.030)/0.012,0,1))*np.clip((P[:,1]+0.074)/0.010,0,1);m*=1-nosez   # keep off the nose wings
    else:
        m[(np.abs(P[:,0])<0.026)&(P[:,1]>-0.062)]=0
    lips=np.sqrt(((P[:,0]-xc)/(half+0.004))**2+((P[:,1]-yc)/0.014)**2);m*=np.clip((lips-1)/0.5,0,1)
    return m
mask=fold_mask(W)*SMOOTH
for it in range(int(g('iters',80))):
    nb=(Adj@W)/np.maximum(deg,1)[:,None]
    W=W+(nb-W)*(0.5*mask)[:,None]
    nb=(Adj@W)/np.maximum(deg,1)[:,None]
    W=W-(nb-W)*(0.53*mask)[:,None]*0.0   # (plain smoothing; shrink is small over this patch)
# relax the compressed lip skin (the grin stretched it; closing bunches it), then keep the lips on the teeth
lipm=np.clip(1-np.sqrt(((W[:,0]-xc)/(half+0.010))**2+((W[:,1]-yc)/0.022)**2),0,1)*(W[:,2]>-0.07)
phil=np.clip(1-np.sqrt(((W[:,0]-xc)/(half+0.008))**2+((W[:,1]-(yc+0.014))/0.018)**2),0,1)*(W[:,2]>-0.07)
phil[(np.abs(W[:,0])<0.022)&(W[:,1]>-0.052)]=0                       # not the nose
lipm=np.maximum(lipm,phil)
lipm=np.minimum(1,lipm*2.5)*g('lipsmooth',0.6);lipm[loop]=0
idx=np.where(lipzone)[0]
for it in range(int(g('lipiters',45))):
    nb=(Adj@W)/np.maximum(deg,1)[:,None];W=W+(nb-W)*lipm[:,None]
    tf2=tooth_front(W[idx]);lim=tf2+0.007;sel_=(tf2>-0.5)&~loopset[idx]&(W[idx,2]<lim)
    W[idx[sel_],2]=lim[sel_]                       # lips settle on the teeth, smoothly
# final light clean-up of the lip surface only (no pushing, no volume change)
LF=g('lipfinal',0.0)
if LF>0:
    band=np.clip(1-np.sqrt(((W[:,0]-xc)/(half+0.006))**2+((W[:,1]-yc)/0.016)**2),0,1)*(W[:,2]>-0.07)
    band=np.minimum(1,band*3)*LF
    for it in range(int(g('lfiters',8))):
        nb=(Adj@W)/np.maximum(deg,1)[:,None];W=W+(nb-W)*band[:,None]
# the nose is never part of the expression change: restore it exactly, fading over 1cm
nz=(1-ss(0.032,0.044,np.abs(W0[:,0])))*ss(-0.0605,-0.0545,W0[:,1])*ss(-0.014,-0.006,W0[:,2])
W=W*(1-nz[:,None]*g('lock',1))+W0*nz[:,None]*g('lock',1)
Dall=W-W0
print('max move cm',np.round(np.abs(Dall).max(0)*100,2))
pickle.dump(dict(xc=xc,half=half,yc=yc),open('x/foldparams.pkl','wb'))
out={'skin':dict(P=W[inv],N=S['N'],UV=S['UV'],T=T)}
live=np.where(deg>0)[0];tr=cKDTree(W0[live])     # only skin that is still part of the face (not the removed mouth interior)
for nm in ['mask','eyes','brows','ring']:
    p=H[nm];dd,j=tr.query(p['P'],k=6);ww=1/(dd+1e-4);ww/=ww.sum(1,keepdims=True)
    out[nm]=dict(p);out[nm]['P']=p['P']+(Dall[live][j]*ww[:,:,None]).sum(1)
# the growth's lower corner rested on the grinning lip: where it now floats in front of the skin, lay it back on
Sk=W[inv];front=(S['N'][:,2]>0.2)&(Sk[:,2]>-0.08);ft=cKDTree(Sk[front][:,:2]);SD=Sk[front][:,2]
M=out['mask']['P'].copy();low=M[:,1]<-0.045
dd,j=ft.query(M[:,:2],k=3);surf=SD[j].max(1)
over=M[:,2]-(surf+0.005);fix=low&(over>0)
fade=np.clip((-0.045-M[:,1])/0.012,0,1)
M[fix,2]-=over[fix]*fade[fix]
print('growth vertices laid back onto the skin',int(fix.sum()),'max cm',round(float((over*fade)[fix].max()*100) if fix.any() else 0,2))
out['mask']['P']=M
pickle.dump(out,open('x/head_neutral.pkl','wb'))
