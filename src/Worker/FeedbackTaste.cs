namespace OnimushaDualSense;

// v0.6 taste changes. Timing-based envelopes are not blade contact geometry.
static class FeedbackTaste
{
    public static double ParryEnvelope(double t)=>.12+.88*Math.Exp(-Math.Max(0,t)/.55);
    static double Seed(long x)
    {
        uint n=unchecked((uint)x*747796405u+2891336453u);n=((n>>((int)(n>>28)+4))^n)*277803737u;
        return ((n>>22)^n)/(double)uint.MaxValue;
    }
    public static double Roughness(double t)
    {
        t=Math.Max(0,t);long cell=(long)Math.Floor(t/.14);double age=t-cell*.14;
        return (.2+.8*Seed(cell+19))*Math.Exp(-age/(.012+.025*Seed(cell+83)));
    }
    public static double Ember(double t)
    {
        if(t<0)return 0;long cell=(long)Math.Floor(t/.22);double age=t-cell*.22;
        double r=Seed(cell+7919);if(r<.38)return 0;
        double delay=.018+.09*Seed(cell+20011);double a=age-delay;if(a<0)return 0;
        double env=(1-Math.Exp(-a/.0015))*Math.Exp(-a/(.014+.016*r));
        return .095*(.35+.65*r)*env*(.72*Math.Sin(2*Math.PI*145*a)+.28*Math.Sin(2*Math.PI*275*a));
    }
    public static int Onset(float[] source)
    {
        int i=0;while(i<source.Length/2&&Math.Max(Math.Abs(source[2*i]),Math.Abs(source[2*i+1]))<.02f)i++;return i;
    }
    public static float[] Deflect(float[] source)
    {
        var a=(float[])source.Clone();int onset=Onset(source);
        for(int i=onset;i<a.Length/2;i++)
        {
            float boost=(float)(1+.08*Math.Exp(-(i-onset)/48000.0/.025));a[2*i]*=boost;a[2*i+1]*=boost;
        }
        return a;
    }
    public static float[] Clash(float[] source)
    {
        int start=Math.Max(0,Onset(source)-48),frames=8640;var a=new float[frames*2];
        for(int i=0;i<frames;i++)
        {
            double t=i/48000.0;float env=Math.Min(1,i/48f)*Math.Min(1,(frames-1-i)/720f);
            float ring=(float)(.045*(1-Math.Exp(-t/.001))*Math.Exp(-t/.045)*(.75*Math.Sin(2*Math.PI*235*t)+.25*Math.Sin(2*Math.PI*355*t)));
            float sourceEnv=(float)Math.Exp(-Math.Max(0,t-.045)/.045);
            for(int c=0;c<2;c++)a[2*i+c]=env*((2*(start+i)+c<source.Length?source[2*(start+i)+c]*sourceEnv:0)+ring);
        }
        return a;
    }
    public static float[] Preview(string mode,double seconds)
    {
        int frames=(int)(seconds*48000);var a=new float[frames*2];var synth=new PrototypeSynth();
        synth.Set(new(mode,0,.5f,double.NegativeInfinity,seconds+1,3.3f));
        for(int i=0;i<frames;i+=256)
        {
            int n=Math.Min(256,frames-i);var b=new float[4*n];synth.Mix(b,n,i/48000.0);
            for(int j=0;j<n;j++){a[2*(i+j)]=b[4*j+2];a[2*(i+j)+1]=b[4*j+3];}
        }
        return a;
    }
}
