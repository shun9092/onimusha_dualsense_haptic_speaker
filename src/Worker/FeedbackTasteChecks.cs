namespace OnimushaDualSense;
static class FeedbackTasteChecks
{
    public static void Run()
    {
        static void Check(bool b,string name){if(!b)throw new Exception("v0.6: "+name);}
        var f=new PrototypeFrame(1,0,false,true,"", "",false,false,false,false,"",0,1,true,-1,null,0);
        var policy=new PrototypePolicy();
        Check(policy.Update(f,true,0).Mode=="BOOST:EMBER","confirmed boost does not require an edge or slow request");
        Check(!policy.Update(f,true,1,false,true).Owns,"other effects suppress embers");
        Check(policy.Update(f,true,2).Mode=="BOOST:EMBER","embers resume after another effect");
        Check(!policy.Update(f with{Boost=false},true,3).Owns,"boost exit stops embers");
        Check(!policy.Update(f with{Boost=null},true,4).Owns,"unknown boost does not start embers");
        Check(!policy.Update(f with{Paused=true},true,5).Owns,"pause stops embers");
        Check(!policy.Update(f with{PauseKnown=false},true,6).Owns,"unknown pause stops embers");
        Check(!policy.Update(f,false,7).Owns,"stale/focus gate stops embers");
        foreach(long bits in new[]{268435456L,134217728L,16777216L,33554432L,67108864L,536870912L,524288L})
            Check(!PrototypePolicy.EmberAllowed(f with{ActionBits=bits},true,false),"defense/special ownership");
        Check(!new PrototypeDecision("BOOST:EMBER","test",false,true).ReplacesBase,"embers never erase base feedback");
        var parry=FeedbackTaste.Preview("PARRY:FRICTION",2);
        double Energy(double a,double b)=>parry.Skip((int)(a*96000)).Take((int)((b-a)*96000)).Average(v=>(double)v*v);
        Check(Energy(.05,.25)>Energy(.55,.8)*2 && Energy(.55,.8)>Energy(1.4,1.7)*2,"parry strong-medium-weak envelope");
        var fire=FeedbackTaste.Preview("BOOST:EMBER",3);
        Check(fire.Any(v=>Math.Abs(v)>.005)&&fire.Count(v=>Math.Abs(v)>.003)<fire.Length/2,"sparse tactile crackles");
        var synth=new PrototypeSynth();synth.Set(new("BOOST:EMBER",0,.5f,double.NegativeInfinity,10));var buf=new float[1024];synth.Mix(buf,256,.05,true);
        Check(buf.All(v=>v==0),"audio callback blocks concurrent ember output");
        synth.Set(new("off",0,.5f,double.NegativeInfinity,10));synth.Mix(buf,256,.1);
        Check(buf.All(v=>v==0),"no ember release tail overlaps another effect");
        synth.Set(new("BOOST:EMBER",0,.5f,double.NegativeInfinity,0));synth.Mix(buf,256,1);
        Check(buf.All(v=>v==0),"ember output lease");
        using var samples=new SampleStore();samples["other"]=Enumerable.Repeat(.12f,2400).ToArray();var mixer=new Mixer(samples,1);mixer.Prototype=synth;
        synth.Set(new("BOOST:EMBER",0,.5f,double.NegativeInfinity,10));mixer.Play("other");mixer.Fill(buf,256,.01);
        Check(Enumerable.Range(0,256).All(i=>buf[i*4+2]==.12f&&buf[i*4+3]==.12f),"mixer preserves foreign voice without adding embers");
        Check(FeedbackTaste.Preview("BLADE_LOCK:CONST",3).All(float.IsFinite),"rough blade waveform finite");
    }
}
