namespace OnimushaDualSense;
static class ParryRollChecks
{
    public static void Run()
    {
        var profile=new float[96000];for(int i=0;i<profile.Length;i+=2)profile[i]=.12f;
        var baseline=new EventParryVoice(profile);var zero=new EventParryVoice(profile);
        var forward=new EventParryVoice(profile);var backward=new EventParryVoice(profile);var reversing=new EventParryVoice(profile);
        double baseEnergy=0,rollEnergy=0,difference=0,signedDifference=0,max=0;
        for(int i=0;i<24000;i++)
        {
            float a=baseline.Next(.5),z=zero.Next(.5,signedTwist:0),b=forward.Next(.5,signedTwist:.25),c=backward.Next(.5,signedTwist:-.25),r=reversing.Next(.5,signedTwist:i<12000?.25:-.25);
            if(a!=z||!float.IsFinite(b)||!float.IsFinite(c)||!float.IsFinite(r))throw new Exception("Rolling neutral compatibility and finite reversal");
            max=Math.Max(max,Math.Abs(b));if(i>4000){baseEnergy+=(double)a*a;rollEnergy+=(double)b*b;difference+=Math.Abs(a-b);signedDifference+=Math.Abs(b-c);}
        }
        double ratio=Math.Sqrt(rollEnergy/baseEnergy);
        if(difference<100||signedDifference<50||ratio<.7||ratio>1.3||max>.25||baseline.Position!=forward.Position)throw new Exception("Rolling texture contrast, energy, signed response or source timing");
        // Observe the return to the original carrier after motion stops. Compare
        // against a no-roll voice at the same continuous source/carrier clock.
        var stopped=new EventParryVoice(profile);var neutral=new EventParryVoice(profile);double residual=0;
        for(int i=0;i<24000;i++){float a=stopped.Next(.5,signedTwist:i<6000?.25:0),b=neutral.Next(.5);if(i>22000)residual+=Math.Abs(a-b);}
        if(residual>.01)throw new Exception("Stopped rotation must not leave an autonomous rolling pattern");
        Files.Save(Files.At("parry-roll-check.json"),new{result="passed",measured_rotation_driven=true,neutral_compatible=true,source_timing_preserved=true,rms_ratio=ratio,peak=max,stopped_residual=residual,controller_output="not_opened"});
    }
}
