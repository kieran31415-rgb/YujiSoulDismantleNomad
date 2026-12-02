using System;
using ShrineNomad;
class RepairMathTests
{
    static void Main()
    {
        int tests=0;
        foreach(float maximum in new[]{50f,100f,250f,1000f})
        foreach(float multiplier in new[]{.5f,1f,1.5f,2f,5f})
        {
            float value=ShrineVitalMath.BaseForMaximum(maximum,multiplier);
            if(Math.Abs(value*multiplier-maximum)>.001f)throw new Exception("Lost capacity during possession");
            // Rebinding to a differently modified body must not double an existing bonus.
            foreach(float next in new[]{1f,2f,4f})
                if(Math.Abs(ShrineVitalMath.BaseForMaximum(value*multiplier,next)*next-maximum)>.001f)
                    throw new Exception("Compounded capacity after rebind");
            tests++;
        }
        foreach(float invalid in new[]{0f,-1f,float.NaN,float.PositiveInfinity})
        {
            bool rejected=false;
            try{ShrineVitalMath.BaseForMaximum(100f,invalid);}catch(ArgumentOutOfRangeException){rejected=true;}
            if(!rejected)throw new Exception("Invalid modifier accepted");
            tests++;
        }
        Console.WriteLine("PASS: "+tests+" possession capacity cases (pure arithmetic; not Quest runtime).");
    }
}
