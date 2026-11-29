import numpy as np,pickle
from scipy import ndimage as nd
from PIL import Image
v,f,_,lo,cell=pickle.load(open('hair/dec28000.pkl','rb'))
_,_,_,_,G=pickle.load(open('hair/mc.pkl','rb'))
occ=nd.gaussian_filter(G.astype(np.float32),5.0)          # ~1cm neighbourhood fill: high in crevices
ij=(v-lo)/cell;ao=nd.map_coordinates(occ,ij.T,order=1)
c=np.array([0,0.232+0.03,0.0]);c[2]=np.median(v[:,2]);r=np.linalg.norm(v-c,axis=1)
tip=np.clip((r-np.percentile(r,30))/(np.percentile(r,99)-np.percentile(r,30)),0,1)
aon=(ao-np.percentile(ao,5))/(np.percentile(ao,95)-np.percentile(ao,5))
shade=np.clip(0.70-0.45*(aon-0.5)+0.25*(tip-0.5),0.02,0.98)
uv=np.c_[shade,np.full(len(v),0.5)]
pickle.dump((v,f,uv),open('hair/final.pkl','wb'))
# 1-D colour ramp (crevice -> base -> lit tip), Sukuna's salmon pink
W=256;t=np.linspace(0,1,W)[:,None]
k=np.array([[0.0,0.52,0.26,0.28],[0.35,0.70,0.36,0.38],[0.65,0.90,0.52,0.54],[1.0,1.00,0.76,0.74]])
col=np.stack([np.interp(t[:,0],k[:,0],k[:,i]) for i in (1,2,3)],1)
img=np.repeat((col*255).astype(np.uint8)[None],8,0);Image.fromarray(img).save('hair/hair_ramp.png')
print(len(v),len(f),'shade',np.percentile(shade,[5,50,95]).round(2))
