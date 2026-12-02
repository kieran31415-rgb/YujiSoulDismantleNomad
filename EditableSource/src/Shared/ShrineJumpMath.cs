using System;
namespace ShrineNomad
{
    // Numerical calibration of the reference engine's tapering held-jump force.
    // No Unity dependency: the same functions are exercised by offline tests.
    internal static class ShrineJumpMath
    {
        internal static float Peak(float speed,float gravity,float drag,float step)
        {
            float y=0f,peak=0f;
            for(int i=0;i<4000;i++)
            {
                speed=(speed-gravity*step)*Math.Max(0f,1f-drag*step);
                y+=speed*step;peak=Math.Max(peak,y);
                if(speed<=0f)break;
            }
            return peak;
        }
        internal static float NativePeak(float force,float duration,float gravity,float drag,float step)
        {
            float y=0f,v=0f,peak=0f;
            for(int i=0;i<4000;i++)
            {
                float t=i*step;
                if(t<duration)v+=force*Math.Max(0f,1f-t/duration);
                v=(v-gravity*step)*Math.Max(0f,1f-drag*step);
                y+=v*step;peak=Math.Max(peak,y);
                if(t>=duration && v<=0f)break;
            }
            return peak;
        }
        internal static float LaunchForHeight(float height,float gravity,float drag,float step)
        {
            float low=0f,high=4f;
            while(Peak(high,gravity,drag,step)<height && high<256f)high*=2f;
            for(int i=0;i<28;i++)
            {
                float mid=(low+high)*.5f;
                if(Peak(mid,gravity,drag,step)<height)low=mid;else high=mid;
            }
            return (low+high)*.5f;
        }
    }
}
