using ThunderRoad;
namespace ShrineNomad {
 public static class ShrineBindingVows {
  [ModOptionCategory(ShrineFingerSettings.Category,ShrineFingerSettings.CategoryOrder)]
  [ModOption("Binding Vow: Furnace Trade Off","ON (default): the regular Furnace only works while at most one NPC wants to attack you; a second attacker cancels it. In return you are able to use the Domain Furnace in the open domain. OFF: the regular Furnace is unrestricted, but the Domain Furnace does not work. (Furnace Functionality > Without Conditions also lifts the one-attacker limit while it applies. Sandbox > Domain Furnace Without Conditions lets the Domain Furnace work either way.)")]
  [ModOptionOrder(4)]
  public static bool FurnaceTradeOff=true;
 }
 public static class ShrineRestorationSettings {
  // Always on (R38: no longer a BOOK option).
  public static readonly bool Enabled=true;
 }
}
