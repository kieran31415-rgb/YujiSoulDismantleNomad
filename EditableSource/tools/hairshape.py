import numpy as np,pickle,sys
from scipy.spatial import cKDTree
from glbload import GLB
SIDE=float(sys.argv[1]);TILT=float(sys.argv[2])
v,f,uv=pickle.load(open('hair/final.pkl','rb'));v=v.copy()
g=GLB('out/sukuna_no_wheel_no_weapons.glb')
Ps=[];Ns=[]
for P,N,u,idx,mt in g.prims('Body_Body1_0'):Ps.append(np.c_[P[:,0],P[:,1],-P[:,2]]);Ns.append(np.c_[N[:,0],N[:,1],-N[:,2]])
BP=np.concatenate(Ps);BN=np.concatenate(Ns);BN/=np.linalg.norm(BN,axis=1,keepdims=True)
s=BP[:,1]>0.232-0.08;BP,BN=BP[s],BN[s];tree=cKDTree(BP)
EYEY=0.232;BR=0.1039
y=v[:,1]-EYEY;d=v[:,2]-BR
ss=lambda a,b,x:np.clip((x-a)/(b-a),0,1)**2*(3-2*np.clip((x-a)/(b-a),0,1))
# 1) front: rotate the fringe up and back about a lateral axis above the ears
piv=np.array([0.10,-0.11])                     # (height, depth) pivot
w=ss(-0.13,-0.03,d)*(1-0.5*ss(0.12,0.18,y))
th=np.radians(TILT)*w
ry=y-piv[0];rd=d-piv[1]
y2=piv[0]+ry*np.cos(th)+rd*np.sin(th)          # front points swing up...
d2=piv[1]+rd*np.cos(th)-ry*np.sin(th)          # ...and back
v[:,1]=EYEY+y2;v[:,2]=BR+d2
# 2) sides: shrink the hair's sideways distance from the skull (low on the sides most, top untouched)
_,j=tree.query(v);off=v-BP[j]
side=np.abs(BN[j][:,0])                         # how much the scalp there faces sideways
wy=1-ss(0.10,0.16,v[:,1]-EYEY)
k=1-SIDE*side*wy
v=BP[j]+off*k[:,None]
# 3) height: compress everything above the crown so the hair stands ~30% lower
VERT=float(sys.argv[3]) if len(sys.argv)>3 else 0.7
yy=v[:,1]-EYEY;yT=0.11
over=np.maximum(yy-yT,0);v[:,1]=EYEY+np.where(yy>yT,yT+over*VERT+0*over,yy)
# never inside the skull
_,j=tree.query(v);h=((v-BP[j])*BN[j]).sum(1);m=h<0.003
v[m]+=BN[j][m]*(0.003-h[m])[:,None]
pickle.dump((v,f,uv),open('hair/shaped.pkl','wb'))
print('done',round(SIDE,2),TILT)
