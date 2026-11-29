"""Smooth stand-in body for previews: a schoolgirl-ish figure built from ellipsoids/capsules/cone (~12k tris),
posed like the clip (arm thrown out). Returns world triangles (N,3,3) in metres, Y up."""
import numpy as np, math
def V(*a): return np.array(a,float)
def ellipsoid(c,r,nu=24,nv=16,rot=None):
    tris=[]
    P=[[None]*(nu+1) for _ in range(nv+1)]
    for j in range(nv+1):
        th=math.pi*j/nv
        for i in range(nu+1):
            ph=2*math.pi*i/nu
            p=V(math.sin(th)*math.cos(ph)*r[0],math.cos(th)*r[1],math.sin(th)*math.sin(ph)*r[2])
            if rot is not None: p=rot@p
            P[j][i]=c+p
    for j in range(nv):
        for i in range(nu):
            a,b,cc,d=P[j][i],P[j][i+1],P[j+1][i+1],P[j+1][i]
            if j>0: tris.append([a,b,cc])
            if j<nv-1: tris.append([a,cc,d])
    return tris
def capsule(a,b,r0,r1,nu=16,nv=14):
    a=V(*a);b=V(*b);ax=b-a;L=np.linalg.norm(ax);z=ax/L
    x=np.cross(z,V(0,0,1));
    if np.linalg.norm(x)<.1:x=np.cross(z,V(1,0,0))
    x/=np.linalg.norm(x);y=np.cross(z,x)
    rings=[]
    for j in range(nv+1):
        t=j/nv
        # cap shaping: hemispheres at both ends
        if t<.15: s=t/.15; h=-(1-s)*r0; rr=r0*math.sqrt(max(0,1-(1-s)**2)); base=a; 
        elif t>.85: s=(t-.85)/.15; h=s*r1; rr=r1*math.sqrt(max(0,1-s*s)); base=b
        else: s=(t-.15)/.7; h=0; rr=r0+(r1-r0)*s; base=a+ax*s
        rings.append([base+z*h+(x*math.cos(2*math.pi*i/nu)+y*math.sin(2*math.pi*i/nu))*max(rr,1e-4) for i in range(nu+1)])
    tris=[]
    for j in range(nv):
        for i in range(nu):
            p,q,r_,s_=rings[j][i],rings[j][i+1],rings[j+1][i+1],rings[j+1][i]
            tris.append([p,q,r_]);tris.append([p,r_,s_])
    return tris
def cone(c,top_r,bot_r,h,nu=40,nv=10):
    tris=[]
    rings=[[c+V(0,-h*j/nv,0)+V(math.cos(2*math.pi*i/nu),0,math.sin(2*math.pi*i/nu))*(top_r+(bot_r-top_r)*j/nv)*(1+.03*math.sin(i*1.7+j)) for i in range(nu+1)] for j in range(nv+1)]
    for j in range(nv):
        for i in range(nu):
            p,q,r_,s_=rings[j][i],rings[j][i+1],rings[j+1][i+1],rings[j+1][i]
            tris.append([p,q,r_]);tris.append([p,r_,s_])
    return tris
def rotz(a):c,s=math.cos(a),math.sin(a);return np.array([[c,-s,0],[s,c,0],[0,0,1]])
def build(at=V(0,0,0)):
    T=[]
    T+=ellipsoid(V(0,1.58,0),(.095,.115,.105),28,18)              # head
    T+=ellipsoid(V(0,1.60,-.02),(.11,.12,.11),28,18)              # hair volume
    T+=capsule((0,1.40,0),(0,1.48,0),.045,.045)                   # neck
    T+=ellipsoid(V(0,1.22,0),(.17,.22,.11),30,20)                 # chest/torso
    T+=ellipsoid(V(0,.98,0),(.15,.12,.10),26,14)                  # waist
    T+=cone(V(0,1.00,0),.15,.27,.36)                              # skirt
    # right arm thrown out and up, left arm across
    T+=capsule((.17,1.34,0),(.40,1.46,-.04),.05,.042)
    T+=capsule((.40,1.46,-.04),(.62,1.60,-.08),.042,.034)
    T+=ellipsoid(V(.67,1.63,-.09),(.05,.03,.04),14,10)
    T+=capsule((-.17,1.34,0),(-.25,1.12,-.06),.05,.042)
    T+=capsule((-.25,1.12,-.06),(-.10,1.02,-.16),.042,.034)
    # legs
    T+=capsule((-.08,.78,0),(-.09,.42,.02),.065,.048)
    T+=capsule((-.09,.42,.02),(-.09,.06,.0),.048,.036)
    T+=capsule((.08,.78,0),(.14,.43,-.06),.065,.048)
    T+=capsule((.14,.43,-.06),(.16,.06,-.02),.048,.036)
    T=np.array(T)+at
    return T
if __name__=="__main__":
    t=build(); print(t.shape)
