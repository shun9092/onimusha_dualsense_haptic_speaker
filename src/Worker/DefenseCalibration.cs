using System.Text.Json;

namespace OnimushaDualSense;

static class DefenseCalibration
{
    public static int Run()
    {
        if (Files.GameRunning()!=false) throw new InvalidOperationException("Close the game for this isolated A/B test.");
        using var mutex=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool created);
        if(!created) throw new InvalidOperationException("Stop the other mod console first.");
        if(Hid.Find().Count!=1) throw new InvalidOperationException("Connect exactly one DualSense/Edge controller.");
        var config=Configuration.Read();var root=Files.Read(Files.At("config.json"));
        PreparedWaves.ReadOnlyCachePath=Path.Combine(root["original_mod"]!.GetValue<string>(),"data","waves");
        var prepared=PreparedWaves.Load();using var samples=prepared.Samples;
        DefenseAnchors.Configure(samples,prepared.Effects);
        var mixer=new Mixer(samples,config.Gain);
        using var hid=new HidRecovery(()=>new Hid(),Files.Log);
        using var output=new RuntimeOutputCoordinator(hid,Files.Log,()=>new Audio(mixer),
            ()=>new BluetoothHaptics(mixer,hid,Files.Log),Hid.Find);
        File.Delete(Files.Data("stop.request"));
        double started=Files.Now;int next=0;
        var schedule=new[]{(At:2.0,Kind:"parry",Label:"A: short friction / parry"),
            (At:5.0,Kind:"deflect",Label:"B: impact and ringing / deflect"),
            (At:10.0,Kind:"parry",Label:"A: short friction / parry"),
            (At:13.0,Kind:"deflect",Label:"B: impact and ringing / deflect")};
        var plays=new List<object>();
        Console.WriteLine("Hold the controller. A then B will play twice. No game events are used.");
        try
        {
            while(Files.Now-started<18 && !File.Exists(Files.Data("stop.request")))
            {
                double now=Files.Now;output.Update(now);
                if(now-started>2 && !output.HasSink) throw new InvalidOperationException("Haptic output unavailable.");
                hid.TrySend(Protocol.Report(),now);
                if(next<schedule.Length && now-started>=schedule[next].At)
                {
                    var test=schedule[next++];mixer.Stop();Console.WriteLine(test.Label);
                    bool played=mixer.Play(DefenseAnchors.Sample(test.Kind),level:DefenseAnchors.OutputLevel(test.Kind),skipLeadingFrames:test.Kind=="deflect"?480:0);
                    if(!played) throw new InvalidOperationException("Calibration waveform could not start.");
                    plays.Add(new{label=test.Label,elapsed=now-started});
                }
                Thread.Sleep(8);
            }
        }
        finally {mixer.Stop();hid.Release();}
        string path=Files.Data("calibration-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json");
        File.WriteAllText(path,JsonSerializer.Serialize(new{version="0.4",config.Gain,DefenseAnchors.DeflectStrength,DefenseAnchors.ParryStrength,plays}));
        Console.WriteLine("A/B TEST FINISHED. Tell us which profile felt like the desired deflect.");
        return 0;
    }
}
