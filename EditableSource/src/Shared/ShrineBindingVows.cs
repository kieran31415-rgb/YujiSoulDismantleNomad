using ThunderRoad;
namespace ShrineNomad {
 public static class ShrineBindingVows {
  [ModOptionCategory("Binding Vow",6)]
  [ModOption("Furnace Trade Off","ON (default): the regular Furnace only works while at most one NPC wants to attack you; a second attacker cancels it. In return you are able to use the Domain Furnace in the open domain. OFF: the regular Furnace is unrestricted, but the Domain Furnace does not work. (Furnace Functionality > Without Conditions also lifts the one-attacker limit while it applies.)")]
  [ModOptionOrder(1)]
  public static bool FurnaceTradeOff=true;
 }
 public static class ShrineRestorationSettings {
  [ModOptionCategory("Cursed Technique Restoration",8)]
  [ModOption("Enable Technique Restoration","ON by default. Adds the Technique Restoration spell: it resets domain burnout and the post-domain lockout. Also brings back Shrine, Furnace and Cleave after a domain. Used back to back it bleeds your nose (2nd to 4th use) and the 5th use burns you out for 5 minutes: heavy nose bleed, healing 8x slower, and every stat (domain, Dismantle, Furnace, Cleave, slow motion and the rest) drops to 1/3 of your fingers. Nothing is disabled and it reverts after 5 minutes. Three minutes without using it resets the count to 0.")]
  [ModOptionOrder(1)]
  public static bool Enabled=true;
 }
}
