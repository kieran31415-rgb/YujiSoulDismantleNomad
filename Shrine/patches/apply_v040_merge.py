#!/usr/bin/env python3
"""SHRINE v0.4.0 source merge: compile original Cleave classes INSIDE ShrineNomad.dll.
Run after v0.3.7/v0.3.8/v0.3.9 source patches.
No compiled CleaveNomad.dll is permitted in the resulting package.
"""
from pathlib import Path
import re, sys

shrine=Path(sys.argv[1]) if len(sys.argv)>1 else Path("Shrine/src")
cleave=Path(sys.argv[2]) if len(sys.argv)>2 else Path("Cleave/src")
runtime=shrine/"ShrineRuntime.cs"
source=runtime.read_text(encoding="utf-8")

def once(old,new,label):
    global source
    if source.count(old)!=1: raise RuntimeError(label+" patch anchor mismatch")
    source=source.replace(old,new,1)

# Remove the old WheelMenuSpell GameObject-hiding workaround.
once("private readonly ShrineCleaveWheelGate cleaveWheel = new ShrineCleaveWheelGate();",
     """// Exactly one authority owns all three SHRINE spell grants.
        private Creature spellOwner;
        private bool incarnationGranted;
        private bool combatGranted;
        private bool incarnationLockCleaned;
        private bool combatLockCleaned;""","registration fields")
for dead in ("        private Creature cleaveSkillOwner;\n",
             "        private bool cleaveGranted;\n",
             "        private bool cleavePurgedOnLock;\n"):
    if source.count(dead)!=1: raise RuntimeError("obsolete Cleave state "+dead)
    source=source.replace(dead,"",1)
once("UpdateCleaveOwnership();","UpdateShrineSpellOwnership();","update invocation")
once("            cleaveWheel.Tick(CanWeak);\n","","orb-hiding update")
source,n=re.subn(
    r"\n        private void LateUpdate\(\)\s*\{\s*if \(initialised && current==this\)\s*cleaveWheel\.SuppressKnifeIconWhenLocked\(!CanWeak\);\s*\}\n",
    "\n",source)
if n!=1: raise RuntimeError("obsolete cosmetic gate not found")

start=source.index("        private void UpdateCleaveOwnership()")
end=source.index("        private void RefreshFingerModels()",start)
source=source[:start]+"""        // All of these skills are non-default. No ghost wheel slots are
        // created until the player's progression explicitly unlocks them.
        // Before finger: none; after the 8s awakening: The Fallen only;
        // during Incarnation: The Fallen + Cleave + Dismantle.
        private void UpdateShrineSpellOwnership()
        {
            Creature player=Player.local==null ? null : Player.local.creature;
            if (player!=spellOwner)
            {
                if (spellOwner)
                {
                    // Remove SHRINE-owned abilities from the previous creature.
                    Revoke(spellOwner,"ShrineIncarnation");
                    Revoke(spellOwner,"CleaveNomad");
                    Revoke(spellOwner,"ShrineDismantle");
                }
                spellOwner=player;
                incarnationGranted=false;
                combatGranted=false;
                incarnationLockCleaned=false;
                combatLockCleaned=false;
            }
            if (!player) return;
            bool canIncarnate=state.Fingers>0 && !state.Awakening;
            bool canCombat=canIncarnate && state.Active;
            if (!canIncarnate)
            {
                if (!incarnationLockCleaned || incarnationGranted)
                {
                    Revoke(player,"ShrineIncarnation");
                    incarnationGranted=false;
                    incarnationLockCleaned=true;
                }
            }
            else if (!incarnationGranted)
            {
                incarnationLockCleaned=false;
                incarnationGranted=Grant(player,"ShrineIncarnation");
            }

            if (!canCombat)
            {
                if (!combatLockCleaned || combatGranted)
                {
                    Revoke(player,"CleaveNomad");
                    Revoke(player,"ShrineDismantle");
                    combatGranted=false;
                    combatLockCleaned=true;
                }
            }
            else if (!combatGranted)
            {
                combatLockCleaned=false;
                bool cleave=Grant(player,"CleaveNomad");
                bool dismantle=Grant(player,"ShrineDismantle");
                combatGranted=cleave && dismantle;
            }
        }
        private static bool Grant(Creature player,string id)
        {
            try { return player.TryAddSkill(id); }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Grant "+id+": "+e.Message);
                return false;
            }
        }
        private static void Revoke(Creature player,string id)
        {
            if(!player)return;
            try { player.TryRemoveSkill(id); }
            catch(Exception e) { Debug.LogWarning("[SHRINE] Revoke "+id+": "+e.Message); }
        }

"""+source[end:]

old="""                if (cleaveSkillOwner && cleaveGranted)
                {
                    try { cleaveSkillOwner.TryRemoveSkill("CleaveNomad"); }
                    catch (Exception) { }
                }
                cleaveSkillOwner = null;
                cleaveGranted = false;
                cleaveWheel.Restore();"""
new="""                if (spellOwner)
                {
                    Revoke(spellOwner,"ShrineIncarnation");
                    Revoke(spellOwner,"CleaveNomad");
                    Revoke(spellOwner,"ShrineDismantle");
                }
                spellOwner=null;"""
once(old,new,"unload cleanup")
if "cleaveWheel" in source or "cleaveSkillOwner" in source:
    raise RuntimeError("Old split-mod gate still present")
runtime.write_text(source,encoding="utf-8")
(shrine/"ShrineCleaveWheelGate.cs").unlink(missing_ok=True)

# Make all original Cleave C# files compile into the SHRINE assembly, retaining
# the tested CleaveNomad namespace and cutting algorithms.
project=shrine/"Shrine.csproj"
p=project.read_text(encoding="utf-8")
p,n=re.subn(r'\s*<Reference Include="CleaveNomad"><HintPath>[^<]+</HintPath><Private>false</Private></Reference>',
            '\n    <Compile Include="../../Cleave/src/**/*.cs" Link="Cleave/%(Filename)%(Extension)" />',p)
if n!=1:raise RuntimeError("Cleave project reference not found")
ref='    <Reference Include="UnityEngine.ImageConversionModule"><HintPath>../../Zandatsu/references/UnityEngine.ImageConversionModule.dll</HintPath><Private>false</Private></Reference>'
if "UnityEngine.ImageConversionModule" not in p:
    p=p.replace('    <Reference Include="UnityEngine.InputLegacyModule">',ref+'\n    <Reference Include="UnityEngine.InputLegacyModule">',1)
project.write_text(p,encoding="utf-8")

# Runtime guard, not just UI: even a stale spell reference cannot perform cuts.
cs=cleave/"CleaveSpell.cs"
c=cs.read_text(encoding="utf-8")
if "using ShrineNomad;" not in c: c=c.replace("using Zandatsu;","using Zandatsu;\nusing ShrineNomad;",1)
anchor="""        internal void SelectedTick()
        {
            if (spellCaster == null ||"""
replacement="""        internal void SelectedTick()
        {
            if (!ShrineRuntime.CanWeak)
            {
                if (castingHandPose) castingHandPose.Release();
                DropContact();
                return;
            }
            if (spellCaster == null ||"""
if c.count(anchor)!=1:raise RuntimeError("Cleave runtime guard not found")
c=c.replace(anchor,replacement,1)
cs.write_text(c,encoding="utf-8")

# Reuse the approved SHRINE wheel image, never Cleave's old knife placeholder.
cosmetics=cleave/"CleaveV1Cosmetics.cs"
c=cosmetics.read_text(encoding="utf-8")
if "using ShrineNomad;" not in c: c=c.replace("using UnityEngine;","using UnityEngine;\nusing ShrineNomad;",1)
if c.count('"cleave-knife.png"')!=1:raise RuntimeError("Cleave icon path unknown")
c=c.replace('"cleave-knife.png"','"SHRINE_Cleave_512.png"',1)
needle="""            base.ScriptUpdate();
            if (!iconObject || !knifeTexture) return;"""
repl="""            base.ScriptUpdate();
            if (!ShrineRuntime.CanWeak)
            {
                if (iconObject) iconObject.SetActive(false);
                targetOrb=null;
                return;
            }
            if (!iconObject || !knifeTexture) return;"""
if c.count(needle)!=1:raise RuntimeError("Cleave cosmetic gate unknown")
c=c.replace(needle,repl,1)
cosmetics.write_text(c,encoding="utf-8")

# The finger material repair is kept separate from source merging.
# An older compressed source payload has a different visual importer shape.
# Preserve that source rather than risk corrupting the working edible item.
print("Finger rendering is unchanged by the DLL integration build.")

assert (shrine/"ShrineRuntime.cs").read_text().count('TryAddSkill')==1
assert len(list(cleave.glob("*.cs")))>=9
print("v0.4.0: Cleave compiled into ShrineNomad, three-state spell authority, native finger material.")
