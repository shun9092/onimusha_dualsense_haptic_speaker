namespace OnimushaDualSense;

// The existing GitHub cache retains source timing/variants and audio-derived dynamics.
// Convert its parry material into envelope/brightness data on the control thread.
// Only the continuous carrier is synthesized in the audio callback.
static class EventParry
{
    public const string Prefix="user:parry:";
    public static string Ensure(IDictionary<string,float[]> samples,string source)
    {
        string key=Prefix+source;
        if(!samples.ContainsKey(key))samples[key]=Analyze(samples[source]);
        return key;
    }
    public static float[] Analyze(float[] source)
    {
        if(source.Length==0||source.Length%2!=0||source.Length>96000*8||source.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("Parry source");
        var result=new float[source.Length];double energy=0,rough=0,last=0;
        for(int i=0;i<source.Length/2;i++)
        {
            double x=(source[i*2]+source[i*2+1])*.5,square=x*x;
            energy+=(square-energy)*(square>energy?.014:.002);
            rough+=(Math.Abs(x-last)-rough)*.003;last=x;
            double rms=Math.Sqrt(Math.Max(0,energy));
            double gate=Math.Clamp((rms-.0004)/.0016,0,1);
            result[i*2]=(float)(.31*Math.Min(1,Math.Pow(rms/.30,.72))*gate);
            result[i*2+1]=(float)Math.Clamp(rough/(rms+1e-8)*4,0,1);
        }
        double peak=0;for(int i=0;i<result.Length;i+=2)peak=Math.Max(peak,result[i]);
        double floor=Math.Max(.004,peak*.10),full=Math.Max(.012,peak*.20);
        for(int i=0;i<result.Length;i+=2)
        {
            double gate=Math.Clamp((result[i]-floor)/(full-floor),0,1);gate=gate*gate*(3-2*gate);
            result[i]*=(float)gate;
        }
        // Preserve the exact leading silence; don't manufacture contact before the source.
        int first=0;while(first<source.Length/2&&Math.Max(Math.Abs(source[first*2]),Math.Abs(source[first*2+1]))<.00001)first++;
        for(int i=0;i<first;i++)result[i*2]=0;
        int fade=Math.Min(720,source.Length/2);for(int i=0;i<fade;i++)result[(source.Length/2-fade+i)*2]*=(fade-1-i)/(float)Math.Max(1,fade-1);
        return result;
    }
}
sealed class EventParryVoice(float[] profile)
{
    public double Position;
    double phase,rate=1,age,spatialPan,turn,vertical,twist,rollSpeed,rollBlend,rollPhase;
    public (float Left,float Right) SpatialWeights(double target)
    {spatialPan=ParryContrast.Step(spatialPan,ParryContrast.Pan(target));return ((float)Math.Sqrt(1-spatialPan),(float)Math.Sqrt(1+spatialPan));}
    int release=-1;
    public bool Finished=>Position>=profile.Length/2||release==0||age>=32;
    public void Release(){if(release<0)release=768;}
    public float Next(double requestedRate,double rotation=0,double verticalMotion=0,double signedTwist=0)
    {
        if(Finished)return 0;
        rate+=(Math.Clamp(double.IsFinite(requestedRate)?requestedRate:1,0,2)-rate)*.003;
        int a=(int)Position,b=Math.Min(a+1,profile.Length/2-1);double u=Position-a;
        double env=profile[a*2]+(profile[b*2]-profile[a*2])*u;
        double bright=profile[a*2+1]+(profile[b*2+1]-profile[a*2+1])*u;
        turn+=(Math.Clamp(double.IsFinite(rotation)?rotation:0,0,1)-turn)*.001;
        vertical+=(Math.Clamp(ParryContrast.Axis(verticalMotion),-1,1)-vertical)*.001;
        twist+=(Math.Clamp(ParryContrast.Axis(signedTwist),-1,1)-twist)*.001;
        phase+=2*Math.PI*(205+28*bright+8*turn+42*vertical)/48000;
        double scrape=(1-Math.Min(1,rate))*(.10*Math.Sin(phase*1.79)+.06*Math.Sin(phase*2.37));
        double baseCarrier=(.82-.04*turn)*Math.Sin(phase)+(.13+.02*turn)*Math.Sin(phase*1.35)+(.05+.02*turn)*Math.Sin(phase*1.62)+scrape+.07*twist*Math.Sin(phase*1.93);
        // Integrate the measured signed rotation proxy, rather than running an
        // independent timed left/right pattern. Source envelope and clock remain intact.
        rollSpeed+=(Math.Clamp(double.IsFinite(signedTwist)?signedTwist:0,-1,1)-rollSpeed)*.001;
        rollBlend+=(Math.Tanh(Math.Max(0,Math.Abs(rollSpeed)-.025)*4)-rollBlend)*.0007;
        rollPhase+=rollSpeed*10/48000;
        double share=.45*rollBlend;
        double rolling=(.82+.18*Math.Cos(rollPhase*6))*(.70*Math.Sin(phase*.82+rollPhase*2)+.30*Math.Sin(phase*1.24-rollPhase*2));
        double normalization=Math.Sqrt((1-share)*(1-share)+share*share);
        double value=env*((1-share)*baseCarrier+share*rolling)/normalization;
        if(release>=0)value*=release--/768.0;
        Position+=rate;age+=1/48000.0;return (float)value;
    }
}
