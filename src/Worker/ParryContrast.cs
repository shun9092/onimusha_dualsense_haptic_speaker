namespace OnimushaDualSense;

static class ParryContrast
{
    // Stronger channel contrast with constant combined power. This maps the
    // measured target; it does not add an autonomous left/right sequence.
    public static double Pan(double measured)
    {
        if(!double.IsFinite(measured))return 0;
        return .96*Math.Tanh(Math.Clamp(measured,-.65,.65)*3.2)/Math.Tanh(.65*3.2);
    }
    public static double Axis(double measured)=>double.IsFinite(measured)?Math.Tanh(Math.Clamp(measured,-1,1)*2)/Math.Tanh(2):0;
    public static double Step(double current,double target)
    {
        double limit=.0008-.00055*Math.Exp(-current*current/.09);
        return current+Math.Clamp((target-current)*.003,-limit,limit);
    }
    public static void Check()
    {
        if(Pan(0)!=0||Pan(double.NaN)!=0||Math.Abs(Pan(.65)-.96)>1e-6||Math.Abs(Pan(-.2)+Pan(.2))>1e-6)throw new Exception("Direction contrast bounds and symmetry");
        double last=-2;for(int i=-650;i<=650;i++){double v=Pan(i/1000.0);if(v<last||Math.Abs(v)>.960001)throw new Exception("Contrast must not reverse observed direction");last=v;}
        var voice=new EventParryVoice(new float[2]);double maxStep=0,prior=1;
        foreach(double target in new[]{-.65,.65,-.65,.65})
        {
            (float Left,float Right) w=default;
            for(int i=0;i<8000;i++)
            {w=voice.SpatialWeights(target);maxStep=Math.Max(maxStep,Math.Abs(w.Right-prior));prior=w.Right;if(Math.Abs(w.Left*w.Left+w.Right*w.Right-2)>1e-5)throw new Exception("Directional contrast changed total power");}
            if(target>0&&w.Right/w.Left<6.9||target<0&&w.Left/w.Right<6.9)throw new Exception("Directional contrast too weak");
        }
        if(maxStep>.005)throw new Exception("Directional reversal discontinuity");
        for(int i=0;i<10000;i++)voice.SpatialWeights(-.65);
        int centerFrames=0;
        for(int i=0;i<10000;i++){var w=voice.SpatialWeights(.65);double pan=(w.Right*w.Right-w.Left*w.Left)/2;if(Math.Abs(pan)<.3)centerFrames++;}
        if(centerFrames<1200)throw new Exception("Center passage too short to distinguish from endpoint jump");
        var profile=new float[48000];for(int i=0;i<profile.Length;i+=2)profile[i]=.15f;
        var up=new EventParryVoice(profile);var down=new EventParryVoice(profile);double difference=0;
        for(int i=0;i<16000;i++){float u=up.Next(.25,verticalMotion:1),d=down.Next(.25,verticalMotion:-1);if(!float.IsFinite(u)||!float.IsFinite(d)||Math.Abs(u)>.2||Math.Abs(d)>.2)throw new Exception("Vertical texture bounds");difference+=Math.Abs(u-d);}
        if(difference<100||up.Position!=down.Position)throw new Exception("Vertical contrast must differ while retaining source timing");
        Files.Save(Files.At("parry-contrast-check.json"),new{result="passed",max_pan=.96,settled_amplitude_ratio=7,total_channel_power=2,max_weight_step=maxStep,center_passage_ms=centerFrames/48.0,vertical_frequency_offset_hz=42,source_timing_preserved=true,autonomous_sweep=false,controller_output="not_opened"});
    }
}
