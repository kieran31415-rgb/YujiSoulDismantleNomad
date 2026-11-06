from pathlib import Path
p=Path("Shrine/src/src/Dismantle/Combat/ShrineDismantleSpell.cs")
s=p.read_text()
s=s.replace('private readonly LineRenderer[] lines=new LineRenderer[8];','private readonly LineRenderer[] lines=new LineRenderer[8];\n        private readonly LineRenderer[] outlines=new LineRenderer[8];')
s=s.replace('private Material lineMaterial;','private Material lineMaterial;\n        private Material outlineMaterial;')
s=s.replace('lineMaterial.color=new Color(0.015f,0.015f,0.015f,0.52f);','lineMaterial.color=new Color(0.015f,0.015f,0.015f,0.75f);\n            outlineMaterial=new Material(shader);\n            outlineMaterial.color=new Color(1f,1f,1f,0.80f);')
s=s.replace('line.startWidth=0.0035f;\n                line.endWidth=0.0035f;','line.startWidth=0.00525f;\n                line.endWidth=0.00525f;')
s=s.replace('lines[i]=line;','''lines[i]=line;
                GameObject rim=new GameObject("Thin white cut outline "+i);
                rim.transform.SetParent(transform,false);
                LineRenderer outline=rim.AddComponent<LineRenderer>();
                outline.sharedMaterial=outlineMaterial;
                outline.useWorldSpace=true;
                outline.startWidth=0.00625f;
                outline.endWidth=0.00625f;
                outline.numCornerVertices=2;
                outline.numCapVertices=1;
                outline.positionCount=0;
                outlines[i]=outline;''')
s=s.replace('for(int i=0;i<lines.Length;i++) if(lines[i]) lines[i].positionCount=0;','for(int i=0;i<lines.Length;i++) {\n                if(lines[i]) lines[i].positionCount=0;\n                if(outlines[i]) outlines[i].positionCount=0;\n            }')
s=s.replace('for(int i=0;i<lines.Length;i++) if(lines[i])lines[i].positionCount=0;','for(int i=0;i<lines.Length;i++) {\n                    if(lines[i])lines[i].positionCount=0;\n                    if(outlines[i])outlines[i].positionCount=0;\n                }')
s=s.replace('line.positionCount=count;\n                for(int k=0;k<count;k++) line.SetPosition(k,points[start+k]);','''line.positionCount=count;
                LineRenderer outline=outlines[segment-1];
                outline.positionCount=count;
                for(int k=0;k<count;k++) {
                    line.SetPosition(k,points[start+k]);
                    outline.SetPosition(k,points[start+k]);
                }''')
s=s.replace('if(lines[i])lines[i].positionCount=0;\n        }\n        private static Vector3 CameraPosition','''{
                    if(lines[i])lines[i].positionCount=0;
                    if(outlines[i])outlines[i].positionCount=0;
                }
        }
        private static Vector3 CameraPosition''')
s=s.replace('if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);','if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);\n            if (outlineMaterial) UnityEngine.Object.Destroy(outlineMaterial);')
assert '0.00525f' in s and 'outlines[segment-1]' in s
p.write_text(s)
print("v0.7.6: black 50% wider, 0.75 opacity; thin white outline")
