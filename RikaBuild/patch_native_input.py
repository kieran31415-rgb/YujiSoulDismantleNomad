from pathlib import Path
p=Path("Editable_Source/RikaCombat.cs")
s=p.read_text()
start=s.index("        static float Trig(bool right)")
end=s.index("        static bool HandIsHolding",start)
native="""        // Read the game's native input so no separate Unity XR assembly is needed.
        static float Trig(RagdollHand hand)
        {
            return hand && hand.playerHand != null && hand.playerHand.controlHand != null
                ? Mathf.Clamp01(hand.playerHand.controlHand.useAxis) : 0f;
        }
        static bool SecondaryButton(RagdollHand hand)
        {
            return hand && hand.playerHand != null && hand.playerHand.controlHand != null
                && hand.playerHand.controlHand.alternateUsePressed;
        }
"""
s=s[:start]+native+s[end:]
s=s.replace("Trig(RightHand)", "Trig(hand)").replace("SecondaryButton(RightHand)", "SecondaryButton(hand)")
assert "UnityEngine.XR." not in s
p.write_text(s)
p=Path("Editable_Source/RikaNomad.csproj")
s=p.read_text()
s="\n".join(x for x in s.split("\n") if "UnityEngine.XRModule.dll" not in x)
assert "XRModule" not in s
p.write_text(s)
print("Converted to ThunderRoad game-native controller input")
