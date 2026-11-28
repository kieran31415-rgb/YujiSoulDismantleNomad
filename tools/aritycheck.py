#!/usr/bin/env python3
"""Best-effort arity check: for calls to methods declared in our sources, at least one declaration with that
name must accept the call's argument count. Prints mismatches (may include false positives where an external
API shares the name)."""
import re, sys, os, glob
sys.path.insert(0,os.path.dirname(__file__))
from cscheck import strip

root=sys.argv[1]
only=set(sys.argv[2:])
files=glob.glob(os.path.join(root,'**','*.cs'),recursive=True)
srcs={f:strip(open(f,encoding='utf-8-sig').read()) for f in files}

def split_args(s):
    depth=0;args=[];cur=''
    for ch in s:
        if ch in '([{<' and not (ch=='<' and False):
            if ch in '([{':depth+=1
        if ch in ')]}':depth-=1
        if ch==',' and depth==0:args.append(cur);cur=''
        else:cur+=ch
    if cur.strip():args.append(cur)
    return [a for a in args]

decls={}
declre=re.compile(r'(?:(?:public|private|internal|protected|static|override|virtual|sealed|new|unsafe|extern)\s+)+[\w<>\[\],\.\?]+\s+(\w+)\s*\(')
for f,s in srcs.items():
    for m in declre.finditer(s):
        name=m.group(1)
        i=m.end();depth=1;j=i
        while j<len(s) and depth>0:
            if s[j]=='(':depth+=1
            elif s[j]==')':depth-=1
            j+=1
        params=s[i:j-1].strip()
        # generic angle brackets inside params: protect commas inside <>
        p2=re.sub(r'<[^<>]*>','T',params)
        plist=[p for p in split_args(p2)] if p2 else []
        total=len(plist)
        req=sum(1 for p in plist if '=' not in p and not p.strip().startswith('params'))
        varargs=any(p.strip().startswith('params') for p in plist)
        decls.setdefault(name,[]).append((req,total,varargs,os.path.relpath(f,root)))

callre=re.compile(r'(?<![\w.])(?:[\w\]\)]+\.)*(\w+)\s*\(')
bad=[]
for f,s in srcs.items():
    rel=os.path.relpath(f,root)
    if only and rel not in only:continue
    for m in callre.finditer(s):
        name=m.group(1)
        if name not in decls:continue
        # skip declarations themselves
        pre=s[max(0,m.start()-60):m.start()]
        if re.search(r'(void|bool|int|float|string|Vector3|Color|Mesh|Material|MeshRenderer|Renderer|static|ShrineVfxDriver|RagdollHand|Creature|object|SpellCastData|IEnumerator|Collider|CleaveHitInfo|Texture2D|GameObject|Transform|Quaternion|Bounds|ModOptionInt\[\]|T)\s+$',pre):continue
        if re.search(r'\bnew\s+$',pre):continue
        i=m.end();depth=1;j=i
        while j<len(s) and depth>0:
            if s[j]=='(':depth+=1
            elif s[j]==')':depth-=1
            j+=1
        inner=s[i:j-1]
        n=len(split_args(inner)) if inner.strip() else 0
        ok=any((req<=n<=total) or (var and n>=req) for req,total,var,_ in decls[name])
        if not ok:
            line=s.count('\n',0,m.start())+1
            bad.append('%s:%d %s(%d args) decls=%s'%(rel,line,name,n,[(a,b) for a,b,_,_ in decls[name]]))
print('\n'.join(bad) if bad else 'arity OK')
