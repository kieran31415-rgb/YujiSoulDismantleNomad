using ThunderRoad;
using UnityEngine;
namespace ShrineNomad {
 /// <summary>
 /// BOOK &gt; Mods &gt; The Fallen's Incarnation: everything The Fallen controls. How many fingers you hold, whether
 /// it raises your stats, whether its markings show, and which techniques need it switched on.
 /// </summary>
 public static class ShrineFingerSettings {
  internal const string Category="The Fallen";
  internal const int CategoryOrder=0;
  [ModOptionCategory(ShrineAttackSettings.Category,ShrineAttackSettings.CategoryOrder)]
  [ModOption("Finger Count","How many of Sukuna's fingers you hold, 0 to 20 (20 by default). Every finger-scaled stat and technique follows it. 0: no fingers - The Fallen is switched off and removed from your spell wheel (set 1 or more to get it back).")]
  [ModOptionIntValues(0,20,1)] [ModOptionSlider] [ModOptionOrder(1)]
  public static int FingerCount=20;
  internal const string IncarnationCategory="Incarnation";
  internal const int IncarnationOrder=1;
  [ModOptionCategory(IncarnationCategory,IncarnationOrder)]
  [ModOption("Incarnation","Off by default. Turns on the 20-finger body-swap ritual and its permanent Fallen lock. Off: a completed incarnation stays saved but dormant, and The Fallen is toggled normally.")]
  [ModOptionOrder(1)]
  public static bool EnableIncarnation=false;
  [ModOptionCategory(IncarnationCategory,IncarnationOrder)]
  [ModOption("Unlimited Incarnation","Off (default): the soul transfer works once per character. On: you can tear out and feed the finger again after a transfer, as many times as you like (needs Incarnation and 20 fingers).")]
  [ModOptionOrder(2)]
  public static bool UnlimitedIncarnation=false;
  // R68: lifting the lock. Reset is a one-shot switch (never saved): switching it on lifts this character's permanent
  // Fallen lock and it reads Off again. Reset Always On: the ritual never locks you at all.
  [ModOptionCategory(IncarnationCategory,IncarnationOrder)]
  [ModOption("Reset","Switch on to lift the permanent Fallen lock from this character: you keep the body you are in, and The Fallen can be turned off again (it switches itself back off once done). A new incarnation locks you again, unless Reset Always On is on.")]
  [ModOptionDontSave]
  [ModOptionOrder(3)]
  public static bool Reset { get { return false; } set { if(value) ShrinePermanentIncarnation.RequestReset(); } }
  [ModOptionCategory(IncarnationCategory,IncarnationOrder)]
  [ModOption("Reset Always On","Off (default): the incarnation ritual locks you into The Fallen for good (until Reset). On: it never locks you - after it, The Fallen turns on and off as normal.")]
  [ModOptionOrder(4)]
  public static bool ResetAlwaysOn=false;
  internal static bool PermanentLockAllowed { get { return EnableIncarnation && !ResetAlwaysOn; } }
  /// <summary>0 fingers: The Fallen is gone (off and off the wheel).</summary>
  internal static bool NoFingers { get { return FingerCount<=0; } }
  internal static bool IncarnationAvailable { get { return Mathf.Clamp(FingerCount,1,20)==20 && EnableIncarnation; } }
 }

 /// <summary>What switching The Fallen on does. Read live: changing one applies within a second, no reload.</summary>
 public static class ShrineFallenSettings {
  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Stat Increase","On (default): The Fallen raises your stats while it is on (movement, strength, punches, kicks, jumps and double jumps, regeneration, Hyperfocus perception, no fall damage), tuned in CE Reinforcement & Output. Off: The Fallen changes none of your stats; only the techniques and markings remain.")]
  [ModOptionOrder(1)]
  public static bool StatIncrease=true;

  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Mark Visibility","Sukuna's markings on your body. With The Fallen (default): they fade in when The Fallen is on. Hidden: never shown (the awakening sound still plays). Always: shown even with The Fallen off.",nameof(MarkValues))]
  [ModOptionOrder(2)]
  public static int MarkVisibility=MarksWithFallen;
  internal const int MarksWithFallen=0,MarksHidden=1,MarksAlways=2;
  public static ModOptionInt[] MarkValues()
  { return new[]{ new ModOptionInt("With The Fallen",MarksWithFallen), new ModOptionInt("Hidden",MarksHidden), new ModOptionInt("Always",MarksAlways) }; }
  /// <summary>Whether the markings should be showing, given whether The Fallen is on.</summary>
  internal static bool MarksShown(bool fallenOn)
  {
   if(MarkVisibility==MarksHidden)return false;
   if(MarkVisibility==MarksAlways)return true;
   return fallenOn;
  }

  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Shrine Without The Fallen","Off (default): Dismantle, Cleave and Furnace are only on the spell wheel while The Fallen is on. On: they are always available, Fallen or not (they hit harder with The Fallen on). The domain always needs The Fallen.")]
  [ModOptionOrder(3)]
  public static bool ShrineWithoutFallen=false;
  internal static bool DismantleNeedsFallen { get { return !ShrineWithoutFallen; } }
  internal static bool CleaveNeedsFallen { get { return !ShrineWithoutFallen; } }
  internal static bool FurnaceNeedsFallen { get { return !ShrineWithoutFallen; } }

  [ModOptionCategory(ShrineFingerSettings.IncarnationCategory,ShrineFingerSettings.IncarnationOrder)]
  [ModOption("Partial Reincarnation","Off (default). On: while The Fallen is on with all 20 fingers you take Sukuna's form (Partial Reincarnation; True Reincarnation is still being worked on): a second pair of arms below yours that mirror your arms, the mouth on your stomach, and the growth with its eyes over the right of your face. The arm and wrist markings become single, thicker bands and the forehead mark goes. Below 20 fingers or with The Fallen off: no change.")]
  [ModOptionOrder(5)]
  public static bool TrueForm=false;

  [ModOptionCategory(ShrineFingerSettings.IncarnationCategory,ShrineFingerSettings.IncarnationOrder)]
  [ModOption("Partial Reincarnation Height","On (default): Partial Reincarnation makes you seven feet tall (2.13 m) while it lasts, the same way the game's own player-height setting does. Off: your normal height.")]
  [ModOptionOrder(6)]
  public static bool TrueFormHeight=true;

  // R47: the head replacement was removed (the face growth and Sukuna's hair go on your own head).
  internal const bool TrueFormHead=false;



 }
}
