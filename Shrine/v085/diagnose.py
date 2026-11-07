from pathlib import Path
p=Path("Shrine/src/src/Cleave/Combat/CleaveSpell.cs")
lines=p.read_text().splitlines()
print("=== CLEAVE SOURCE, numbered ===")
for n,line in enumerate(lines,1):
    if ("UpdateCaster" in line or "minorAdhered" in line or "validWeak" in line or "TryGetCutSurface" in line or "GrabContact(" in line or "TryCleave(" in line or "strongGesture" in line or "minorEnabled" in line or "hasContact" in line or "GetComponentInParent" in line or "OnCollision" in line):
        a=max(1,n-12); b=min(len(lines),n+14)
        print("\n=== LINES",a,b,"MATCH",n,"===")
        for k in range(a,b+1): print(f"{k:04d}: {lines[k-1]}")
print("\n=== CLASS TOTAL LINES:",len(lines),"===")
