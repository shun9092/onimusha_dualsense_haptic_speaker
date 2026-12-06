namespace OnimushaDualSense;
static class SheatheStepChecks
{
    public static void Run(IDictionary<string,float[]> samples,ExtendedEffects effects)
    {
        double clock=Files.Now;var logs=new List<string>();var mixer=new Mixer(samples,1,()=>clock){CatchUpToWallClock=false};
        var queue=new FeedbackQueue(mixer,effects,logs.Add,()=>clock);string step=effects.Available.Values.First(e=>e.Category=="footsteps").Id;
        SheatheRuntime.Cancel();queue.Extended(step,1,1,clock);queue.Dispatch(true,clock);
        if(!mixer.Playing)throw new Exception("Footstep fixture failed");
        UserObservation.WeaponKnown=true;UserObservation.SwordReady=true;UserObservation.OtherWeaponActive=false;UserObservation.Category=0;UserObservation.Action=4;UserObservation.ObservedAt=clock;
        SheatheRuntime.Event("user_sheathe_start",clock);
        queue.Extended(step,2,2,clock+.3);queue.Dispatch(true,clock+.3);
        if(!mixer.Playing||!logs.Any(l=>l.Contains("event=2")))throw new Exception("Footsteps must coexist with sheath");
        mixer.Prototype=new PrototypeSynth();SheatheRuntime.LeaseUntil=clock+1;
        long before=SheatheRuntime.RenderedFrames;var buffer=new float[1024];mixer.Fill(buffer,256,clock);
        if(SheatheRuntime.RenderedFrames<=before||buffer.All(v=>v==0))throw new Exception("Sheath must render while footsteps are active");
        SheatheRuntime.Cancel();queue.Extended(step,3,3,clock+.6);queue.Dispatch(true,clock+.6);
        if(!mixer.Playing)throw new Exception("Footsteps remain after sheath");
        mixer.Stop();UserObservation.SwordReady=false;UserObservation.WeaponKnown=false;
    }
}
