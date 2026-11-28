#!/usr/bin/env python3
"""List the methods/fields a method's IL touches: ilcalls.py <dll> <TypeName> <MethodName>"""
import sys,struct
sys.path.insert(0,'/home/claude/tools')
from netmeta import PE,u16,u32
pe=PE(sys.argv[1]);tn,mn=sys.argv[2],sys.argv[3]
td=pe.tables[2];md=pe.tables[6]
def tname(i):
    r=td[i];return pe.string(r[2])+'.'+pe.string(r[1]) if pe.string(r[2]) else pe.string(r[1])
def methods_of(ti):
    s=td[ti][5]-1;e=td[ti+1][5]-1 if ti+1<len(td) else len(md);return range(s,e)
def fields_of(ti):
    s=td[ti][4]-1;e=td[ti+1][4]-1 if ti+1<len(td) else len(pe.tables[4]);return range(s,e)
owner={};fowner={}
for ti in range(len(td)):
    for m in methods_of(ti):owner[m]=ti
    for f in fields_of(ti):fowner[f]=ti
def memberref(i):
    r=pe.tables[10][i];cls=r[0];tag=cls&7;idx=cls>>3
    n=pe.string(r[1])
    if tag==1:
        tr=pe.tables[1][idx-1];return pe.string(tr[2])+'.'+pe.string(tr[1])+'::'+n
    if tag==0:return tname(idx-1)+'::'+n
    return '?::'+n
def tok(t):
    tb=t>>24;i=(t&0xffffff)-1
    if tb==6:return tname(owner[i])+'::'+pe.string(md[i][3])
    if tb==4:return tname(fowner[i])+'::'+pe.string(pe.tables[4][i][1])
    if tb==10:return memberref(i)
    if tb==0x2b:return 'methodspec#'+str(i)
    return hex(t)
# opcode operand sizes (one-byte)
one={0x28:'call',0x6f:'callvirt',0x73:'newobj',0x7b:'ldfld',0x7d:'stfld',0x7e:'ldsfld',0x80:'stsfld',0x7c:'ldflda'}
for ti in range(len(td)):
    if pe.string(td[ti][1])!=tn:continue
    for m in methods_of(ti):
        if pe.string(md[m][3])!=mn:continue
        rva=md[m][0];o=pe.off(rva);b=pe.b
        if b[o]&3==2:size=b[o]>>2;code=o+1
        else:size=u32(b,o+4);code=o+(b[o+1]>>4)*4 if False else o+12
        if b[o]&3==3:hdr=(u16(b,o)>>12)*4;size=u32(b,o+4);code=o+hdr
        p=code;end=code+size
        print('---',tname(ti),mn,'size',size)
        while p<end:
            op=b[p]
            if op in one:print(' ',one[op],tok(u32(b,p+1)));p+=5;continue
            p+=1
