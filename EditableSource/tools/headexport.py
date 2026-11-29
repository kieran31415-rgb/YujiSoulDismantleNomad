import pickle,numpy as np,struct
from PIL import Image
Image.MAX_IMAGE_PIXELS=None
H=pickle.load(open('x/head_final2.pkl','rb'))
OUT='/home/claude/src/ShrineBeta/Assets/TrueForm'
def ycut(d):t=np.clip((-0.08-d)/0.16,0,1);return -0.15+0.05*t
def vnorm(P,T):
    n=np.cross(P[T[:,1]]-P[T[:,0]],P[T[:,2]]-P[T[:,0]]);N=np.zeros_like(P)
    for i in range(3):np.add.at(N,T[:,i],n)
    return N/(np.linalg.norm(N,axis=1,keepdims=True)+1e-12)
def write(name,P,N,UV,T,W,texid=None,maxsize=1024,solid=None):
    uv=np.mod(UV,1.0)
    if texid is not None:
        tex=Image.open(f'tex/t{texid}.png').convert('RGB');Wd,Ht=tex.size
        x0,x1=int(uv[:,0].min()*Wd)-8,int(np.ceil(uv[:,0].max()*Wd))+8;y0,y1=int(uv[:,1].min()*Ht)-8,int(np.ceil(uv[:,1].max()*Ht))+8
        x0,y0=max(0,x0),max(0,y0);x1,y1=min(Wd,x1),min(Ht,y1)
        cr=tex.crop((x0,y0,x1,y1));sc=min(1.0,maxsize/max(cr.size));cr=cr.resize((max(8,int(cr.width*sc)),max(8,int(cr.height*sc))),Image.LANCZOS)
        nu=(uv[:,0]*Wd-x0)/(x1-x0);nv=1.0-(uv[:,1]*Ht-y0)/(y1-y0)
    else:
        cr=Image.new('RGB',(8,8),tuple(int(c*255) for c in solid));nu=np.full(len(P),.5);nv=np.full(len(P),.5)
    cr.save(f'{OUT}/{name}.png',optimize=True)
    with open(f'{OUT}/{name}.mesh','wb') as f:
        f.write(b'SHTF');f.write(struct.pack('<iii',2,len(P),T.size))
        f.write(np.c_[P,N,nu,nv,W].astype('<f4').tobytes());f.write(T.astype('<i4').tobytes())
    print(name,len(P),len(T),'tex',cr.size)
    return cr,nu,nv
S=H['skin'];P=S['P'];h=P[:,1]-ycut(P[:,2]);w=1-np.clip(h/0.05,0,1);w=w*w*(3-2*w)
ring=S['ring']&(h<0.02);w[ring]=2.0
cr,nu,nv=write('head_skin',P,S['N'],S['UV'],S['T'],w,10,2048)
# model skin colour (median of face texels) for tone matching
a=np.asarray(cr).astype(float)/255;fx=(np.clip(nu,0,.999)*cr.width).astype(int);fy=((1-np.clip(nv,0,.999))*cr.height).astype(int)
face=(np.abs(P[:,0])<0.06)&(P[:,1]>-0.10)&(P[:,1]<0.06)&(P[:,2]>-0.06)
print('MODEL_HEAD_SKIN',np.median(a[fy[face],fx[face]],0).round(4))
M=H['mask'];write('head_mask',M['P'],M['N'],M['UV'],M['T'],np.zeros(len(M['P'])),0,1024)
E=H['eyes']
import scipy.sparse as sp,scipy.sparse.csgraph as cg
_m=sp.coo_matrix((np.ones(2*len(E['T'])),(np.r_[E['T'][:,0],E['T'][:,1]],np.r_[E['T'][:,1],E['T'][:,2]])),shape=(len(E['P']),)*2)
_k,_lab=cg.connected_components(_m,directed=False);keep=[]
for c in range(_k):
    sel=_lab==c;ctr=E['P'][sel].mean(0)
    # eyeballs only (the clear cornea shells render grey when opaque); no small extra eye under his left eye
    if sel.sum()>250 and not (ctr[0]<-0.045 and ctr[1]<-0.01):keep.append(c)
ET=E['T'][np.isin(_lab[E['T'][:,0]],keep)];print('eye comps kept',keep)
write('head_eyes',E['P'],E['N'],E['UV'],ET,np.zeros(len(E['P'])),3,512)
Bw=H['brows'];BT=np.r_[Bw['T'],Bw['T'][:,[0,2,1]]];write('head_brows',Bw['P'],vnorm(Bw['P'],Bw['T']),Bw['UV'],BT,np.zeros(len(Bw['P'])),None,solid=(0.16,0.09,0.08))
R=H['ring'];write('head_ring',R['P'],R['N'],R['UV'],R['T'],np.zeros(len(R['P'])),22,128)
print('ring verts',int(ring.sum()))
