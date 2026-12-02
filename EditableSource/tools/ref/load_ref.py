import pickle,numpy as np
def ref_model():
    """reference head in Sukuna model coords (x his-right +, y up from the eyes, d forward from the nose bridge), uniform scale by eye-to-mouth"""
    V,T=pickle.load(open('/home/claude/refface/face.pkl','rb'));Bn=pickle.load(open('/home/claude/refface/bones.pkl','rb'))
    W=np.c_[V[:,0],-V[:,1],-V[:,2]]*13.9743               # object -> world (Y up, Z forward)
    W[:,0]*=-1;T=T[:,[0,2,1]]                             # mirror so +x is his right (Blender .L is his left)
    eye_y=Bn['ORG-eye.L'][1];mouth_y=(Bn['ORG-lip.T.L.001'][1]+Bn['ORG-lip.B.L.001'][1])/2
    s=0.082/(eye_y-mouth_y)                               # Sukuna: lips meet 8.2cm below the eyes
    mid=np.abs(W[:,0])<6;sel=mid&(np.abs(W[:,1]-eye_y)<15);bridge=W[sel,2].max()
    Q=np.c_[(W[:,0]+5.64)*s,(W[:,1]-eye_y)*s,(W[:,2]-bridge)*s]
    return Q,T,s
