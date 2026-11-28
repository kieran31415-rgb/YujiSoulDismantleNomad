using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;
namespace ShrineNomad {
 internal static class ShrineDomainPieces {
  private static float nextScan, graceUntil;
  private static Vector3 lastCentre;private static float lastRadius;private static Level scanLevel;
  internal static void ContinuePending(){if(Level.current==scanLevel && Time.unscaledTime<graceUntil)Scan(lastCentre,lastRadius,false);}
  internal static void Clear(){graceUntil=0f;scanLevel=null;}
  private static bool pieceLookupDone;private static FieldInfo pieceList;
  private static readonly List<Item> itemScratch=new List<Item>(256);
  /// <summary>True for a loose world object nobody has in hand, telekinesis, a holster or on the body.</summary>
  internal static bool Dustable(Item item){return Dustable(item,false);}
  /// <summary>blast=true (Domain Furnace): everything except what belongs to the player goes, including
  /// weapons enemies hold or carry.</summary>
  internal static bool Dustable(Item item,bool blast) {
   if(!item || !item.gameObject.activeInHierarchy || item.data==null)return false;
   ItemData.Type t=item.data.type;
   if(t==ItemData.Type.Spell || t==ItemData.Type.Body)return false;
   if(blast) {
    if(PlayerOwns(item))return false;
    if(item.name.StartsWith("SHRINE"))return false;
    return true;
   }
   if(Held(item))return false;
   if(t==ItemData.Type.Wardrobe)return false;
   if(item.GetComponentInParent<Creature>())return false;            // equipment parented to a body
   if(item.name.StartsWith("SHRINE"))return false;
   return true;
  }
  private static bool PlayerOwns(Item item) {
   Creature me=Player.local?Player.local.creature:null;
   if(!me)return false;
   if(item.GetComponentInParent<Creature>()==me)return true;
   foreach(RagdollHand h in item.handlers)if(h && h.creature==me)return true;
   if(item.isTelekinesisGrabbed || item.tkHandlers.Count>0)return true;
   if(item.holder!=null && item.holder.GetComponentInParent<Creature>()==me)return true;
   return false;
  }
  internal static bool Held(Item item) {
   return item.handlers.Count>0 || item.tkHandlers.Count>0 || item.isTelekinesisGrabbed || item.holder!=null;
  }

  internal static void Scan(Vector3 centre,float radius,bool renew=true,bool blast=false) {
   if(renew){lastCentre=centre;lastRadius=radius;scanLevel=Level.current;graceUntil=Time.unscaledTime+2f;}
   if(Time.unscaledTime<nextScan)return;nextScan=Time.unscaledTime+.5f;
   float r2=radius*radius;
   // Zandatsu owns its pieces and resource disposal. Use its real registry and Kill API.
   if(!pieceLookupDone){pieceLookupDone=true;Type type=Type.GetType("Zandatsu.SlicedPiece, Zandatsu");
    pieceList=type==null?null:type.GetField("all",BindingFlags.Public|BindingFlags.Static);}
   FieldInfo list=pieceList;
   var pieces=list==null?null:list.GetValue(null) as IEnumerable;
   if(pieces!=null)foreach(object value in pieces) {
    var piece=value as Component;
    if(!piece || (!blast && piece.GetComponentInParent<Creature>()) || (piece.transform.position-centre).sqrMagnitude>r2)continue;
    if(!piece.GetComponent<ShrinePieceDust>())piece.gameObject.AddComponent<ShrinePieceDust>().Bind(piece,null);
   }
   // Every loose object in the domain (weapons, furniture, props, barrels...) that nobody
   // holds is ground to dust as well. Held, telekinesis-held, holstered or worn items stay.
   itemScratch.Clear();
   try{itemScratch.AddRange(Item.allActive);}catch(Exception){}
   foreach(Item item in itemScratch) {
    if(!Dustable(item,blast) || (item.transform.position-centre).sqrMagnitude>r2)continue;
    if(!item.GetComponent<ShrinePieceDust>())item.gameObject.AddComponent<ShrinePieceDust>().Bind(item,null);
   }
   foreach(Creature c in Creature.allActive) {
    if(!c||c.isPlayer||!c.ragdoll)continue;
    foreach(RagdollPart part in c.ragdoll.parts) {
     if(!part || !part.isSliced || !part.slicedMeshRoot || (part.transform.position-centre).sqrMagnitude>r2)continue;
     // Never destroy a living owner's Creature or RagdollPart object.
     if(!part.slicedMeshRoot.GetComponent<ShrinePieceDust>())part.slicedMeshRoot.gameObject.AddComponent<ShrinePieceDust>().Bind(null,part);
    }
   }
  }
 }
 internal sealed class ShrinePieceDust:MonoBehaviour {
  private Component piece;private RagdollPart part;private Renderer[] renderers;
  private Collider[] colliders;private bool[] colliderEnabled,rendererEnabled;
  private Rigidbody[] bodies;private bool[] wasKinematic;
  private float born,fade=-1f;private bool finished;private Mesh dust;private Material material;
  private Vector3 origin;private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
  // Fading loose objects at once (each draws a few dust motes for a second): Quest budget.
  private static int fadingItems;private const int MaxFadingItems=24;private bool countedFade;
  private float startDelay;
  internal void Bind(Component value,RagdollPart limb) {
   piece=value;part=limb;born=Time.unscaledTime;
   // Objects crumble one after another, not all on the same frame.
   startDelay=value is Item?UnityEngine.Random.Range(0f,2.2f):0f;
   renderers=GetComponentsInChildren<Renderer>(true);
   colliders=part?part.GetComponentsInChildren<Collider>(true):GetComponentsInChildren<Collider>(true);
   var unique=new HashSet<Rigidbody>();
   foreach(var c in colliders)if(c && c.attachedRigidbody)unique.Add(c.attachedRigidbody);
   bodies=new Rigidbody[unique.Count];unique.CopyTo(bodies);wasKinematic=new bool[bodies.Length];
   for(int i=0;i<bodies.Length;i++)wasKinematic[i]=bodies[i].isKinematic;
   colliderEnabled=new bool[colliders.Length];rendererEnabled=new bool[renderers.Length];
   for(int i=0;i<colliders.Length;i++)colliderEnabled[i]=colliders[i].enabled;
   for(int i=0;i<renderers.Length;i++)rendererEnabled[i]=renderers[i].enabled;
  }
  private void Update() {
   if(renderers==null)return;
   if(part && !part.isSliced){Restore();Destroy(this);return;}
   if(finished)return;
   Item item=piece as Item;
   // Picked up (or holstered) before it crumbled away: it is spared.
   if(item && ShrineDomainPieces.Held(item)){Restore();ReleaseFade();Destroy(this);return;}
   float now=Time.unscaledTime;
   if(fade<0f) {
    bool settled=true;
    foreach(Collider c in colliders)if(c && c.attachedRigidbody && c.attachedRigidbody.velocity.sqrMagnitude>.04f)settled=false;
    if(now-born<.5f+startDelay || (!settled && now-born<8f))return;
    if(item) {
     if(fadingItems>=MaxFadingItems)return;
     fadingItems++;countedFade=true;
     foreach(Collider c in colliders)if(c)c.enabled=false;
    }
    fade=now;origin=transform.position;
    var temporary=GameObject.CreatePrimitive(PrimitiveType.Cube);dust=temporary.GetComponent<MeshFilter>().sharedMesh;Destroy(temporary);
    material=ShrineDomainShared.MakeMaterial("SHRINE detached piece dust",3130);
   }
   float age=now-fade;
   for(int i=0;i<renderers.Length;i++)if(renderers[i] && age>.1f+.45f*(i+1)/Mathf.Max(1,renderers.Length))renderers[i].enabled=false;
   if(material)for(int i=0;i<16;i++) {
    float angle=i*2.39996f;Vector3 offset=new Vector3(Mathf.Cos(angle),.4f+i*.03f,Mathf.Sin(angle))*age*.24f;
    block.SetColor("_Color",new Color(.3f,.28f,.26f,Mathf.Clamp01(1f-age)));
    Graphics.DrawMesh(dust,Matrix4x4.TRS(origin+offset,Quaternion.identity,Vector3.one*.015f*Mathf.Clamp01(1f-age)),material,0,null,0,block);
   }
   if(age<1f)return;
   finished=true;
   ReleaseFade();
   if(item) {
    // Items are pooled: hand it back exactly as it was (renderers, colliders, physics),
    // remove this component, then despawn in the same frame so nothing flashes.
    Restore();
    if(material){ShrineDomainShared.ReleaseMaterial(material);material=null;}
    Destroy(this);
    try{item.Despawn();}
    catch(Exception e){Debug.LogWarning("[SHRINE Domain] Item dust despawn: "+e.Message);gameObject.SetActive(false);}
   }
   else if(piece) {var kill=piece.GetType().GetMethod("Kill",Type.EmptyTypes);if(kill!=null)kill.Invoke(piece,null);}
   else {
    foreach(Collider c in colliders)if(c)c.enabled=false;
    foreach(var body in bodies)if(body){body.velocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;}
   }
   if(material){ShrineDomainShared.ReleaseMaterial(material);material=null;}
  }
  private void Restore(){if(renderers==null)return;for(int i=0;i<bodies.Length;i++)if(bodies[i])bodies[i].isKinematic=wasKinematic[i];for(int i=0;i<renderers.Length;i++)if(renderers[i])renderers[i].enabled=rendererEnabled[i];for(int i=0;i<colliders.Length;i++)if(colliders[i])colliders[i].enabled=colliderEnabled[i];}
  private void ReleaseFade(){if(countedFade){countedFade=false;fadingItems=Mathf.Max(0,fadingItems-1);}}
  private void OnDisable(){ReleaseFade();if(part || (piece is Item))Restore();if(material){ShrineDomainShared.ReleaseMaterial(material);material=null;}}
 }
}
