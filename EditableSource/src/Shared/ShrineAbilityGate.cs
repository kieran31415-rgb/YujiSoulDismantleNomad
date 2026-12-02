using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Keeps The Fallen visible, while Cleave, Dismantle and Furnace are hidden and
    /// unusable until Incarnation (each unless its "Needs The Fallen" option is off).
    /// Also reconciles skills from older saves, applies the Combined Shrine wheel entry,
    /// and ticks the per-frame helpers (Combined Shrine grip switch, visual effects).
    /// Does not depend on Sukuna fingers (combat-test progression is disabled).
    /// </summary>
    public sealed class ShrineAbilityGate : ThunderScript
    {
        private static float nextStatsWarning;
        private static bool statsWarned;
        private static ShrineAbilityGate loadedGate;
        internal static void SuspendForBodySwitch()
        {
            if(loadedGate==null)return;
            if(loadedGate.fallenStats!=null)loadedGate.fallenStats.Reset();
            if(loadedGate.markings!=null)loadedGate.markings.Reset();
            loadedGate.trueForm.Reset();loadedGate.ApplyTrueFormHeight(null,false);
        }
        private const float ReconcileInterval = 1.0f;
        private const float IconRefreshInterval = 2.0f;

        private Creature player;
        private ShrineFallenMarkings markings;
        private readonly ShrineTrueForm trueForm=new ShrineTrueForm();
        // True Form height (seven feet). R38 test 5: Creature.SetHeight alone wrecked the VR avatar, because the
        // player rig was never told. This now does exactly what the game's own SetPlayerHeight console command does
        // (read from its IL): release the creature, set the calibration height, SetHeight, re-take the creature, and
        // raise the tracking offset by the same amount. Undone the same way when True Form ends.
        private const float SevenFeet=2.1336f;
        private Creature heightOwner;private float heightBefore,calibrationBefore;
        private float nextStuckCheck;
        private string RealHeightFile{get{return string.IsNullOrEmpty(modRoot)?null:System.IO.Path.Combine(modRoot,"trueform_real_height.txt");}}
        private bool ReadRealHeight(out float h)
        {
            h=0f;
            try
            {
                string f=RealHeightFile;
                if(f==null || !System.IO.File.Exists(f))return false;
                return float.TryParse(System.IO.File.ReadAllText(f).Trim(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out h) && h>1f && h<2.05f;
            }
            catch(Exception){return false;}
        }
        private void WriteRealHeight(float h)
        {
            try{string f=RealHeightFile;if(f!=null)System.IO.File.WriteAllText(f,h.ToString("F4",System.Globalization.CultureInfo.InvariantCulture));}
            catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] height file: "+e.Message);}
        }
        private void ClearRealHeight(){try{string f=RealHeightFile;if(f!=null && System.IO.File.Exists(f))System.IO.File.Delete(f);}catch(Exception){}}
        /// <summary>Sets the player's height the way the game's own height setting does (release, resize, re-bind).
        /// R68: turning Partial Reincarnation off as a woman left the player with no body (log MHM97V 00:04:34): the
        /// game's ReleaseCreature refreshed the body's renderers while the True Form pieces (our own renderers under
        /// the body) were still there, threw, and the body was never re-bound - every input then failed until a
        /// reload. Now our own pieces are switched off (and dead renderer entries dropped) for the swap, and the body
        /// is always re-bound, whatever happens in between.</summary>
        private static void PlayerHeight(Creature creature,float height)
        {
            Player player=Player.local;
            if(!player || !creature)return;
            float old=Player.characterData!=null?Player.characterData.calibration.height:creature.GetHeight();
            var parked=new List<GameObject>();
            foreach(Transform t in creature.GetComponentsInChildren<Transform>(false))
                if(t && t!=creature.transform && t.name.StartsWith("SHRINE",StringComparison.Ordinal) && t.gameObject.activeSelf &&
                   (t.GetComponent<Renderer>() || t.GetComponentInChildren<Renderer>(false)))
                {t.gameObject.SetActive(false);parked.Add(t.gameObject);}
            ShrinePermanentIncarnation.PruneRenderers(creature);
            try
            {
                try{player.ReleaseCreature();}
                catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] height: release: "+e.Message);}
                try
                {
                    if(Player.characterData!=null)Player.characterData.calibration.height=height;
                    creature.SetHeight(height);
                }
                catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] height: resize: "+e.Message);}
            }
            finally
            {
                for(int attempt=0;attempt<2 && player.creature!=creature;attempt++)
                {
                    try{ShrinePermanentIncarnation.PruneRenderers(creature);player.SetCreature(creature,false);}
                    catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] height: re-bind "+(attempt+1)+": "+e.Message);}
                }
                foreach(GameObject g in parked)if(g)g.SetActive(true);
            }
            if(player.creature!=creature){Debug.LogError("[SHRINE TrueForm] height: could not re-bind the body");return;}
            ConsoleCommands.SetHeightOffset(Player.heightOffset+(height-old));
        }
        private void ApplyTrueFormHeight(Creature who,bool tall)
        {
            try
            {
                if(heightOwner && (!tall || heightOwner!=who))
                {
                    if(Player.local && Player.local.creature==heightOwner)
                    {
                        PlayerHeight(heightOwner,heightBefore);
                        if(Player.characterData!=null)Player.characterData.calibration.height=calibrationBefore;
                    }
                    Debug.Log("[SHRINE TrueForm] height restored to "+heightBefore.ToString("F2")+"m");
                    ClearRealHeight();
                    ShrineFallenStats.SpeedRefreshRequested=true;
                    heightOwner=null;
                }
                else if(!heightOwner && !tall)
                {
                    // R47: left at 7ft by an earlier session (saved while tall): put the real height back once.
                    float saved;
                    if(Time.unscaledTime>=nextStuckCheck && who && Player.local && Player.local.creature==who)
                    {
                        nextStuckCheck=Time.unscaledTime+2f;
                        if(ReadRealHeight(out saved) && Mathf.Abs(who.GetHeight()-SevenFeet)<.05f)
                        {
                            PlayerHeight(who,saved);
                            if(Player.characterData!=null)Player.characterData.calibration.height=saved;
                            ClearRealHeight();
                            Debug.Log("[SHRINE TrueForm] height was left at 7ft by an earlier session: restored to "+saved.ToString("F2")+"m");
                        }
                    }
                    return;
                }
                if(tall && who && !heightOwner && Player.local && Player.local.creature==who)
                {
                    heightBefore=who.GetHeight();
                    calibrationBefore=Player.characterData!=null?Player.characterData.calibration.height:heightBefore;
                    // R47: the game saves the calibration while you are tall; a later session then "restored" you to
                    // 7ft. Your real height is kept in a file the first time and used from then on.
                    float saved;
                    if(ReadRealHeight(out saved) && Mathf.Abs(heightBefore-SevenFeet)<.05f){heightBefore=saved;calibrationBefore=saved;}
                    else if(Mathf.Abs(heightBefore-SevenFeet)>=.05f)WriteRealHeight(heightBefore);
                    PlayerHeight(who,SevenFeet);
                    heightOwner=who;
                    ShrineFallenStats.SpeedRefreshRequested=true;
                    Debug.Log("[SHRINE TrueForm] height "+heightBefore.ToString("F2")+"m -> "+who.GetHeight().ToString("F2")+"m (offset "+Player.heightOffset.ToString("F2")+")");
                }
            }
            catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] height: "+e);heightOwner=null;}
        }
        private ShrineFallenStats fallenStats;
        private string modRoot;
        private bool? appliedIncarnation;
        private bool appliedLocked, appliedRestore;
        private int appliedAccess=-1;
        private float nextReconcile;
        private float nextIconRefresh;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            ShrineNomad.ShrineLoopGuard.Register(this);
            loadedGate=this;
            // Says in the log exactly which build is running, so a report can be matched to a release.
            try{Debug.Log("[SHRINE] SHRINE Beta "+(modData!=null?modData.ModVersion:"?")+" loaded");}
            catch(Exception){}
            ShrineRuntime.Reset();
            ShrineDomainLockout.Reset();
            ShrineIncarnationProgress.SetFingerCount(ShrineFingerSettings.FingerCount);
            if (markings != null) markings.Reset();
            if (fallenStats != null) fallenStats.Reset();
            trueForm.Reset();ApplyTrueFormHeight(null,false);
            markings = new ShrineFallenMarkings();
            fallenStats = new ShrineFallenStats();
            modRoot = modData != null ? modData.fullPath : null;
            ShrineFallenActivationSound.Preload(modRoot);
            ShrineMenuStyle.Hook(modRoot);
            ShrinePermanentIncarnation.StartSession();
            ShrineFurnaceSpell.ModRoot=modRoot;
            player = null;
            appliedIncarnation = null;
            nextReconcile = 0f;
            nextIconRefresh = 0f;
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if (!ShrineNomad.ShrineLoopGuard.Enter(this)) return;
            float now = Time.unscaledTime;
            ShrineMenuStyle.Tick();
            ShrineDistantPhysicsWake.ReleaseExpired();
            // The book option is a live static field: reapply all finger-scaled
            // native modifiers on this update, even during Incarnation.
            int chosen = Mathf.Max(1, ShrineFingerSettings.FingerCount);
            // 0 fingers: The Fallen is switched off (and taken off the wheel below).
            if(ShrineFingerSettings.NoFingers && ShrineRuntime.IsActive){ShrineRuntime.Reset();Debug.Log("[SHRINE] 0 fingers: The Fallen released and removed");}
            if(chosen != ShrineIncarnationProgress.Configured)
            {
                ShrineIncarnationProgress.SetFingerCount(chosen);
                Debug.Log("[SHRINE] Finger slider applied live: "+chosen+
                    "F movement x"+ShrineIncarnationProgress.Move.ToString("F2")+
                    " lift x"+ShrineIncarnationProgress.Lift.ToString("F0")+
                    " jump x"+ShrineIncarnationProgress.Jump.ToString("F2"));
            }
            if (now >= nextIconRefresh)
            {
                nextIconRefresh = now + IconRefreshInterval;
                ShrineSpellIcons.Apply(modRoot);
            }

            Creature current = Player.local == null ? null : Player.local.creature;
            if (current != player)
            {
                if (fallenStats != null) fallenStats.Reset();
                player = current;
                ShrineRuntime.Reset(); // Incarnation never leaks between characters.
                if (markings != null) markings.Reset();
                trueForm.Reset();ApplyTrueFormHeight(null,false);
                appliedIncarnation = null;
                nextReconcile = 0f;
            }
            ShrinePermanentIncarnation.TickSelection(modRoot);
            if (!player) return;
            try { ShrinePermanentIncarnation.Tick(player); }
            catch (Exception e) { Debug.LogWarning("[SHRINE Soul] Runtime tick error: "+e.Message); }

            // The one-time vessel-save is authoritative. Every level reload
            // and every player-creature rebind must restore Fallen abilities.
            ShrineRuntime.EnforcePermanentIncarnation();
            bool active = ShrineRuntime.IsActive;
            bool permanentlyIncarnated = ShrinePermanentIncarnation.HasCompleted;
            // Never allow modifier failure to break spell-wheel or marking updates.
            // BOOK > The Fallen's Incarnation > Stat Increase: off = The Fallen changes no stats.
            try { if (fallenStats != null) fallenStats.SetActive(player, active && ShrineFallenSettings.StatIncrease); }
            catch (Exception exception)
            {
                // R72: full error once, then at most every 30s (it was 326 identical lines in one session).
                if (Time.unscaledTime >= nextStatsWarning)
                {
                    Debug.LogWarning("[SHRINE] Fallen stats unavailable: " + (statsWarned ? exception.Message : exception.ToString()));
                    statsWarned = true; nextStatsWarning = Time.unscaledTime + 30f;
                }
            }
            // One cosmetic owner inside the gameplay assembly, not a second
            // mod or reflection bridge. Failures must not block spell gating.
            try
            {
                // Fallen spell in hand but not active yet: build the markings hidden now, so the toggle is instant.
                if (markings != null && !active && player && player.mana != null &&
                    (player.mana.casterLeft?.spellInstance is ShrineIncarnationSpell ||
                     player.mana.casterRight?.spellInstance is ShrineIncarnationSpell))
                {
                    // Prebuild with the art The Fallen will switch on with (True Form bands if it is chosen).
                    ShrineFallenMarkings.TrueFormMarks = ShrineTrueForm.Wanted(true);
                    markings.Prepare(player, modRoot);
                }
                bool sukunaTrueForm = ShrineTrueForm.Wanted(active);
                ShrineFallenMarkings.TrueFormMarks = sukunaTrueForm;
                ApplyTrueFormHeight(player, sukunaTrueForm && ShrineFallenSettings.TrueFormHeight);
                if (markings != null) markings.SetActive(player, modRoot, active);
                try { trueForm.Tick(player, modRoot, sukunaTrueForm); }
                catch (Exception exception) { Debug.LogWarning("[SHRINE TrueForm] tick: " + exception.Message); }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Cosmetic markings unavailable: " + exception.Message);
            }
            ShrineRestoration.Tick();
            ShrineHandLinkRepair.Tick(player);
            ShrineIkGuard.Tick();
            ShrineInputGuard.Update();
            ShrineSlowTimeWatch.Tick(player);
            if(ShrinePermanentIncarnation.RecordCompleted)ShrinePossessionWatch.Tick(player);
            ShrineDismantleGuardDriver.Ensure();
            try { ShrineCombinedTechnique.Tick(player); }
            catch (Exception e) { Debug.LogWarning("[SHRINE] Combined Shrine tick: " + e.Message); }
            ShrineVfx.EnsureDriver();
            bool locked = ShrineDomainLockout.Locked;
            bool restore = active && ShrineRestorationSettings.Enabled && locked;
            bool dismantleOn = ShrineRuntime.DismantleOn, cleaveOn = ShrineRuntime.CleaveOn,
                 furnaceOn = ShrineRuntime.FurnaceOn, combined = ShrineAppearanceSettings.CombinedTechnique;
            int access = (dismantleOn ? 1 : 0) | (cleaveOn ? 2 : 0) | (furnaceOn ? 4 : 0) | (combined ? 8 : 0) | (ShrineFingerSettings.NoFingers ? 16 : 0);
            if (appliedIncarnation == active && appliedLocked == locked && appliedRestore == restore &&
                appliedAccess == access && now < nextReconcile) return;
            appliedRestore = restore;
            appliedIncarnation = active;
            appliedLocked = locked;
            appliedAccess = access;
            nextReconcile = now + ReconcileInterval;
            ShrineCombinedTechnique.ApplyWheelName(combined);

            // Real five-second spell exists ONLY at 20F and before the
            // irreversible body transfer. Never repurpose Fallen's toggle.
            // Incarnation's finger wheel item exists only while Fallen is
            // ACTIVE, only at 20 fingers, and only before the irreversible swap.
            if(active && (!ShrinePermanentIncarnation.RecordCompleted || ShrineFingerSettings.UnlimitedIncarnation) &&
               ShrineFingerSettings.IncarnationAvailable)
                ShrineSoulTransferGrant.Ensure(player);
            else ShrineSoulTransferGrant.Clear(player);

            // Cursed Technique Restoration: opt-in, and only on the wheel while technique-burnout (the post-domain lockout) lasts.
            if(restore)ShrineTechniqueRestorationGrant.Ensure(player);
            else ShrineTechniqueRestorationGrant.Clear(player);

            if(ShrineFingerSettings.NoFingers)
            {
                // 0 fingers: no Fallen at all.
                RemoveSkill("ShrineIncarnation");
                ShrinePermanentWheel.RemoveFallenToggle(player);
            }
            else if(permanentlyIncarnated)
            {
                // Never clear Cleave, Dismantle, Furnace or Crystal Hunt:
                // only remove the now-meaningless Fallen toggle from wheel.
                RemoveSkill("ShrineIncarnation");
                ShrinePermanentWheel.RemoveFallenToggle(player);
            }
            else AddSkill("ShrineIncarnation");
            if (locked)
            {
                // Post-domain lockout (20s): Shrine, Furnace and Cleave leave the wheel
                // (also when a technique was unlinked from The Fallen).
                RemoveSkill("CleaveNomad");
                RemoveSkill("ShrineDismantle");
                ShrineFurnaceGrant.ClearNow(player);
                ShrineDomainLockout.ForceUnload(player);
            }
            else
            {
                // Each technique is on the wheel while it is usable: with The Fallen on, or
                // always when its "Needs The Fallen" option is off. Anything not usable is
                // removed (this also clears skills left by v0.7.7 or another save system).
                // Combined Shrine: one wheel entry (Dismantle's) holds both Dismantle and Cleave;
                // a double grip tap switches the hand between them.
                bool showDismantle = combined ? (dismantleOn || cleaveOn) : dismantleOn;
                bool showCleave = !combined && cleaveOn;
                if (showDismantle) AddSkill("ShrineDismantle"); else RemoveSkill("ShrineDismantle");
                if (showCleave) AddSkill("CleaveNomad"); else RemoveSkill("CleaveNomad");
                if (furnaceOn) ShrineFurnaceGrant.Ensure(player); else ShrineFurnaceGrant.Clear(player);
            }
        }

        private void AddSkill(string id)
        {
            try {
                if(!player.container)return;
                // Reconciliation is periodic; AddSpellContent always appends.
                // Retain one native SpellContent and remove stale/duplicate grants.
                bool found=false;
                foreach(var content in player.container.contents.ToArray())
                {
                    if(content.referenceID!=id)continue;
                    if(content is SpellContent && !found){found=true;continue;}
                    player.container.RemoveContent(content);
                }
                if(!found)player.container.AddSpellContent(id);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Could not grant " + id + ": " + exception.Message);
            }
        }

        private void RemoveSkill(string id)
        {
            try {
                if(!player.container)return;
                // Only touch the container when the entry is really there: a removal can drop
                // the spell from a hand (Combined Shrine keeps Cleave loaded without a wheel entry).
                bool present=false;
                foreach(var content in player.container.contents)
                    if(content!=null && content.referenceID==id){present=true;break;}
                if(present)player.container.RemoveContent(id);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Could not hide " + id + ": " + exception.Message);
            }
        }

        public override void ScriptUnload()
        {
            if(loadedGate==this)loadedGate=null;
            ShrineMenuStyle.Unhook();
            ShrineDistantPhysicsWake.ReleaseExpired(true);
            ShrinePermanentIncarnation.StopSession();
            ShrineRuntime.Reset();
            if (fallenStats != null) fallenStats.Reset();
            fallenStats = null;
            if (markings != null) markings.Reset();
            markings = null;
            trueForm.Reset();ApplyTrueFormHeight(null,false);
            player = null;
            base.ScriptUnload();
        }
    }
}
