using System.Text.Json.Nodes;

namespace OnimushaDualSense;

// The verified gameplay defense state chooses the tactile family. Monster sound
// IDs only supply timing/source evidence, never the identity of that family.
static class DefenseAnchors
{
    static ExtendedEffects? effects;
    public static double LastParryContact { get; private set; } = double.NegativeInfinity;
    public static void ConfirmParryContact() => LastParryContact=Files.Now;
    public static float DeflectStrength { get; private set; } = 1.20f;
    public static float ParryStrength { get; private set; } = 1.10f;
    public static float OutputLevel(string kind) => UserProfiles.Enabled ? UserProfiles.AnchorLevel : kind is "deflect" or "clash" ? DeflectStrength : kind == "parry" ? ParryStrength : 1;
    public static bool IsClash(string family, string special) => PrototypeHost.ShortDeadHeatContacts && special == "DEAD_HEAT" && (family is "contact" or "parry" or "deflect");
    public static void Configure(IDictionary<string,float[]> samples, ExtendedEffects available)
    {
        effects = available;
        if(UserProfiles.Enabled)
        {
            samples[Sample("guard")]=UserProfiles.Guard;
            samples[Sample("deflect")]=UserProfiles.Deflect;samples[Sample("clash")]=UserProfiles.Clash;
            samples[Sample("parry")]=samples["ext:parry_sound_3991122447#0"];
            samples[Sample("projectile")]=UserProfiles.Projectile;
            foreach(string kind in new[]{"guard","parry","deflect"})
            {
                string id="prototype_"+kind+"_fallback";available.Available[id]=new(id,"defense",11,.08,0,0,0,1,Family:kind);samples["ext:"+id]=samples[Sample(kind)];
            }
            return;
        }
        LastParryContact=double.NegativeInfinity;
        var tuning = Files.Read(Files.At("config.json"));
        DeflectStrength = tuning["deflect_strength"]?.GetValue<float>() ?? 1.20f;
        ParryStrength = tuning["parry_strength"]?.GetValue<float>() ?? 1.10f;
        if (!float.IsFinite(DeflectStrength) || DeflectStrength < .5f || DeflectStrength > 1.5f)
            throw new InvalidDataException("deflect_strength must be 0.5..1.5");
        if (!float.IsFinite(ParryStrength) || ParryStrength < .5f || ParryStrength > 1.5f)
            throw new InvalidDataException("parry_strength must be 0.5..1.5");
        void Add(string kind, string source)
        {
            if (!samples.TryGetValue(source, out var wave)) throw new InvalidDataException("Missing defense anchor: " + source);
            string sample = "proto:anchor:" + kind;
            samples[sample] = wave;
            string id = "prototype_" + kind + "_fallback";
            available.Available[id] = new(id, "defense", 11, .08, 0, 0, 0, 1, Family:kind);
            samples["ext:" + id] = wave;
        }
        Add("deflect", "ext:defense_sound_250823922#0");
        samples[Sample("deflect")]=FeedbackTaste.Deflect(samples[Sample("deflect")]);
        samples["ext:prototype_deflect_fallback"]=samples[Sample("deflect")];
        Add("parry", "ext:parry_sound_3991122447#0");
        // The old parry reference itself had a strong metallic impact. Use an
        // intentionally distinct short friction profile, without changing bits
        // or labels in the player's observed defense state.
        var friction = ParryProfile();
        samples[Sample("parry")] = friction;
        samples["ext:prototype_parry_fallback"] = friction;
        samples[Sample("clash")] = FeedbackTaste.Clash(samples["ext:defense_sound_250823922#0"]);
    }
    internal static float[] ClashProfile(float[] source)
    {
        int onset=0;
        while(onset<source.Length/2 && Math.Max(Math.Abs(source[onset*2]),Math.Abs(source[onset*2+1]))<.02f) onset++;
        int start=Math.Max(0,onset-48),frames=Math.Min(3840,source.Length/2-start); // <=80 ms
        var result=new float[frames*2];
        for(int i=0;i<frames;i++)
        {
            float envelope=Math.Min(1,i/48f)*Math.Min(1,(frames-1-i)/384f);
            result[i*2]=source[(start+i)*2]*envelope;
            result[i*2+1]=source[(start+i)*2+1]*envelope;
        }
        return result;
    }
    internal static float[] ParryProfile()
    {
        const int frames = 11520; // 240 ms; no long metallic impact/ringing tail.
        var wave = new float[frames * 2];
        for (int i=0;i<frames;i++)
        {
            double t=i/48000.0;
            double envelope=Math.Min(1,t/.007)*Math.Min(1,(.24-t)/.045)*FeedbackTaste.ParryEnvelope(t);
            double grain=(.6*Math.Sin(2*Math.PI*210*t)+.25*Math.Sin(2*Math.PI*285*t)+.15*Math.Sin(2*Math.PI*330*t))
                *(.75+.25*Math.Sin(2*Math.PI*32*t));
            float value=(float)(envelope*(.12*grain+.02*Math.Sin(2*Math.PI*100*t)*Math.Exp(-t/.025)));
            wave[i*2]=wave[i*2+1]=value;
        }
        return wave;
    }
    public static bool IsDefenseEvent(string id) => effects?.Available.TryGetValue(id, out var e) == true
        && e.Kind is "contact" or "guard" or "parry" or "deflect";
    public static string? Resolve(string sourceFamily, string? eventDefense, string stateDefense, bool specialCut)
    {
        if (specialCut || sourceFamily is not ("contact" or "guard" or "parry" or "deflect")) return null;
        // Explicit non-defense metadata must never borrow a later state.
        string observed = eventDefense ?? stateDefense;
        return observed is "parry" or "deflect" || UserProfiles.Enabled && observed=="guard" ? observed : null;
    }
    public static string Sample(string kind) => "proto:anchor:" + kind;
}

sealed class DefenseFallback
{
    long lastHook;
    readonly Queue<(string Kind, long Sequence, long Frame, double Due)> pending = new();
    double lastPrimary = double.NegativeInfinity;
    double lastFallback = double.NegativeInfinity;
    public void ObservePrimary(double now) => lastPrimary = now;
    public void Read(JsonNode state, double now, double fileAge)
    {
        foreach (var ev in state["hook_events"]?.AsArray() ?? [])
        {
            long sequence=ev!["seq"]!.GetValue<long>();
            if (sequence <= lastHook) continue;
            lastHook=sequence;
            string name=ev["name"]?.ToString() ?? "";
            if (name is not ("confirmed_defense:parry" or "confirmed_defense:deflect")) continue;
            double age=fileAge + Math.Max(0,state["clock"]!.GetValue<double>()-ev["clock"]!.GetValue<double>());
            if (age >= .2) continue;
            pending.Enqueue((name.Split(':')[1],sequence,ev["frame"]!.GetValue<long>(),now+.025));
        }
    }
    public (string Kind,long Sequence,long Frame)? Take(double now, bool allowed)
    {
        if (!allowed) { pending.Clear(); return null; }
        while (pending.TryPeek(out var p) && now>=p.Due)
        {
            pending.Dequeue();
            if (now-p.Due>.15 || now-lastPrimary<.15 || now-lastFallback<.15) continue;
            lastFallback=now;
            return (p.Kind,p.Sequence,p.Frame);
        }
        return null;
    }
}
