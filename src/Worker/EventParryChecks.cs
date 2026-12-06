namespace OnimushaDualSense;
static class EventParryChecks
{
    public static void Run(IDictionary<string,float[]> samples,ExtendedEffects effects)
    {
        static void Check(bool value,string message){if(!value)throw new Exception(message);}
        var source=new float[48000*2*3];
        for(int i=4800;i<source.Length/2;i++)
        {
            double t=i/48000.0,amp=t<1?.06:t<2?.30:.12;
            source[i*2]=source[i*2+1]=(float)(amp*Math.Sin(2*Math.PI*210*t));
        }
        var profile=EventParry.Analyze(source);
        Check(profile.Length==source.Length&&profile.Take(9600).All(v=>v==0),"Source length/leading silence preserved");
        Check(profile[72000*2]>profile[24000*2]*2,"Source strength variation preserved");
        var voice=new EventParryVoice(profile);double lateEnergy=0;
        for(int i=0;i<120000;i++){float v=voice.Next(1);if(i>96000)lateEnergy+=v*v;}
        Check(lateEnergy>1&&!voice.Finished,"No fixed 1.5 second extinction");
        voice.Release();for(int i=0;i<769;i++)voice.Next(1);Check(voice.Finished,"Explicit stop fades out within 16ms");
        var normal=new EventParryVoice(profile);var slow=new EventParryVoice(profile);
        for(int i=0;i<48000;i++){normal.Next(1);slow.Next(.25);}
        Check(slow.Position<normal.Position*.28,"Slow source progress with independent carrier");
        double clock=0;var mixer=new Mixer(samples,Configuration.Read().Gain,()=>clock){CatchUpToWallClock=false};
        var logs=new List<string>();var queue=new FeedbackQueue(mixer,effects,logs.Add,()=>clock);
        string id=effects.Available.Values.First(e=>e.Kind=="parry"&&!e.Id.StartsWith("prototype_")).Id;
        queue.SetDefense("parry",clock);queue.Extended(id,1,1,clock,defenseKind:"parry");queue.Dispatch(true,clock);
        Check(mixer.Playing,"Source event starts parry without synthetic policy");
        queue.SetDefense("none",.02);Check(mixer.Playing,"Brief none does not discard source parry");
        queue.StopParry(id);var buffer=new float[1024];for(int i=0;i<4;i++)mixer.Fill(buffer,256);
        Check(!mixer.Playing&&buffer.All(v=>v==0),"Original owner stop reaches custom carrier");
        clock=1;queue.SetDefense("parry",clock);queue.Extended(id,2,2,clock,defenseKind:"parry");queue.Dispatch(true,clock);
        queue.SetDefense("guard",clock+.02);for(int i=0;i<4;i++)mixer.Fill(buffer,256);
        Check(!mixer.Playing,"Alternative defense ends custom parry");
        clock=1.4;queue.Clear();queue.SetDefense("parry",clock);queue.Extended(id,12,12,clock,defenseKind:"parry");queue.Dispatch(true,clock);
        queue.SetDefense("none",clock+.02);queue.Dispatch(true,clock+.10);Check(mixer.Playing,"Brief state gap keeps parry");
        queue.Dispatch(true,clock+.20);for(int i=0;i<4;i++)mixer.Fill(buffer,256);
        Check(!mixer.Playing,"Sustained defense exit ends residual parry without waiting for enemy event");
        clock=1.8;queue.Clear();logs.Clear();queue.SetDefense("unknown",clock);
        string uncertain=effects.Available.Values.First(e=>e.Kind=="guard"&&e.Id!="guard"&&!e.Id.StartsWith("prototype_")).Id;
        queue.Extended(uncertain,4,4,clock);queue.Dispatch(true,clock);queue.SetDefense("parry",clock+.03);
        Check(logs.Any(x=>x.Contains("promoted=true")&&x.Contains(EventParry.Prefix)),"Late confirmed parry promotion uses custom carrier");queue.Clear();
        Check(UserProfiles.Guard.Length<UserProfiles.Deflect.Length&&UserProfiles.Projectile.Length<UserProfiles.Guard.Length,"Contact family durations distinct");
        var delayed=new float[48000];delayed[12000]=.2f;delayed[12001]=.2f;samples["test:delayed_contact"]=delayed;
        string aligned=UserImpact.Prepare(samples,"test:delayed_contact","deflect");
        Check(samples[aligned].Take(12000).All(v=>v==0),"Original leading silence preserved for impact");
        Check(Math.Abs(UserImpact.Onset(samples[aligned])-6000)<=48,"Impact onset follows source");
        // A dedicated upstream technique flag is required; never guess from a monster's sound ID.
        string deflect=effects.Available.Values.First(e=>e.Kind=="deflect").Id;
        clock=2;logs.Clear();queue.Clear();queue.SetDefense("deflect",clock);
        queue.Extended(deflect,3,3,clock,technique:"projectile_deflect",defenseKind:"deflect");queue.Dispatch(true,clock);
        Check(logs.Any(x=>x.Contains("sample="+UserImpact.Prefix+"projectile:")),"Explicit projectile routing");
    }
}
