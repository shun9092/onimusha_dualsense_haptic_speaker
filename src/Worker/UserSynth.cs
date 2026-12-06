namespace OnimushaDualSense;
sealed class UserSynth
{
    string mode="off";double origin=double.NaN,rate=1;
    long cursor;int sparkCycle;
    public void Mix(float[] output,int frames,double now,SynthCommand c,bool foreign)
    {
        SheatheRuntime.Mix(output,frames,now);
        foreign|=SheatheRuntime.Active;
        string wanted=now>c.LeaseUntil||c.Mode=="BOOST:EMBER"&&(foreign||!c.SwordReady||c.Gauge==0)?"off":c.Mode;
        if(mode!=wanted||origin!=c.Since)
        {mode=wanted;origin=c.Since;cursor=0;if(mode=="BOOST:EMBER")sparkCycle=(sparkCycle+1)%8;}
        if(mode=="off")return;
        for(int i=0;i<frames;i++)
        {
            if(now+i/48000.0>c.LeaseUntil)continue;
            double value=0;rate+=(Math.Clamp(c.Rate,0,2)-rate)*.003;
            if(mode=="BLADE_LOCK:CONST")
            {
                var a=UserProfiles.Blade;int index=(int)(cursor%(a.Length/2));
                output[i*4+2]+=a[index*2]*c.Gain;output[i*4+3]+=a[index*2+1]*c.Gain;cursor++;continue;
            }
            else if(mode=="BLADE_LOCK:ADJUST")
                value=.2*Math.Exp(-cursor/48000.0/.18)*Math.Sin(2*Math.PI*185*cursor/48000.0);
            else if(mode=="BOOST:EMBER")
            {
                var a=UserProfiles.Sparks[sparkCycle];
                if(cursor>=a.Length/2){cursor=0;sparkCycle=(sparkCycle+1)%UserProfiles.Sparks.Length;a=UserProfiles.Sparks[sparkCycle];}
                value=a[cursor*2]*(c.Gauge<0?.55:.2+.8*Math.Clamp(c.Gauge,0,1));
            }
            value*=c.Gain;output[i*4+2]+=(float)value;output[i*4+3]+=(float)value;cursor++;
        }
    }
}
