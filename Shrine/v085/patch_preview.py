"""SHRINE v0.8.5: presentation-only change to Strong Dismantle preview."""
from pathlib import Path
p=Path("Shrine/src/src/Dismantle/Combat/ShrineDismantleSpell.cs")
s=p.read_text()
def swap(before,after):
    global s
    assert s.count(before)==1,(before,s.count(before))
    s=s.replace(before,after)
swap("lineMaterial.color=new Color(0.015f,0.015f,0.015f,0.72f);",
     "lineMaterial.color=new Color(0.003f,0.003f,0.003f,0.95f);")
swap("""                line.positionCount=count;
                LineRenderer edge=outlines[segment-1];
                edge.positionCount=count;
                for(int k=0;k<count;k++) {
                    line.SetPosition(k,points[start+k]);
                    edge.SetPosition(k,points[start+k]);
                }""",
"""                // Extend each surface segment slightly past the collider
                // silhouette while keeping the actual impact unchanged.
                // This is only the preview; Strong's 1.5x cut reveal stays longer.
                LineRenderer edge=outlines[segment-1];
                line.positionCount=count+2;
                edge.positionCount=count+2;
                float extension=Mathf.Min(0.025f,
                    Vector3.Distance(points[start],points[start+count-1])*0.10f);
                Vector3 leading=points[start]+
                    (points[start]-points[start+1]).normalized*extension;
                Vector3 trailing=points[start+count-1]+
                    (points[start+count-1]-points[start+count-2]).normalized*extension;
                line.SetPosition(0,leading);
                edge.SetPosition(0,leading);
                for(int k=0;k<count;k++) {
                    line.SetPosition(k+1,points[start+k]);
                    edge.SetPosition(k+1,points[start+k]);
                }
                line.SetPosition(count+1,trailing);
                edge.SetPosition(count+1,trailing);""")
assert "info.visualLengthMultiplier=1.5f;" in Path("Shrine/src/src/Dismantle/Combat/ShrineDismantleProjectile.cs").read_text()
p.write_text(s)
print("v0.8.5 preview: darker black (95% opacity), 2.5cm maximum edge overshoot; actual slash unchanged")
