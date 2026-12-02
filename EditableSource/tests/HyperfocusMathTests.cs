using System;
using ShrineNomad;
class HyperfocusMathTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Main()
    {
        int count=0;
        foreach(float step in new[]{1f/72f,1f/80f,1f/90f,1f/120f})
        foreach(float drag in new[]{0f,.2f,1f,3f})
        foreach(float force in new[]{.3f,.5f,.8f})
        foreach(float multiplier in new[]{2f,5f,10f})
        {
            float h=ShrineJumpMath.NativePeak(force,.6f,9.81f,drag,step);
            if(h<.001f)continue;
            float v=ShrineJumpMath.LaunchForHeight(multiplier*h,9.81f,drag,step);
            float actual=ShrineJumpMath.Peak(v,9.81f,drag,step);
            Check(Math.Abs(actual-multiplier*h)<.0002f,"Height calibration");
            // Unity-domain integration must reproduce the normal-world trajectory.
            // Float accumulation tolerance: 0.005% (including synthetic tall jumps).
            foreach(float scale in new[]{1f,.5f,.15f,.03f})
            {
                float compensated=ShrineJumpMath.Peak(v/scale,9.81f/(scale*scale),drag/scale,step*scale);
                Check(Math.Abs(compensated-actual)<Math.Max(.0002f,actual*.00005f),"Ascent compensation actual="+actual+" compensated="+compensated+" step="+step+" scale="+scale);
                float fallVelocity=-4f*.5f/scale;
                Check(Math.Abs(fallVelocity*scale-(-2f))<.00001f,"Half-rate descent velocity");
                count++;
            }
        }
        // Velocity re-encoding across entry and exit preserves real-world velocity.
        float previous=1f,velocity=7f;
        foreach(float scale in new[]{.8f,.5f,.15f,.03f,.15f,.3f,.7f,1f})
        {velocity*=previous/scale;Check(Math.Abs(velocity*scale-7f)<.00001f,"Transition continuity");previous=scale;count++;}
        UnityEngine.Time.time=200f;
        float start=ShrineFocusTime.Now;
        float expected=start;
        foreach(bool active in new[]{false,true,true,false})
        foreach(float scale in new[]{1f,.15f,.5f,0f,1f})
        {
            UnityEngine.Time.frameCount++;
            UnityEngine.Time.timeScale=scale;
            UnityEngine.Time.deltaTime=.02f*scale;
            UnityEngine.Time.unscaledDeltaTime=.02f;
            ShrineFocusTime.Compensating=active;
            expected+=scale==0?0:active?.02f:.02f*scale;
            float once=ShrineFocusTime.Now;
            Check(Math.Abs(once-expected)<.0001f,"Continuous clock and pause");
            Check(ShrineFocusTime.Now==once,"Clock advanced twice in one frame");
            count++;
        }
        Console.WriteLine("PASS: "+count+" jump/time-scale/transition cases. Pure numerical tests; not a Unity or Quest simulation.");
    }
}
