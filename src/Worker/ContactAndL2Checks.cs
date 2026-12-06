namespace OnimushaDualSense;
static class ContactAndL2Checks
{
    public static void Run(IDictionary<string,float[]> samples)
    {
        static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
        var delayed=new float[48000];delayed[24000]=delayed[24001]=.3f;samples["test:late_guard_sound"]=delayed;
        var id=UserImpact.Prepare(samples,"test:late_guard_sound","guard");var guard=samples[id];
        Check(UserImpact.Onset(guard)<=48,"Guard must not wait for late ring audio");
        for(int ms=10;ms<120;ms+=10)
        {double e=0;for(int i=ms*48;i<(ms+10)*48;i++)e+=guard[i*2]*guard[i*2];Check(e/480>1e-6,"Guard impact-to-ring gap");}
        var report=new byte[64];report[0]=1;report[5]=96;
        Check(LeftTriggerInput.Decode(report,out int l2)&&l2==96,"USB L2 input offset");
        report[5]=0;report[6]=200;Check(LeftTriggerInput.Decode(report,out l2)&&l2==0,"R2 must not arm L2 vibration");
        report[0]=0x31;Check(!LeftTriggerInput.Decode(report,out _),"Unknown packet cannot arm vibration");
        double impactEnergy=0,bEnergy=0;int start=Math.Max(0,UserImpact.Onset(UserProfiles.Deflect));
        for(int i=0;i<2400;i++){impactEnergy+=UserProfiles.Guard[i*2]*UserProfiles.Guard[i*2];bEnergy+=UserProfiles.Deflect[(start+i)*2]*UserProfiles.Deflect[(start+i)*2];}
        Check(impactEnergy>bEnergy*.85,"Guard preserves tested B initial impact");
        var config=new Configuration("",1,true,false);
        var resistance=Protocol.Feedback([.15f,.2f,.25f,.3f,.35f,.4f,.45f,.5f,.55f,.6f],.65f);
        var pulse=Protocol.Vibration([.5f,.5f,.5f,.5f,.5f,.5f,.5f,.5f,.5f,.5f],.55f,1);
        Check(LeftTriggerInput.NextHeld(false,32)&&LeftTriggerInput.NextHeld(true,20)&&!LeftTriggerInput.NextHeld(true,16),"L2 threshold hysteresis prevents chatter");
        Check(resistance[0]==0x21&&pulse[0]==0x26,"L2 passive resistance is separate from vibration");
        Check(ReferenceEquals(Bridge.SelectLeftTrigger(config,true,false,5,5,0,Protocol.Off,pulse,resistance),resistance),"L2 idle resistance restored");
        Check(ReferenceEquals(Bridge.SelectLeftTrigger(config,true,false,5,5,6,Protocol.Off,pulse,resistance),pulse),"Soul absorption pulse retained");
        Check(ReferenceEquals(Bridge.SelectLeftTrigger(config,true,true,5,5,6,pulse,pulse,resistance),pulse),"Native L2 owns trigger");
        Check(ReferenceEquals(Bridge.SelectLeftTrigger(config,false,false,5,5,0,Protocol.Off,pulse,resistance),Protocol.Off),"Menu L2 release");
        var frame=new PrototypeFrame(1,0,false,true,"","",false,false,false,false,"",0,0,true,-1,null);
        UserObservation.SwordReady=true;UserObservation.Gauge=null;
        Check(PrototypePolicy.EmberAllowed(frame,true,false),"Confirmed boost and sword allow fixed strength without ratio");
        UserObservation.Gauge=0;Check(!PrototypePolicy.EmberAllowed(frame,true,false),"Measured empty gauge stops ember");
        UserObservation.Gauge=null;UserObservation.SwordReady=false;Check(!PrototypePolicy.EmberAllowed(frame,true,false),"Sheath still stops ember");
        UserObservation.SwordReady=true;Check(!PrototypePolicy.EmberAllowed(frame with{Boost=false},true,false),"Inactive boost stays silent");
        var full=new UserSynth();var fallback=new UserSynth();double fullEnergy=0,fallbackEnergy=0;
        var normal=new SynthCommand("BOOST:EMBER",0,1,0,10,1,1,1,true);
        for(int i=0;i<24;i++)
        {
            var a=new float[1024];var b=new float[1024];full.Mix(a,256,i*256/48000.0,normal,false);fallback.Mix(b,256,i*256/48000.0,normal with{Gauge=-1},false);
            fullEnergy+=a.Sum(v=>(double)v*v);fallbackEnergy+=b.Sum(v=>(double)v*v);
        }
        Check(fullEnergy>0&&Math.Abs(fallbackEnergy/fullEnergy-.55*.55)<.00001,"Unknown ratio uses disclosed fixed gain, not silence or fake gauge");
        UserObservation.SwordReady=false;UserObservation.Gauge=null;
    }
}
