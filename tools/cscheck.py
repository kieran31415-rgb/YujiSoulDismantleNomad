#!/usr/bin/env python3
"""Rough C# structural checker: balanced (), [], {} outside strings/comments/chars,
unterminated strings, and statements obviously missing semicolons before a closing brace."""
import sys, re

def strip(src):
    out=[];i=0;n=len(src);line=1
    while i<n:
        c=src[i]
        if c=='\n':line+=1
        if src.startswith('//',i):
            j=src.find('\n',i)
            if j<0:j=n
            out.append(' '*(j-i));i=j;continue
        if src.startswith('/*',i):
            j=src.find('*/',i+2)
            if j<0:raise SyntaxError('unterminated block comment at line %d'%line)
            seg=src[i:j+2];out.append(''.join('\n' if ch=='\n' else ' ' for ch in seg));line+=seg.count('\n');i=j+2;continue
        if src.startswith('@"',i) or src.startswith('$@"',i) or src.startswith('@$"',i):
            k=i+src[i:i+3].index('"')+1
            j=k
            while True:
                if j>=n:raise SyntaxError('unterminated verbatim string at line %d'%line)
                if src[j]=='"':
                    if j+1<n and src[j+1]=='"':j+=2;continue
                    break
                j+=1
            seg=src[i:j+1];out.append('"'+''.join('\n' if ch=='\n' else ' ' for ch in seg[1:-1])+'"');line+=seg.count('\n');i=j+1;continue
        if c=='"' or (c=='$' and i+1<n and src[i+1]=='"'):
            k=i+1 if c=='"' else i+2
            j=k
            while True:
                if j>=n or src[j]=='\n':raise SyntaxError('unterminated string at line %d'%line)
                if src[j]=='\\':j+=2;continue
                if src[j]=='"':break
                j+=1
            out.append('"'+' '*(j-k)+'"' if c=='"' else ' "'+' '*(j-k)+'"');i=j+1;continue
        if c=="'":
            j=i+1
            if j<n and src[j]=='\\':j+=2
            else:j+=1
            while j<n and src[j]!="'" and j-i<10:j+=1
            if j>=n or src[j]!="'":raise SyntaxError('bad char literal at line %d'%line)
            out.append("'"+' '*(j-i-1)+"'");i=j+1;continue
        out.append(c);i+=1
    return ''.join(out)

def check(path):
    src=open(path,encoding='utf-8-sig').read()
    try:s=strip(src)
    except SyntaxError as e:return ['%s: %s'%(path,e)]
    errs=[];stack=[];line=1
    pairs={')':'(',']':'[','}':'{'}
    for ch in s:
        if ch=='\n':line+=1;continue
        if ch in '([{':stack.append((ch,line))
        elif ch in ')]}':
            if not stack:errs.append('%s:%d unexpected %s'%(path,line,ch));continue
            o,l=stack.pop()
            if o!=pairs[ch]:errs.append('%s:%d %s closes %s from line %d'%(path,line,ch,o,l))
    for o,l in stack:errs.append('%s:%d unclosed %s'%(path,l,o))
    # missing semicolon: an identifier/)/] immediately followed by newline(s) and then a closing brace or a new statement keyword
    lines=s.split('\n')
    for idx,l in enumerate(lines):
        t=l.rstrip()
        if not t:continue
        if re.search(r'(\w|\)|\])\s*$',t) and not re.search(r'^\s*(if|else|for|foreach|while|switch|case|default|try|catch|finally|do|using|namespace|class|struct|enum|interface|get|set|internal|public|private|protected|static|override|sealed|readonly|const|\[|#|return\b.*\?|=>)',t):
            # next non-empty line
            j=idx+1
            while j<len(lines) and not lines[j].strip():j+=1
            if j<len(lines):
                nx=lines[j].strip()
                if nx.startswith('}') and not t.rstrip().endswith(('{','}',';',',')) and not re.search(r'\b(get|set)\s*$',t):
                    # allow enum members / initializer lists
                    if not re.search(r'^\s*[A-Za-z_][A-Za-z_0-9]*\s*$',t):
                        errs.append('%s:%d possible missing ; before }: %s'%(path,idx+1,t.strip()[:80]))
    return errs

if __name__=='__main__':
    allerr=[]
    for p in sys.argv[1:]:allerr+=check(p)
    print('\n'.join(allerr) if allerr else 'OK (%d files)'%len(sys.argv[1:]))
