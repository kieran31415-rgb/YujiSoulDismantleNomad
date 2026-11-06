from pathlib import Path
p=Path("Shrine/src/src/Dismantle/Combat/ShrineDismantleSpell.cs")
s=p.read_text()
def change(a,b):
 global s
 assert s.count(a)==1,(a,s.count(a))
 s=s.replace(a,b)
change('private readonly LineRenderer[] lines=new LineRenderer[8];','private readonly LineRenderer[] lines=new LineRenderer[8];\n        private readonly LineRenderer[] outlines=new LineRenderer[8];')
change('private Material lineMaterial;','private Material lineMaterial;\n        private Material outlineMaterial;')
change('lineMaterial.color=new Color(0.015f,0.015f,0.015f,0.52f);','lineMaterial.color=new Color(0.015f,0.015f,0.015f,0.72f);\n            outlineMaterial=new Material(shader);\n            outlineMaterial.color=new Color(1f,1f,1f,0.88f);')
change('''                line.startWidth=0.0035f;
                line.endWidth=0.0035f;''','''                line.startWidth=0.00525f; // exactly 50% wider
                line.endWidth=0.00525f;''')
change('''                lines[i]=line;
            }
        }
        public void Hide()''','''                lines[i]=line;
                GameObject border=new GameObject("Fine white outline "+i);
                border.transform.SetParent(transform,false);
                LineRenderer edge=border.AddComponent<LineRenderer>();
                edge.sharedMaterial=outlineMaterial;
                edge.useWorldSpace=true;
                edge.startWidth=0.00645f;
                edge.endWidth=0.00645f;
                edge.numCornerVertices=2;
                edge.numCapVertices=1;
                edge.positionCount=0;
                // White line behind black line: subtle 0.6mm rim on each side.
                // Both follow identical projected sample points.
                edge.sortingOrder=line.sortingOrder-1;
                outlines[i]=edge;
            }
        }
        public void Hide()''')
change('for(int i=0;i<lines.Length;i++) if(lines[i]) lines[i].positionCount=0;','for(int i=0;i<lines.Length;i++) {\n                if(lines[i]) lines[i].positionCount=0;\n                if(outlines[i]) outlines[i].positionCount=0;\n            }')
change('for(int i=0;i<lines.Length;i++) if(lines[i])lines[i].positionCount=0;','for(int i=0;i<lines.Length;i++) {\n                    if(lines[i])lines[i].positionCount=0;\n                    if(outlines[i])outlines[i].positionCount=0;\n                }')
change('''                line.positionCount=count;
                for(int k=0;k<count;k++) line.SetPosition(k,points[start+k]);''','''                line.positionCount=count;
                LineRenderer edge=outlines[segment-1];
                edge.positionCount=count;
                for(int k=0;k<count;k++) {
                    line.SetPosition(k,points[start+k]);
                    edge.SetPosition(k,points[start+k]);
                }''')
change('''            for(int i=segment;i<lines.Length;i++)
                if(lines[i])lines[i].positionCount=0;''','''            for(int i=segment;i<lines.Length;i++) {
                if(lines[i])lines[i].positionCount=0;
                if(outlines[i])outlines[i].positionCount=0;
            }''')
change('if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);','if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);\n            if (outlineMaterial) UnityEngine.Object.Destroy(outlineMaterial);')
p.write_text(s)
print("v0.7.6 preview only: 50% wider black, 0.72 alpha, 0.6mm white rim each side")
