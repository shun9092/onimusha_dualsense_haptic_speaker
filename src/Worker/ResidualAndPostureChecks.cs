namespace OnimushaDualSense;
static class ResidualAndPostureChecks
{
    public static void Run()
    {
        static void Check(bool value,string message){if(!value)throw new Exception(message);}
        var source=new float[288000];
        for(int i=0;i<source.Length/2;i++)
        {float v=(float)((i<48000?.3:.001)*Math.Sin(2*Math.PI*210*i/48000));source[i*2]=source[i*2+1]=v;}
        var shape=EventParry.Analyze(source);
        Check(shape.Skip(120000).Where((v,i)=>i%2==0).All(v=>v==0),"Weak audio tail must not become residual haptic hum");
        Check(shape.Take(96000).Where((v,i)=>i%2==0).Any(v=>v>.1),"Actual contact remains tactile");
        UserObservation.SwordReady=true;UserObservation.Gauge=null;
        var f=new PrototypeFrame(1,0,false,true,"","",false,false,false,false,"",0,0,true,-1,null);
        foreach(long bits in new[]{0L,16777216L,33554432L,67108864L,268435456L,131073L})
        {Check(PrototypePolicy.EmberAllowed(f with{ActionBits=bits},true,false),"Posture alone must not suppress sword boost");Check(!PrototypePolicy.EmberAllowed(f with{ActionBits=bits},true,true),"Real effect still takes priority");}
        UserObservation.SwordReady=false;Check(!PrototypePolicy.EmberAllowed(f,true,false),"Sheathed sword still blocks boost");
        UserObservation.Gauge=null;
        double clock=0;var silentSamples=new Dictionary<string,float[]>{{"silent",new float[96000]},{"hit",Enumerable.Range(0,96000).Select(i=>(float)(.1*Math.Sin(i*.1))).ToArray()}};
        var mixer=new Mixer(silentSamples,1,()=>clock);var buffer=new float[1024];mixer.Play("silent");mixer.Fill(buffer,256,clock);
        Check(mixer.Playing&&!mixer.Audible,"Silent source tail must not count as an audible collision");
        mixer.Stop();mixer.Play("hit");mixer.Fill(buffer,256,clock);Check(mixer.Audible,"Actual collision still takes priority");
        var config=new Configuration("",1,true,false);
        var force=Protocol.Feedback([.2f,.2f,.3f,.4f,.4f,.5f,.5f,.6f,.6f,0]);
        Check(force[0]==0x21,"R2-family curve uses resistance rather than oscillation");
        var actual=Bridge.SelectLeftTrigger(config,true,false,5,5,0,Protocol.Off,Protocol.Off,force);
        Check(ReferenceEquals(actual,force),"L2 resistance does not depend on digital pressed-only vibration branch");
    }
}
