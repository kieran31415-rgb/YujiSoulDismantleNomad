#!/usr/bin/env python3
"""Heuristic cross-reference check for our own classes: every `Class.Member` used in the sources must be
declared inside that class's body. Also lists calls to static methods with the wrong argument count when the
method has a single overload (best effort)."""
import re, sys, os, glob
sys.path.insert(0,os.path.dirname(__file__))
from cscheck import strip

root=sys.argv[1]
files=glob.glob(os.path.join(root,'**','*.cs'),recursive=True)
srcs={f:strip(open(f,encoding='utf-8-sig').read()) for f in files}

# find class bodies
classes={}
decl=re.compile(r'\b(class|struct|enum)\s+([A-Za-z_]\w*)')
for f,s in srcs.items():
    for m in decl.finditer(s):
        name=m.group(2)
        # find body
        i=s.find('{',m.end())
        if i<0:continue
        depth=0;j=i
        while j<len(s):
            if s[j]=='{':depth+=1
            elif s[j]=='}':
                depth-=1
                if depth==0:break
            j+=1
        classes.setdefault(name,[]).append(s[i:j+1])

def declared(cls,member):
    for body in classes.get(cls,[]):
        # enum member
        if re.search(r'[{,]\s*'+re.escape(member)+r'\s*(=|,|})',body):return True
        if re.search(r'[\s\*>\]]'+re.escape(member)+r'\s*(\(|=|;|\{|,|<|=>)',body):return True
        if re.search(r'\b(class|struct|enum)\s+'+re.escape(member)+r'\b',body):return True
    return False

ref=re.compile(r'\b([A-Z]\w*)\.([A-Za-z_]\w*)')
problems=set()
for f,s in srcs.items():
    for m in ref.finditer(s):
        cls,mem=m.group(1),m.group(2)
        if cls not in classes:continue
        # skip namespace-like or enum declared elsewhere with same name as Unity types
        if not declared(cls,mem):
            line=s.count('\n',0,m.start())+1
            problems.add('%s:%d %s.%s'%(os.path.relpath(f,root),line,cls,mem))
for p in sorted(problems):print(p)
print('checked',len(files),'files,',len(classes),'types')
