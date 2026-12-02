using ThunderRoad;
namespace ShrineNomad {
 public static class ShrineDomainSettings {
  [ModOptionCategory("Barrier Settings",5)]
  [ModOption("Closed Barrier","Off = open barrier. On = a separate 30 metre radius spherical chamber (no debris; the Domain Furnace only with Sandbox > Domain Furnace Without Conditions).")]
  [ModOptionOrder(1)]
  public static bool Closed=false;
  [ModOptionCategory("Barrier Settings",5)]
  [ModOption("Open Barrier Range (m)","Radius in metres (default 200); applies to the next domain. The shrine grows with it (3x at 200m vs 30m). Output increases as the range decreases.")]
  [ModOptionIntValues(30,200,1)] [ModOptionSlider] [ModOptionOrder(2)]
  public static int OpenRadius=200;
  [ModOptionCategory("Barrier Settings",5)]
  [ModOption("Shrine Position","Auto (default): behind you on the ground; cast mid-air, you stand in its mouth at 100-200m and on top of it below 100m. Or force one position.",nameof(PlacementValues))]
  [ModOptionOrder(3)]
  public static int Placement=3;
  internal const int Behind=0,OnTop=1,InMouth=2,Auto=3;
  public static ModOptionInt[] PlacementValues(){return new[]{new ModOptionInt("Auto",Auto),new ModOptionInt("Behind you",Behind),new ModOptionInt("Standing on top",OnTop),new ModOptionInt("Inside its mouth",InMouth)};}
  /// <summary>The position actually used for a domain cast now.</summary>
  internal static int Resolve(bool airborne,float radius)
  {
   if(Placement!=Auto)return Placement;
   if(!airborne)return Behind;
   return radius>=100f?InMouth:OnTop;
  }
 }
}
