using System;
namespace ShrineNomad
{
    internal static class ShrineVitalMath
    {
        // Engine setters store a base while getters return the modified maximum.
        internal static float BaseForMaximum(float maximum,float multiplier)
        {
            if(float.IsNaN(maximum)||float.IsInfinity(maximum)||maximum<=0f ||
               float.IsNaN(multiplier)||float.IsInfinity(multiplier)||multiplier<=0f)
                throw new ArgumentOutOfRangeException("Invalid vital maximum or multiplier");
            return maximum/multiplier;
        }
    }
}
