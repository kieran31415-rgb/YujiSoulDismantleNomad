using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;
namespace ShrineNomad {
 internal sealed class ShrineClosedSpace {
  private GameObject exterior;
  private GameObject sky,water;private Material skyMat,waterMat;private Texture2D skyTex,waterTex;private Mesh waterMesh;
  private readonly Dictionary<Camera,float> farPlanes=new Dictionary<Camera,float>();
  private readonly Dictionary<Camera,CameraClearFlags> clearModes=new Dictionary<Camera,CameraClearFlags>();
  private readonly Dictionary<Camera,Color> backgrounds=new Dictionary<Camera,Color>();
  private const float InteriorRadius=30f;
  private GameObject root;private Material material,barrierMaterial;private Texture2D texture;
  private Mesh sphereMesh;
  private readonly Dictionary<Creature,Vector3> positions=new Dictionary<Creature,Vector3>();
  private readonly Dictionary<Creature,Quaternion> rotations=new Dictionary<Creature,Quaternion>();
  private object navInstance;private UnityEngine.Object navData;
  private Vector3 origin,destination;private Creature owner;private Level scene;
  internal bool Begin(Creature player,ref Vector3 centre) {
   scene=Level.current;origin=centre;destination=centre+Vector3.up*2048f;owner=player;
   try {
    // Build a native navigation surface before moving any actor.
    Type nav=Type.GetType("UnityEngine.AI.NavMesh, UnityEngine.AIModule",true);
    Type builder=Type.GetType("UnityEngine.AI.NavMeshBuilder, UnityEngine.AIModule",true);
    Type sourceType=Type.GetType("UnityEngine.AI.NavMeshBuildSource, UnityEngine.AIModule",true);
    object settings=nav.GetMethod("GetSettingsByIndex").Invoke(null,new object[]{0});
    object source=Activator.CreateInstance(sourceType);
    sourceType.GetProperty("shape").SetValue(source,Enum.Parse(sourceType.GetProperty("shape").PropertyType,"Box"),null);
    sourceType.GetProperty("size").SetValue(source,new Vector3(60f,.2f,60f),null);
    sourceType.GetProperty("transform").SetValue(source,Matrix4x4.TRS(destination-Vector3.up*.1f,Quaternion.identity,Vector3.one),null);
    IList sources=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(sourceType));sources.Add(source);
    navData=(UnityEngine.Object)builder.GetMethod("BuildNavMeshData").Invoke(null,new object[]{settings,sources,new Bounds(destination,new Vector3(64f,8f,64f)),Vector3.zero,Quaternion.identity});
    if(!navData)throw new InvalidOperationException("Native chamber navigation build failed");
    foreach(MethodInfo method in nav.GetMethods())if(method.Name=="AddNavMeshData" && method.GetParameters().Length==1){navInstance=method.Invoke(null,new object[]{navData});break;}
    if(navInstance==null)throw new InvalidOperationException("Native navigation registration unavailable");
    root=new GameObject("SHRINE isolated closed domain");
    if(scene)root.transform.SetParent(scene.transform,true);
    texture=new Texture2D(128,128,TextureFormat.RGBA32,false);
    Color[] pixels=new Color[128*128];
    for(int y=0;y<128;y++)for(int x=0;x<128;x++){float ripple=.5f+.5f*Mathf.Sin(x*.29f+Mathf.Sin(y*.18f)*2f);pixels[y*128+x]=new Color(.007f+ripple*.012f,.012f+ripple*.014f,.019f+ripple*.018f,1f);}
    texture.SetPixels(pixels);texture.Apply();texture.wrapMode=TextureWrapMode.Repeat;
    material=ShrineDomainShared.MakeMaterial("SHRINE dark water floor",2000,texture,true);
    if(!material)throw new InvalidOperationException("Closed domain material unavailable");
    MakeMatte(material,false);
    barrierMaterial=ShrineDomainShared.MakeMaterial("SHRINE black spherical interior",2000,null,true);
    if(!barrierMaterial)throw new InvalidOperationException("Opaque barrier material unavailable");
    MakeMatte(barrierMaterial,true);
    exterior=GameObject.CreatePrimitive(PrimitiveType.Sphere);
    exterior.name="SHRINE closed barrier exterior 4m radius";
    exterior.transform.position=origin+Vector3.up*2f;exterior.transform.localScale=Vector3.one*8f;
    exterior.GetComponent<Renderer>().sharedMaterial=barrierMaterial;
    foreach(Camera camera in UnityEngine.Object.FindObjectsOfType<Camera>())
    {
     if(camera.cameraType!=CameraType.Game)continue;
     farPlanes[camera]=camera.farClipPlane;clearModes[camera]=camera.clearFlags;backgrounds[camera]=camera.backgroundColor;
     camera.farClipPlane=350f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
    }
    var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Solid dark water floor";floor.transform.SetParent(root.transform);floor.transform.position=destination-Vector3.up*.1f;floor.transform.localScale=new Vector3(60f,.2f,60f);floor.GetComponent<Renderer>().sharedMaterial=material;floor.GetComponent<Renderer>().enabled=false;
    // An inward-facing static sphere provides actual curved containment.
    // The flat solid water floor crosses its equator.
    GameObject shell=GameObject.CreatePrimitive(PrimitiveType.Sphere);
    shell.name="SHRINE lightless spherical interior";shell.transform.SetParent(root.transform);
    shell.transform.position=destination;shell.transform.localScale=Vector3.one*(InteriorRadius*2f);
    Collider primitiveCollider=shell.GetComponent<Collider>();
    if(primitiveCollider){primitiveCollider.enabled=false;UnityEngine.Object.Destroy(primitiveCollider);}
    MeshFilter filter=shell.GetComponent<MeshFilter>();
    sphereMesh=UnityEngine.Object.Instantiate(filter.sharedMesh);
    sphereMesh.name="SHRINE inward sphere";
    int[] triangles=sphereMesh.triangles;
    for(int i=0;i<triangles.Length;i+=3){int t=triangles[i];triangles[i]=triangles[i+2];triangles[i+2]=t;}
    sphereMesh.triangles=triangles;sphereMesh.RecalculateNormals();
    filter.sharedMesh=sphereMesh;
    var boundary=shell.AddComponent<MeshCollider>();boundary.sharedMesh=sphereMesh;boundary.convex=false;
    shell.GetComponent<Renderer>().sharedMaterial=barrierMaterial;shell.GetComponent<Renderer>().enabled=false;
    foreach(Renderer renderer in root.GetComponentsInChildren<Renderer>())
    {
     renderer.reflectionProbeUsage=UnityEngine.Rendering.ReflectionProbeUsage.Off;
     renderer.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;
     renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
    }
    BuildEndlessInterior();
    foreach(Creature c in new List<Creature>(Creature.allActive))if(c && !c.isPlayer && (c.transform.position-origin).sqrMagnitude<=100f)Capture(c);
    Capture(player);
    ShrineBoundsGuard.Suspend();   // R68: the level's out-of-bounds fader must not drag you back to the map
    foreach(var pair in positions){Creature c=pair.Key;Vector3 offset=pair.Value-origin;offset.x*=3f;offset.z*=3f;Vector3 horizontal=new Vector3(offset.x,0f,offset.z);if(horizontal.magnitude>InteriorRadius-1.5f){horizontal=horizontal.normalized*(InteriorRadius-1.5f);offset.x=horizontal.x;offset.z=horizontal.z;}Vector3 at=destination+offset;at.y=Mathf.Max(at.y,destination.y+.05f);if(c==player)Player.local.Teleport(at,rotations[c],false,false);else c.Teleport(at,rotations[c]);}
    centre=destination;return true;
   } catch(Exception e){Debug.LogError("[SHRINE] Closed domain cancelled safely: "+e.GetBaseException().Message);End();return false;}
  }
  // No luminous ring, walls or roof sweep: a seamless dark spherical enclosure.
  /// <summary>The chamber grows from nothing to its full size once the barrier has formed (k 0..1).</summary>
  internal void SetExpand(float k){
   float e=Mathf.Lerp(.02f,1f,ShrineDomainShared.EaseOutCubic(Mathf.Clamp01(k)));
   if(sky)sky.transform.localScale=Vector3.one*480f*e;
   if(water)water.transform.localScale=Vector3.one*e;
  }
  internal void Tick(float t) {
   if(sky)sky.transform.rotation=Quaternion.Euler(0f,t*1.2f,0f);
   // Slow drifting ripples on the black water.
   if(waterMat){waterMat.mainTextureOffset=new Vector2(t*.012f,t*.007f);}
  }
  private static void MakeMatte(Material m,bool black)
  {
   foreach(string key in new[]{"_Metallic","_Smoothness","_Glossiness","_GlossMapScale","_SpecularHighlights","_EnvironmentReflections","_ReceiveShadows","_FogEnabled"})
    if(m.HasProperty(key))m.SetFloat(key,0f);
   foreach(string key in new[]{"_SpecColor","_EmissionColor"})if(m.HasProperty(key))m.SetColor(key,Color.black);
   foreach(string keyword in new[]{"_EMISSION","_METALLICGLOSSMAP","_SPECGLOSSMAP","FOG_LINEAR","FOG_EXP","FOG_EXP2"})m.DisableKeyword(keyword);
   m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
   if(black)ShrineDomainShared.SetTint(m,Color.black);
  }
  private static float Ridge(float x,float y){return 1f-Mathf.Abs(2f*Mathf.PerlinNoise(x,y)-1f);}
  private static void Flat(Renderer r){r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;}
  /// <summary>Endless interior after the references: a huge sky dome (black, red veins, red haze, pale teal mist
  /// at the horizon; its lower half mirrors the upper so it reads as the sky's reflection) and a huge translucent
  /// water disc that fades into the horizon, with the shrine's mirrored copy showing through it.</summary>
  private void BuildEndlessInterior(){
   try{
    const int W=512,H=256;
    skyTex=new Texture2D(W,H,TextureFormat.RGBA32,true);
    skyTex.wrapModeU=TextureWrapMode.Repeat;skyTex.wrapModeV=TextureWrapMode.Clamp;skyTex.filterMode=FilterMode.Bilinear;
    Color[] px=new Color[W*H];
    for(int k=0;k<H/2;k++){
     float e=(k+.5f)/(H/2f);
     float haze=Mathf.Pow(1f-e,2.6f);
     float band=.35f+.65f*ShrineDomainShared.Smooth(e*3.5f);
     float mist=Mathf.Clamp01(Mathf.Exp(-e*20f)*.85f);
     for(int x=0;x<W;x++){
      float th=x/(float)W*Mathf.PI*2f,cx=Mathf.Cos(th),sy=Mathf.Sin(th);
      float lo=Mathf.PerlinNoise(cx*1.3f+7f,sy*1.3f+7f+e*2f);
      float r1=Ridge(cx*1.1f+3f,sy*1.1f+3f+e*3.2f),r2=Ridge(cx*2.4f+11f,sy*2.4f+11f+e*6f);
      float vein=Mathf.Pow(r1,16f)+.6f*Mathf.Pow(r2,18f);
      float red=haze*(.30f+.45f*lo)+.12f*Mathf.Pow(r1,4f)*band+vein*band;
      float g=vein*band*.12f+haze*.015f;
      float cr=Mathf.Lerp(.02f+red*.95f,.13f,mist),cg=Mathf.Lerp(g,.22f,mist),cb=Mathf.Lerp(.01f+red*.08f,.26f,mist);
      Color c=new Color(Mathf.Clamp01(cr),Mathf.Clamp01(cg),Mathf.Clamp01(cb),1f);
      px[(H/2+k)*W+x]=c;px[(H/2-1-k)*W+x]=new Color(0f,0f,0f,1f);
     }
    }
    skyTex.SetPixels(px);skyTex.Apply(true);
    skyMat=ShrineDomainShared.MakeMaterial("SHRINE closed sky",1000,skyTex);
    if(skyMat){
     sky=new GameObject("SHRINE closed sky");sky.transform.SetParent(root.transform);sky.transform.position=destination;sky.transform.localScale=Vector3.one*480f;
     sky.AddComponent<MeshFilter>().sharedMesh=ShrineDomainShared.Sphere;MeshRenderer sr=sky.AddComponent<MeshRenderer>();sr.sharedMaterial=skyMat;Flat(sr);}
    // Still, black water: a dark base with fine, sharp ripple highlights (tileable, scrolled in Tick),
    // nearly opaque so nothing of the sky shows through - only a dim reflection of the shrine.
    const int WT=256;
    waterTex=new Texture2D(WT,WT,TextureFormat.RGBA32,true);waterTex.wrapMode=TextureWrapMode.Repeat;waterTex.filterMode=FilterMode.Trilinear;
    Color[] wp=new Color[WT*WT];
    for(int y=0;y<WT;y++)for(int x=0;x<WT;x++){
     float a=x/(float)WT*Mathf.PI*2f,b=y/(float)WT*Mathf.PI*2f;
     float w1=Mathf.Sin(a*4f+Mathf.Sin(b*3f)*1.7f),w2=Mathf.Sin(b*7f+Mathf.Sin(a*5f)*1.3f),w3=Mathf.Sin((a+b)*9f+Mathf.Sin(a*2f-b)*2f);
     float ridge=Mathf.Pow(1f-Mathf.Abs(w1*.5f+w2*.35f+w3*.15f),9f);    // thin bright ripple lines
     float v=.35f+.65f*ridge;
     wp[y*WT+x]=new Color(v,v*1.05f,v*1.1f,1f);}
    waterTex.SetPixels(wp);waterTex.Apply(true);
    float[] rr={0f,12f,40f,120f,240f};
    Color[] rc={new Color(.05f,.09f,.11f,.86f),new Color(.045f,.08f,.10f,.9f),new Color(.035f,.06f,.08f,.95f),new Color(.02f,.035f,.045f,1f),new Color(.01f,.015f,.02f,1f)};
    const int seg=40;
    List<Vector3> vs=new List<Vector3>();List<Vector2> uv=new List<Vector2>();List<Color> cs=new List<Color>();List<int> tr=new List<int>();
    vs.Add(Vector3.zero);uv.Add(Vector2.zero);cs.Add(rc[0]);
    for(int i=1;i<rr.Length;i++)for(int s2=0;s2<seg;s2++){
     float a=s2/(float)seg*Mathf.PI*2f;Vector3 p=new Vector3(Mathf.Sin(a)*rr[i],0f,Mathf.Cos(a)*rr[i]);
     vs.Add(p);uv.Add(new Vector2(p.x,p.z)/6f);cs.Add(rc[i]);}
    for(int s2=0;s2<seg;s2++){tr.Add(0);tr.Add(1+s2);tr.Add(1+(s2+1)%seg);}
    for(int i=1;i<rr.Length-1;i++){
     int a0=1+(i-1)*seg,a1=1+i*seg;
     for(int s2=0;s2<seg;s2++){int n2=(s2+1)%seg;
      tr.Add(a0+s2);tr.Add(a1+s2);tr.Add(a1+n2);
      tr.Add(a0+s2);tr.Add(a1+n2);tr.Add(a0+n2);}}
    waterMesh=new Mesh{name="SHRINE closed water"};
    waterMesh.SetVertices(vs);waterMesh.SetUVs(0,uv);waterMesh.SetColors(cs);waterMesh.SetTriangles(tr,0);
    waterMesh.bounds=new Bounds(Vector3.zero,new Vector3(500f,4f,500f));
    waterMat=ShrineDomainShared.MakeMaterial("SHRINE closed water",2980,waterTex);
    if(waterMat){
     water=new GameObject("SHRINE closed water");water.transform.SetParent(root.transform);water.transform.position=destination-Vector3.up*.02f;
     water.AddComponent<MeshFilter>().sharedMesh=waterMesh;MeshRenderer wr=water.AddComponent<MeshRenderer>();wr.sharedMaterial=waterMat;Flat(wr);}
   }catch(Exception e){Debug.LogWarning("[SHRINE] Endless interior skipped: "+e.Message);}
  }
  private void Capture(Creature c){positions[c]=c.transform.position;rotations[c]=c.transform.rotation;}
  internal void End(){
   if(root && scene==Level.current)foreach(Item item in UnityEngine.Object.FindObjectsOfType<Item>())
    if(item && !item.mainHandler && (item.transform.position-destination).sqrMagnitude<InteriorRadius*InteriorRadius+100f)
     try{item.Teleport(origin+Vector3.up, item.transform.rotation);}catch(Exception){}
   foreach(var pair in positions){Creature c=pair.Key;if(!c || scene!=Level.current)continue;try{if(c==owner && Player.local && Player.local.creature==c)Player.local.Teleport(pair.Value,rotations[c],false,false);else if(!c.isPlayer)c.Teleport(pair.Value,rotations[c]);}catch(Exception e){Debug.LogWarning("[SHRINE] Closed domain return: "+e.Message);}}
   positions.Clear();rotations.Clear();
   ShrineBoundsGuard.Restore();
   foreach(var pair in farPlanes)if(pair.Key){pair.Key.farClipPlane=pair.Value;pair.Key.clearFlags=clearModes[pair.Key];pair.Key.backgroundColor=backgrounds[pair.Key];}
   farPlanes.Clear();clearModes.Clear();backgrounds.Clear();
   if(exterior)UnityEngine.Object.Destroy(exterior);exterior=null;
   if(root)UnityEngine.Object.Destroy(root);root=null;
   if(navInstance!=null){try{navInstance.GetType().GetMethod("Remove").Invoke(navInstance,null);}catch(Exception){}navInstance=null;}
   if(navData)UnityEngine.Object.Destroy(navData);navData=null;
   if(material)ShrineDomainShared.ReleaseMaterial(material);material=null;
   if(barrierMaterial)ShrineDomainShared.ReleaseMaterial(barrierMaterial);barrierMaterial=null;
   if(sphereMesh)UnityEngine.Object.Destroy(sphereMesh);sphereMesh=null;
   if(skyMat)ShrineDomainShared.ReleaseMaterial(skyMat);skyMat=null;
   if(waterMat)ShrineDomainShared.ReleaseMaterial(waterMat);waterMat=null;
   if(skyTex)UnityEngine.Object.Destroy(skyTex);skyTex=null;
   if(waterTex)UnityEngine.Object.Destroy(waterTex);waterTex=null;
   if(waterMesh)UnityEngine.Object.Destroy(waterMesh);waterMesh=null;
   sky=null;water=null;
   if(texture)UnityEngine.Object.Destroy(texture);texture=null;
  }
 }
}
