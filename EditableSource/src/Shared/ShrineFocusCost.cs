using ThunderRoad;
using ThunderRoad.Skill.Spell;
using ThunderRoad.Skill.SpellPower;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// While The Fallen is active, focus spent on slow time / Hyperfocus drops with fingers:
    /// 1 finger = normal cost, falling smoothly to ~2% (negligible) at 15 fingers and above.
    /// Originals are captured once and restored exactly when The Fallen ends.
    /// </summary>
    internal static class ShrineFocusCost
    {
        private static SpellPowerSlowTime power;
        private static SkillHyperFocus skill;
        private static float pStart,pRun,pMin,sStart,sRun,sMin;
        private static float applied=-1f;

        internal static float Factor
        {
            get
            {
                float t=Mathf.Clamp01((ShrineIncarnationProgress.Fingers-1f)/14f);
                return Mathf.Max(.02f,Mathf.Pow(1f-t,1.6f));
            }
        }

        internal static void Apply(Creature owner)
        {
            if(!owner || owner.mana==null){Restore();return;}
            SpellPowerSlowTime p=owner.mana.GetPowerSlowTime();
            if(p!=power){Restore();power=p;if(p==null)return;pStart=p.focusConsumptionStart;pRun=p.focusConsumption;pMin=p.focusMinToUse;applied=-1f;}
            SkillHyperFocus s=p.hyperFocusSkill;
            if(s!=skill){if(skill!=null){skill.focusConsumptionStart=sStart;skill.focusConsumption=sRun;skill.minFocus=sMin;}
                skill=s;if(s!=null){sStart=s.focusConsumptionStart;sRun=s.focusConsumption;sMin=s.minFocus;}applied=-1f;}
            float f=Factor;
            if(Mathf.Abs(f-applied)<.0001f)return;
            applied=f;
            p.focusConsumptionStart=pStart*f;p.focusConsumption=pRun*f;p.focusMinToUse=pMin*f;
            if(skill!=null){skill.focusConsumptionStart=sStart*f;skill.focusConsumption=sRun*f;skill.minFocus=sMin*f;}
        }

        internal static void Restore()
        {
            if(power!=null){power.focusConsumptionStart=pStart;power.focusConsumption=pRun;power.focusMinToUse=pMin;}
            if(skill!=null){skill.focusConsumptionStart=sStart;skill.focusConsumption=sRun;skill.minFocus=sMin;}
            power=null;skill=null;applied=-1f;
        }
    }
}
