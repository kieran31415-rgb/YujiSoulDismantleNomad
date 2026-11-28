using ThunderRoad;
using UnityEngine;
namespace ShrineNomad {
 /// <summary>
 /// BOOK &gt; Mods &gt; The Fallen's Incarnation: everything The Fallen controls. How many fingers you hold, whether
 /// it raises your stats, whether its markings show, and which techniques need it switched on.
 /// </summary>
 public static class ShrineFingerSettings {
  internal const string Category="The Fallen's Incarnation";
  internal const int CategoryOrder=0;
  [ModOptionCategory(Category,CategoryOrder)]
  [ModOption("Finger Count","How many of Sukuna's fingers you hold, 1 to 20. Every finger-scaled stat and technique follows it (finger consumption is disabled while this is set here).")]
  [ModOptionIntValues(1,20,1)] [ModOptionSlider] [ModOptionOrder(1)]
  public static int FingerCount=20;
  [ModOptionCategory(Category,CategoryOrder)]
  [ModOption("Enable Incarnation Ritual","Off by default. Turns on the 20-finger body-swap ritual and its permanent Fallen lock. Off: a completed incarnation stays saved but dormant, and The Fallen is toggled normally.")]
  [ModOptionOrder(8)]
  public static bool EnableIncarnation=false;
  [ModOptionCategory(Category,CategoryOrder)]
  [ModOption("Unlimited Incarnation","Off (default): the soul transfer works once per character. On: you can tear out and feed the finger again after a transfer, as many times as you like (needs Enable Incarnation Ritual and 20 fingers).")]
  [ModOptionOrder(9)]
  public static bool UnlimitedIncarnation=false;
  internal static bool PermanentLockAllowed { get { return EnableIncarnation; } }
  internal static bool IncarnationAvailable { get { return Mathf.Clamp(FingerCount,1,20)==20 && EnableIncarnation; } }
 }

 /// <summary>What switching The Fallen on does. Read live: changing one applies within a second, no reload.</summary>
 public static class ShrineFallenSettings {
  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Stat Increase","On (default): The Fallen raises your stats while it is on (movement, strength, punches, kicks, jumps and double jumps, regeneration, Hyperfocus perception, no fall damage), tuned in CE Reinforcement & Output. Off: The Fallen changes none of your stats; only the techniques and markings remain.")]
  [ModOptionOrder(2)]
  public static bool StatIncrease=true;

  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Mark Visibility","Sukuna's markings on your body. With The Fallen (default): they fade in when The Fallen is on. Hidden: never shown (the awakening sound still plays). Always: shown even with The Fallen off.",nameof(MarkValues))]
  [ModOptionOrder(3)]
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
  [ModOption("Dismantle Needs The Fallen","On (default): Dismantle is only on the spell wheel while The Fallen is on. Off: Dismantle is always available, Fallen or not (it hits harder with The Fallen on).")]
  [ModOptionOrder(4)]
  public static bool DismantleNeedsFallen=true;

  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Cleave Needs The Fallen","On (default): Cleave (and Spiderweb) are only on the spell wheel while The Fallen is on. Off: always available, Fallen or not (they hit harder with The Fallen on).")]
  [ModOptionOrder(5)]
  public static bool CleaveNeedsFallen=true;

  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Sukuna's True Form","Off (default). On: while The Fallen is on with all 20 fingers you take Sukuna's true form: a second pair of arms below yours that mirror your arms, the mouth on your stomach, and the growth with its extra eyes over the right of your face. The arm and wrist markings become single, thicker bands and the forehead mark goes. Below 20 fingers or with The Fallen off: no change.")]
  [ModOptionOrder(7)]
  public static bool TrueForm=false;

  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Furnace Needs The Fallen","On (default): Furnace is only on the spell wheel while The Fallen is on. Off: always available, Fallen or not (it burns hotter with The Fallen on). The domain always needs The Fallen.")]
  [ModOptionOrder(6)]
  public static bool FurnaceNeedsFallen=true;
 }
}
