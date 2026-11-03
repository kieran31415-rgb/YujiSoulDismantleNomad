using System;
using Mono.Cecil;
using System.Linq;

var asm = AssemblyDefinition.ReadAssembly("references/ThunderRoad.dll");
string[] selected = { "CollisionInstance", "DamageStruct", "EffectData", "EffectInstance", "EffectReveal", "EffectModuleReveal", "RagdollPart", "Creature", "ColliderGroup", "CollisionHandler", "Damager", "Ragdoll", "RagdollHand", "RevealMaterialController", "Effect" };
foreach (var t in asm.MainModule.GetTypes().Where(t => selected.Contains(t.Name))) {
    Console.WriteLine("\n== "+t.FullName+" ==");
    foreach(var f in t.Fields.Where(x => x.IsPublic || x.IsAssembly).OrderBy(x => x.Name)) Console.WriteLine("F "+f.FieldType+" "+f.Name);
    foreach(var p in t.Properties.Where(x => x.GetMethod?.IsPublic==true || x.SetMethod?.IsPublic==true)) Console.WriteLine("P "+p.PropertyType+" "+p.Name);
    foreach(var m in t.Methods.Where(x => x.IsPublic || x.IsAssembly).OrderBy(x => x.Name)) {
      if (m.Name.Contains("Spawn") || m.Name.Contains("Reveal") || m.Name.Contains("Kill") || m.Name.Contains("Slice") || m.Name.Contains("Damage") || m.Name.Contains("Effect") || m.Name.Contains("Set") || m.Name.Contains("Collision") || m.Name.Contains("Hit") || m.Name.Contains("Penetrat"))
         Console.WriteLine("M "+m.ReturnType+" "+m.Name+"("+string.Join(", ",m.Parameters.Select(p=>p.ParameterType+" "+p.Name))+")");
    }
}

foreach(var tname in new []{"ThunderRoad.EffectModule", "ThunderRoad.EffectModuleReveal","ThunderRoad.EffectInstance","ThunderRoad.EffectReveal","ThunderRoad.CollisionInstance"}) {
var t=asm.MainModule.GetType(tname); if(t==null)continue;
foreach(var m in t.Methods.Where(x=>(x.Name=="AddEffect" || x.Name=="Play" || x.Name=="TryPlayEffects" || x.Name=="Setup" || x.Name=="Spawn" || x.Name=="Configure")&&x.HasBody)) {
Console.WriteLine("IL_BEGIN "+tname+"."+m.Name+" "+string.Join(", ",m.Parameters.Select(p=>p.ParameterType+" "+p.Name)));
foreach(var instr in m.Body.Instructions) Console.WriteLine("IL "+instr);
Console.WriteLine("IL_END "+tname+"."+m.Name);
}
}
