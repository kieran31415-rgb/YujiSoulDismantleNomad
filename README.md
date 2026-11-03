# Yuji Soul Dismantle — experimental Nomad port

This repository is for a **first test**, not a verified playable mod.

The spell is standalone: it does not use the Zandatsu DLL or the original PC Shrine mod's frameworks. It tries a normal Blade & Sorcery dismemberment on hand contact while holding the cast trigger; if that fails, it attempts a lethal hit.

The [Actions](../../actions) workflow compiles the C# and packages a ZIP containing only the game's runtime mod files. It obtains PC 1.3.2 DLLs supplied in a linked package as **compilation references only**. This does not prove the resulting assembly will load on Quest/Nomad 1.3.2.

A successful build uploads a ZIP under the run's **Artifacts** section. The spell and wheel registration still need testing on Quest.
