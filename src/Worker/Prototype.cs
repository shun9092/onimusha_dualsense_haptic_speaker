using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OnimushaDualSense;

static class PrototypeHost
{
    internal static bool Enabled;
    internal static bool PlayMode;
    internal static bool DurationAllowed(double seconds,bool play)=>play||seconds<300;
    internal static string CurrentSpecialKind = "";
    internal static bool ShortDeadHeatContacts = true, BladeLockFriction = true;
    internal static bool BoostEmbers=true;
    public static int Run(string[] args)
    {
        PlayMode=args.Contains("--play");Files.ReducedLogging=PlayMode;SupervisedWorker.Configure(args);
        var root = Files.Read(Files.At("config.json"));
        int nativeModeArg=Array.IndexOf(args,"--native-haptics");
        OriginalHaptics.Mode=nativeModeArg>=0 ? args.ElementAtOrDefault(nativeModeArg+1) ?? "invalid" : root["native_haptics_mode"]?.ToString() ?? "hybrid";
        ShortDeadHeatContacts=root["short_deadheat_contacts"]?.GetValue<bool>() ?? true;
        BladeLockFriction=root["blade_lock_friction"]?.GetValue<bool>() ?? true;
        BoostEmbers=root["boost_embers"]?.GetValue<bool>() ?? true;
        string original = root["original_mod"]?.GetValue<string>() ?? throw new InvalidDataException("original_mod is required");
        PreparedWaves.ReadOnlyCachePath = Automation.Arg(args,"--wave-cache") ?? Path.Combine(original, "data", "waves");
        if (!File.Exists(Path.Combine(PreparedWaves.ReadOnlyCachePath, "index.json"))) throw new InvalidDataException("Run the original mod setup first");
        if (Files.GameRunning() != true) throw new InvalidOperationException("Steam에서 게임을 먼저 실행하세요. 기존 Start-Mod 콘솔은 실행하지 마세요.");
        UserProfiles.Load();
        Console.WriteLine(SheatheRuntime.Enabled?"납도 자동 재생: 검증된 이벤트 연결 사용":"납도 자동 재생: 신호 확인 전 비활성. 이번 기록에서 납도 음원·무기 상태와 기염 타이머를 확인합니다.");
        Enabled = true;
        Console.WriteLine(args.Contains("--engine-speaker")?"엔진 스피커 통합 시험 v3.22.0: 게임 엔진 선택 유지 · 기존 승인 햅틱 유지.":args.Contains("--speaker")?"USB 스피커 통합 테스트 v3.21.2: PS5 원음 이벤트 대응 · 기존 승인 햅틱 유지.":PlayMode?"플레이 모드 v3.20.0: 상세 진단 기록을 끄고 종료할 때까지 실행합니다.":"인게임 통합 테스트 v3.20.0: 패링 접촉 좌표 후보 수집·화면 방향 체험. 일격 승인 강도 유지.");
        Console.WriteLine("기존 Start-Mod, 다른 시제품, 비교 도구는 종료하세요. 동작 순서를 외울 필요는 없습니다.");
        int result = Bridge.Run(args);
        Console.WriteLine("프로그램을 종료하고 진동을 중지했습니다.");
        return result;
    }
}

record PrototypeFrame(long Sequence, double Elapsed, bool Paused, bool PauseKnown, string Kind, string Phase,
    bool Present, bool Finished, bool Canceled, bool Initialized, string Object, int Category, int Action,
    bool? Boost, int SlowRequest, JsonNode? Directions, long ActionBits = 0)
{
    internal static PrototypeFrame Read(JsonNode state)
    {
        var sample = ProbeSampleBatch.Latest(state) ?? throw new InvalidDataException("No complete probe samples yet");
        return ReadSample(state, sample);
    }
    internal static PrototypeFrame ReadSample(JsonNode state, JsonNode sample)
    {
        var g = sample["grapple_lifecycle"];
        string Name(string field) => g?["fixed_types"]?[field]?["names"]?.AsArray().FirstOrDefault()?.ToString() ?? "";
        var flags = g?["flags"];
        var pause = state["pause_observation"] ?? sample["pause_observation"];
        var boost = sample["targets"]?["<SoulBoostSupporter>k__BackingField"]?["values"];
        return new(sample["seq"]!.GetValue<long>(), sample["elapsed"]!.GetValue<double>(),
            pause?["is_paused"]?.GetValue<bool>() == true, pause?["available"]?.GetValue<bool>() == true,
            Name("<GrappleType>k__BackingField"), Name("<Phase>k__BackingField"),
            g?["present"]?.GetValue<bool>() == true, flags?["<IsFinish>k__BackingField"]?.GetValue<bool>() == true,
            flags?["<IsCanceled>k__BackingField"]?.GetValue<bool>() == true,
            flags?["<IsUpdatedAfterSetup>k__BackingField"]?.GetValue<bool>() == true,
            g?["address"]?.ToString() ?? "", sample["action_ids"]?["base"]?["_Category"]?.GetValue<int>() ?? -1,
            sample["action_ids"]?["base"]?["_Index"]?.GetValue<int>() ?? -1,
            boost?["app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField"]?.GetValue<bool>(),
            boost?["app.cPlayerSoulBoostSupporter._SlowRequestID"]?.GetValue<int>() ?? -1,
            sample["direction_candidates"]?.DeepClone(),sample["action_bits"]?.GetValue<long>() ?? 0);
    }
}

record PrototypeDecision(string Mode, string Reason, bool BoostPulse, bool Owns)
{
    public bool ReplacesBase => Owns && Mode is not ("off" or "BOOST:EMBER");
}
sealed class PrototypePolicy
{
    bool? previousBoost;
    string episodeKind = "", key = "";
    double episodeStart;
    bool parryLatched;
    double parrySince;
    public double ParryOrigin=>parrySince;
    public static bool EmberAllowed(PrototypeFrame f,bool allowed,bool busy) => PrototypeHost.BoostEmbers && allowed && f.PauseKnown && !f.Paused && f.Boost==true && !busy
        && (UserProfiles.Enabled || (f.ActionBits & (268435456L|134217728L|16777216L|33554432L|67108864L|536870912L|524288L))==0)
        && (!UserProfiles.Enabled || UserObservation.SwordReady && (UserObservation.Gauge==null || UserObservation.Gauge>0))
        && (UserProfiles.Enabled || !(f.Present&&f.Initialized&&!f.Finished&&!f.Canceled&&f.Kind is "BLADE_LOCK" or "DEAD_HEAT"));
    public PrototypeDecision Update(PrototypeFrame f, bool allowed, double now, bool parryContactConfirmed=false,bool otherEffectActive=false)
    {
        bool boost = previousBoost == false && f.Boost == true;
        previousBoost = f.Boost;
        PrototypeDecision Quiet(string reason)=>EmberAllowed(f,allowed,otherEffectActive)
            ? new("BOOST:EMBER","boost_active_quiet",boost,true) : new("off",f.Boost==true&&otherEffectActive?"boost_yield_to_other":reason,boost,false);
        if (!allowed || !f.PauseKnown || f.Paused)
        { key = ""; episodeKind = ""; parryLatched=false; return new("off", f.Paused ? "paused" : !f.PauseKnown ? "pause_unknown" : "not_allowed", false, false); }
        bool parryState=(f.ActionBits & 268435456)!=0 && f.Kind is not ("BLADE_LOCK" or "DEAD_HEAT");
        if(UserProfiles.Enabled)parryState=false; // Source events/stop signals own user parry voices.
        if(!parryState) parryLatched=false;
        if(parryState && parryContactConfirmed && !parryLatched) {parryLatched=true;parrySince=now;}
        if(parryState && parryLatched)
            return now-parrySince<4 ? new("PARRY:FRICTION","confirmed_parry_sustain",boost,true)
                : new("off","parry_duration_limit",boost,false);
        if (!f.Present || f.Finished || f.Canceled || !f.Initialized || (f.Category == 2 && f.Action == 20))
        { key = ""; episodeKind = ""; return Quiet(f.Canceled ? "canceled" : f.Finished ? "finished" : "inactive"); }
        if(f.Kind=="DEAD_HEAT")
        { key="";episodeKind="";return UserProfiles.Enabled?Quiet("existing_contact_effects"):new("off","existing_contact_effects",boost,false); }
        if(f.Kind=="BLADE_LOCK" && !PrototypeHost.BladeLockFriction)
        { key="";episodeKind="";return new("off","original_blade_lock_effects",boost,false); }
        if (f.Kind is not ("BLADE_LOCK" or "DEAD_HEAT"))
        { key = ""; episodeKind = ""; return Quiet("base_haptics"); }
        if (episodeKind != f.Kind) { episodeKind = f.Kind; episodeStart = now; }
        if (now - episodeStart > (f.Kind == "BLADE_LOCK" ? 12 : 6)) return new("off", "episode_limit", boost, boost);
        string mode = f.Kind + ":" + f.Phase;
        if (f.Phase is not ("ADJUST" or "CONST" or "SYNCHRO")) return UserProfiles.Enabled?Quiet("phase_not_tactile"):new("off", "phase_not_tactile", boost, boost);
        key = mode;
        return new(mode, "state_effect", boost, true);
    }
}

record SynthCommand(string Mode, double Since, float Gain, double BoostAt, double LeaseUntil, float ParryGain=1, double Rate=1, double Gauge=0, bool SwordReady=false);
sealed class PrototypeSynth
{
    SynthCommand command = new("off", 0, 0, double.NegativeInfinity, 0);
    double amplitude;
    readonly UserSynth userSynth=new();
    public void Set(SynthCommand value) => Volatile.Write(ref command, value);
    public void Mix(float[] output, int frames, double now,bool foreignActive=false)
    {
        var c = Volatile.Read(ref command);
        if(UserProfiles.Enabled){userSynth.Mix(output,frames,now,c,foreignActive);return;}
        if(c.Mode=="off" || c.Mode=="BOOST:EMBER" && foreignActive){amplitude=0;return;}
        for (int i = 0; i < frames; i++)
        {
            double time = now + i / 48000.0, t = time - c.Since;
            bool live = time <= c.LeaseUntil;
            if(!live){amplitude=0;continue;}
            if(c.Mode=="BOOST:EMBER")
            {
                float ember=(float)(FeedbackTaste.Ember(t)*c.Gain);
                output[i*4+2]+=ember;output[i*4+3]+=ember;continue;
            }
            double target = !live ? 0 : c.Mode switch
            {
                "BLADE_LOCK:CONST" => .30 * (.72 + .08 * Math.Sin(2 * Math.PI * 17 * t) + .08 * Math.Sin(2 * Math.PI * 29 * t)+.24*FeedbackTaste.Roughness(t)),
                "BLADE_LOCK:ADJUST" => .20 * Math.Exp(-Math.Max(0,t) / .18),
                "PARRY:FRICTION" => .15 * FeedbackTaste.ParryEnvelope(t) * (.75+.25*Math.Sin(2*Math.PI*32*t)),
                _ => 0
            };
            amplitude += (target - amplitude) * (target > amplitude ? .002 : .006);
            double carrier = c.Mode=="PARRY:FRICTION"
                ? .6*Math.Sin(2*Math.PI*210*time)+.25*Math.Sin(2*Math.PI*285*time)+.15*Math.Sin(2*Math.PI*330*time)
                : c.Mode=="BLADE_LOCK:CONST"
                ? .54*Math.Sin(2*Math.PI*185*time)+.31*Math.Sin(2*Math.PI*278*time)+.15*Math.Sin(2*Math.PI*360*time)+.10*FeedbackTaste.Roughness(t)*Math.Sin(2*Math.PI*95*time)
                : .72 * Math.Sin(2 * Math.PI * 165 * time) + .28 * Math.Sin(2 * Math.PI * 245 * time);
            float value = (float)(amplitude * carrier * (c.Mode=="PARRY:FRICTION" ? c.ParryGain : c.Gain));
            // Symmetric until real weapon/contact geometry is verified.
            output[i * 4 + 2] += value;
            output[i * 4 + 3] += value;
        }
    }
}

sealed class PrototypeController : IDisposable
{
    readonly PrototypeSynth synth = new();
    readonly PrototypePolicy policy = new();
    readonly DefenseFallback defenseFallback = new();
    readonly string data, token = Guid.NewGuid().ToString("N");
    readonly ChangedJsonReader reader = new();
    readonly StreamWriter log;
    readonly ParryPoseStream poseStream=new();
    readonly float gain;
    readonly float parryGain;
    readonly double started = Files.Now;
    PrototypeFrame? frame;
    double nextControl, nextRead, nextLog, modeSince;
    double boostSince=double.NegativeInfinity,otherUntil=double.NegativeInfinity;
    bool? lastObservedBoost;
    long heartbeat, lastLoggedSequence = -1;
    long missingSequences,lastWeaponSound,lastFlickHook;
    string lastImpactHookStatus="";
    double nextContactHealth;
    JsonNode? probePerformance;
    double lastGeometryClock=double.NegativeInfinity;
    string mode = "off", lastDecision = "",lastWeaponState="";
    bool disposed;
    public bool OwnsOutput { get; private set; }
    public bool ReplacesBaseOutput { get; private set; }
    public bool Blocked { get; private set; } = true;
    public PrototypeController(string game, Mixer mixer)
    {
        data = Path.Combine(game, "reframework", "data");
        gain = Files.Read(Files.At("config.json"))["prototype_gain"]?.GetValue<float>() ?? .5f;
        if (!float.IsFinite(gain) || gain < 0 || gain > 1) throw new InvalidDataException("prototype_gain must be 0..1");
        parryGain=Configuration.Read().Gain*DefenseAnchors.ParryStrength;
        string folder = Files.Data("prototype-tests"); Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + token[..6] + ".jsonl");
        log = new StreamWriter(path,false,System.Text.Encoding.UTF8,65536) { AutoFlush = false };
        mixer.Prototype = synth;
        Write(new { type = "start", version = "3.20.0",play_mode=PrototypeHost.PlayMode, native_haptics_mode=OriginalHaptics.Mode, token, gain, DefenseAnchors.DeflectStrength, DefenseAnchors.ParryStrength,
            PrototypeHost.ShortDeadHeatContacts,PrototypeHost.BladeLockFriction,direction_output = "contact_plus_hand_arm_motion", reason = "sensor_geometry_candidates_require_live_validation" });
        Console.WriteLine("Test log: " + path);
    }
    double nextLogFlush,nextPlayHealth;
    void Write(object value){if(PrototypeHost.PlayMode){string kind=value.GetType().GetProperty("type")?.GetValue(value)?.ToString()??"";if(kind is not ("start" or "stop" or "output_health"))return;if(kind=="output_health"){if(Files.Now<nextPlayHealth)return;nextPlayHealth=Files.Now+5;}}log.WriteLine(JsonSerializer.Serialize(new { utc = DateTime.UtcNow, elapsed = Files.Now - started, payload = value }));if(Files.Now>=nextLogFlush){log.Flush();nextLogFlush=Files.Now+1;}}
    public void ObserveBaseEvent(JsonNode ev, bool allowed, string defense)
    {
        StaggerFinisher.SoundEvent(ev,Files.Now,allowed);
        if (allowed && DefenseAnchors.IsDefenseEvent(ev["id"]?.ToString() ?? "")) defenseFallback.ObservePrimary(Files.Now);
        if(allowed)otherUntil=Files.Now+.12;
        Write(new { type = "base_event",finisher_recovery=FinisherFlick.Status, allowed, defense, special_kind=PrototypeHost.CurrentSpecialKind, ev = ev.DeepClone() });
    }
    public (string Kind,long Sequence,long Frame)? TakeFallback(double now, bool allowed)
    {
        var result=defenseFallback.Take(now,allowed && !Blocked);
        if(result != null) Write(new { type="confirmed_defense_fallback", result.Value.Kind, result.Value.Sequence, result.Value.Frame });
        return result;
    }
    public void OutputHealth(double latency, int underflows, long skippedFrames, bool basePlaying) =>
        Write(new { type = "output_health",play_mode=PrototypeHost.PlayMode,probe_performance=probePerformance,stagger_pcm=StaggerFinisher.OutputAudit, flick_motion=FlickMotion.Status,flick_rendered_frames=Interlocked.Read(ref FinisherFlick.RenderedFrames),flick_render_peak=FinisherFlick.RenderPeak,latency_ms = latency * 1000, underflows, skipped_frames = skippedFrames, basePlaying, OwnsOutput, Blocked,sheathe_profile=SheatheRuntime.MotionProfile,sheathe_stage=SheatheRuntime.Stage,sheathe_rendered_frames=Interlocked.Read(ref SheatheRuntime.RenderedFrames) });
    bool Control(bool enabled) => Files.Atomic(Path.Combine(data, "onimusha_direction_probe_control.json"),
        new { enabled, token, seconds = 300, play_mode=PrototypeHost.PlayMode, full_probe_detail=false, timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), heartbeat_seq = ++heartbeat });
    public void Update(double now, bool allowed, bool suppressionAck,bool baseEffectBusy=false)
    {
        if (disposed) return;
        if (now >= nextControl) { nextControl = now + 1; if (!Control(true)) Write(new { type = "control_write_failed" }); }
        if(poseStream.Update(data,token,now,allowed&&frame?.PauseKnown==true&&frame.Paused==false&&UserObservation.SwordReady&&(DateTime.UtcNow-reader.LastWriteTimeUtc).TotalSeconds<.4))Write(new{type="parry_pose_update",sequence=poseStream.Sequence,probe_clock=poseStream.ProbeClock,kinematics=ParryKinematics.Status});
        if (now >= nextRead)
        {
            nextRead = now + (PrototypeHost.PlayMode ? .02 : .04);
            try
            {
                string path = Path.Combine(data, "onimusha_direction_probe.json");
                var state = reader.ReadChanged(path);
                if (state != null && (state["probe_version"]?.ToString() is "0.9.0" or "0.10.0" or "0.11.0" or "0.12.0" or "0.13.0" or "0.14.0" or "0.15.0" or "0.16.0" or "0.17.0" or "0.18.0" or "0.19.0" or "0.20.0" or "0.21.0" or "0.22.0" or "0.23.0" or "0.24.0" or "0.25.0" or "0.26.0" or "0.27.0" or "0.28.0" or "0.29.0") && state["token"]?.ToString() == token && state["active"]?.GetValue<bool>() == true
                    && (state["simulation_tick_age"]?.GetValue<double>() ?? 1) < .2
                    && ProbeSampleBatch.Latest(state) is JsonObject latest)
                {
                    probePerformance=state["performance"]?.DeepClone();
                    UserObservation.Read(latest);
                    SheatheRuntime.Observe(now);
                    frame = PrototypeFrame.ReadSample(state,latest);
                    string impactHookStatus="start="+(state["hook_status"]?["attackBreakImpactNotice"]?.ToString()??"missing")+"; hit="+(state["hook_status"]?["onHitAttackPostProcess"]?.ToString()??"missing")+"; sensor="+(state["hook_status"]?["evAttackSensorHitProcess"]?.ToString()??"missing")+"; result="+(state["hook_status"]?["registResult"]?.ToString()??"missing");
                    if(impactHookStatus!=lastImpactHookStatus){Write(new{type="finisher_hook_status",status=impactHookStatus});Files.Log("일격 명중 감지 후크: "+impactHookStatus);lastImpactHookStatus=impactHookStatus;}
                    if(now>=nextContactHealth)
                    {
                        nextContactHealth=now+1;var counts=new JsonObject();
                        foreach(string method in new[]{"onHitAttackPostProcess","onHitAttackPreProcess","evAttackSensorHitProcess"})
                            foreach(string stage in new[]{"entered","player","owner_rejected","payload_missing"})counts["hit:"+method+":"+stage]=0;
                        foreach(var pair in state["hook_counts"] as JsonObject??new JsonObject())if(pair.Key.StartsWith("hit:",StringComparison.Ordinal))counts[pair.Key]=pair.Value?.DeepClone();
                        Write(new{type="finisher_contact_health",counts,errors=state["errors"]?.DeepClone(),status=impactHookStatus});
                    }
                    bool flickSword=UserObservation.WeaponKnown&&!UserObservation.SwordHidden&&UserObservation.ActiveWeaponTypes.Contains(0)&&!UserObservation.ActiveWeaponTypes.Any(t=>t!=0&&t!=2&&t!=16);
                    FinisherFlick.Clear();FlickMotion.Clear();
                    ParryContact.Update(state,latest,now,allowed&&frame.PauseKnown&&!frame.Paused&&UserObservation.SwordReady);
                    if(!poseStream.Fresh(now))ParryKinematics.Update(state,latest,now,allowed&&frame.PauseKnown&&!frame.Paused&&UserObservation.SwordReady);
                    if(latest["seq"]!.GetValue<long>()>lastLoggedSequence)Write(new{type="parry_contact_observation",probe_performance=state["performance"]?.DeepClone(),sequence=latest["seq"]!.GetValue<long>(),probe_clock=latest["clock"]?.DeepClone(),status=ParryContact.Status,kinematics=ParryKinematics.Status,contrast_target=ParryContrast.Pan(ParrySpatial.Target(now)),contact_verified=false});
                    ParrySpatial.Update(latest,now,frame.PauseKnown&&!frame.Paused&&UserObservation.SwordReady);
                    ParryMotion.Update(latest,now,frame.PauseKnown&&!frame.Paused&&UserObservation.SwordReady,UserObservation.Rate);
                    string weaponState=$"{UserObservation.WeaponMode}:{UserObservation.SwordReady}:{UserObservation.BoostActive}";
                    if(weaponState!=lastWeaponState)
                    {
                        bool returned=UserObservation.WeaponMode=="sword" && lastWeaponState.Length>0 && !lastWeaponState.StartsWith("sword:",StringComparison.Ordinal);
                        Write(new{type="weapon_state",probe_elapsed=frame.Elapsed,mode=UserObservation.WeaponMode,active_types=UserObservation.ActiveWeaponTypes,sword_ready=UserObservation.SwordReady,boost_active=UserObservation.BoostActive,remaining_ratio=UserObservation.Gauge,sword_returned=returned});
                        Files.Log($"Weapon={UserObservation.WeaponMode}; sword={UserObservation.SwordReady}; boost={UserObservation.BoostActive}; returned={returned}");
                        lastWeaponState=weaponState;
                    }
                    foreach(var sound in state["weapon_sound_events"] as JsonArray??[])
                    {
                        if(sound?["seq"]?.GetValue<long>() is not long seq||seq<=lastWeaponSound)continue;
                        SheatheRuntime.Sound(sound!,latest["elapsed"]?.GetValue<double>()??double.NegativeInfinity,now);
                        lastWeaponSound=seq;Write(new{type="weapon_sound",data=sound.DeepClone()});
                    }
                    defenseFallback.Read(state, now, Math.Max(0,(DateTime.UtcNow-reader.LastWriteTimeUtc).TotalSeconds));
                    foreach (var sample in ProbeSampleBatch.Valid(state).Where(s => s["seq"]!.GetValue<long>() > lastLoggedSequence))
                    {
                        var observed = PrototypeFrame.ReadSample(state, sample!);
                        double motionNow=now-Math.Max(0,frame.Elapsed-observed.Elapsed);
                        double sampleClock=sample!["clock"]?.GetValue<double>()??double.NegativeInfinity;
                        foreach(var hook in (state["hook_events"] as JsonArray??[]).Where(h=>h?["seq"]?.GetValue<long>()>lastFlickHook&&h?["clock"]?.GetValue<double>()<=sampleClock).OrderBy(h=>h!["seq"]!.GetValue<long>()))
                        {
                            lastFlickHook=hook!["seq"]!.GetValue<long>();
                            string name=hook["name"]?.ToString()??"";
                            if(name.StartsWith("confirmed_defense:",StringComparison.Ordinal))Write(new{type="parry_defense_confirmation",data=hook.DeepClone()});
                            if(name=="player_attack_result_registered")
                            {
                                var c=hook["context"]!;bool contact=StaggerFinisher.ObserveResults(c["attack_results"],c["action_ids"]?["base"]?["_Category"]?.GetValue<int>()??-1,c["action_ids"]?["base"]?["_Index"]?.GetValue<int>()??-1,c["action_bits"]?.GetValue<long>()??0,hook["seq"]!.GetValue<long>(),hook["frame"]?.GetValue<long>()??0,motionNow-(sampleClock-hook["clock"]!.GetValue<double>()),allowed&&observed.PauseKnown&&!observed.Paused,c["before_count"]?.GetValue<int>()==0);
                                Write(new{type="finisher_result_contact",accepted=contact,source="native_registResult",data=hook.DeepClone()});
                                continue;
                            }
                            if(name is "player_attack_hit" or "player_attack_sensor_hit" or "player_attack_hit_pre")
                            {
                                bool contact=allowed&&observed.PauseKnown&&!observed.Paused&&StaggerFinisher.HitEvent(hook,motionNow-(sampleClock-hook["clock"]!.GetValue<double>()));
                                Write(new{type="finisher_contact",accepted=contact,reason=StaggerFinisher.LastHitReason,data=hook.DeepClone()});
                                if(contact)Files.Log("일격 접촉 효과 요청 경로="+name+"; 판정="+StaggerFinisher.LastHitReason);
                                continue;
                            }
                            if(name is not ("player_issen_impact" or "player_attack_break_other"))continue;
                            Write(new{type="finisher_impact",data=hook.DeepClone()});
                            bool qualified=allowed&&observed.PauseKnown&&!observed.Paused&&StaggerFinisher.ImpactEvent(hook,motionNow-(sampleClock-hook["clock"]!.GetValue<double>()));
                            Write(new{type="finisher_classification",signature=StaggerFinisher.Signature(hook),known=qualified,marker=hook["seq"]?.DeepClone(),context=hook["context"]?.DeepClone()});
                            if(qualified)Files.Log("그로기 후 일격 시동 확인; 실제 히트까지 진동 대기");
                        }
                        // Cleanup detection is deferred; preserve impact and geometry evidence for later analysis.
                        StaggerFinisher.ObserveAction(observed.Category,observed.Action,observed.ActionBits,motionNow);
                        if(StaggerFinisher.ObserveResults(sample?["outgoing_attack_results"],observed.Category,observed.Action,observed.ActionBits,observed.Sequence,sample?["frame"]?.GetValue<long>()??0,motionNow,allowed&&observed.PauseKnown&&!observed.Paused))
                        {Write(new{type="finisher_result_contact",accepted=true,source="new_result_in_snapshot",sequence=observed.Sequence,clock=sample?["clock"]?.DeepClone(),results=sample?["outgoing_attack_results"]?.DeepClone()});Files.Log("일격 공격 결과 신규 등록; 접촉 효과 요청");}

                        long expected = lastLoggedSequence < 0 ? 1 : lastLoggedSequence + 1;
                        if (observed.Sequence > expected)
                        {
                            long missing = observed.Sequence - expected; missingSequences += missing;
                            Write(new { type = "sample_gap", expected, received = observed.Sequence, missing });
                        }
                        lastLoggedSequence = observed.Sequence;
                        var geometry=sample?["weapon_geometry"];
                        double geometryClock=geometry?["clock"]?.GetValue<double>() ?? double.NegativeInfinity;
                        var freshGeometry=geometryClock>lastGeometryClock ? geometry?.DeepClone() : null;
                        if(freshGeometry!=null) lastGeometryClock=geometryClock;
                        if(!PrototypeHost.PlayMode)Write(new { type = "sample", state = observed,outgoing_attack_results=sample?["outgoing_attack_results"]?.DeepClone(),player_hit_supporters=sample?["player_hit_supporters"]?.DeepClone(), finisher_motion=sample?["finisher_motion"]?.DeepClone(),clock=sample?["clock"]?.DeepClone(),action_ids=sample?["action_ids"]?.DeepClone(), control = state["control_diagnostics"]?.DeepClone(),
                            player_transform=sample?["player_transform"]?.DeepClone(),player_rig=sample?["player_rig"]?.DeepClone(),parry_motion=ParryMotion.Status,blade_axis_pan=ParrySpatial.Measure(sample!),blade_joints=sample?["blade_joints"]?.DeepClone(),direction_readiness=new{mode="raw_geometry_logged",contact_verified=false},weapon_geometry = freshGeometry,camera_transform=sample?["camera_transform"]?.DeepClone(),
                            engine_time=sample?["engine_time"]?.DeepClone(),motion_speeds=sample?["motion_speeds"]?.DeepClone(),
                            weapon_gate=sample?["weapon_gate"]?.DeepClone(),boost_gauge=sample?["boost_gauge"]?.DeepClone(),boost_timer=sample?["boost_timer"]?.DeepClone(),weapon_observation=sample?["weapon_observation"]?.DeepClone() });
                    }
                }
                else if (state != null) frame = null;
            }
            catch (Exception e) when (e is IOException or JsonException)
            {
                // A busy/in-progress publication is not a new invalid gameplay state.
                // Keep only the last accepted snapshot; its unchanged timestamp still expires at .4s.
                if(now>=nextLog){Write(new{type="probe_read_retry",error=e.Message,retained_until_original_expiry=frame!=null});nextLog=now+1;}
            }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {frame=null;if(now>=nextLog){Write(new{type="probe_read_rejected",error=e.Message});nextLog=now+1;}}
        }
        bool fresh = frame != null && (DateTime.UtcNow - reader.LastWriteTimeUtc).TotalSeconds < .4 && PrototypeHost.DurationAllowed(now-started,PrototypeHost.PlayMode);
        Blocked = !fresh || frame?.Paused == true || frame?.PauseKnown != true;
        PrototypeHost.CurrentSpecialKind = !Blocked && allowed && frame is { Present:true, Initialized:true, Finished:false, Canceled:false }
            && (frame.Category!=2 || frame.Action!=20)
            && (frame.Kind!="DEAD_HEAT" || (frame.ActionBits & 524288)!=0) ? frame.Kind : "";
        bool otherActive=baseEffectBusy||now<otherUntil;
        if(frame?.Boost!=lastObservedBoost)
        {
            lastObservedBoost=frame?.Boost;
            if(lastObservedBoost==true)boostSince=now;else boostSince=double.NegativeInfinity;
            Write(new{type="boost_state",active=lastObservedBoost});
        }
        var decision = frame == null ? new PrototypeDecision("off", "waiting_for_probe", false, false)
            : policy.Update(frame, fresh && allowed, now, now-DefenseAnchors.LastParryContact<.25,otherActive);
        if(!allowed||Blocked||decision.ReplacesBase)SheatheRuntime.Cancel();
        else SheatheRuntime.Observe(now); // Advance completion between JSON publications while the observation remains fresh.
        OwnsOutput = !Blocked && allowed && decision.Owns || allowed&&SheatheRuntime.Active;
        Volatile.Write(ref SheatheRuntime.LeaseUntil,!Blocked&&allowed&&suppressionAck?now+.08:now);
        ReplacesBaseOutput=!Blocked && allowed && decision.ReplacesBase;
        OriginalHaptics.PrototypeOwnsOutput=ReplacesBaseOutput||allowed&&SheatheRuntime.Active;
        string nextMode = OwnsOutput && suppressionAck ? decision.Mode : "off";
        if (nextMode != mode || nextMode.StartsWith("BLADE_LOCK") && frame != null && frame.Object != lastObject)
        { mode = nextMode; modeSince = now; lastObject = frame?.Object ?? ""; }
        if(mode=="PARRY:FRICTION")modeSince=policy.ParryOrigin;
        if(mode=="BOOST:EMBER")modeSince=double.IsFinite(boostSince)?boostSince:now;
        string signature = $"{decision.Mode}|{decision.Reason}|{OwnsOutput}|{suppressionAck}|{Blocked}|{SheatheRuntime.Stage}";
        if (signature != lastDecision)
        {
            Write(new { type = "output", decision, audible_mode = mode, blocked = Blocked, suppressionAck,
                sheathe_profile=SheatheRuntime.MotionProfile,sheathe_stage=SheatheRuntime.Stage,sheathe_rendered_frames=Interlocked.Read(ref SheatheRuntime.RenderedFrames),frame?.Kind, frame?.Phase, frame?.Category, frame?.Action, frame?.Boost, otherActive,UserObservation.SwordReady,UserObservation.WeaponReason,UserObservation.Gauge,UserObservation.Rate,boost_strength_source=UserObservation.GaugeSource });
            lastDecision = signature;
        }
        synth.Set(new(mode, modeSince, gain, double.NegativeInfinity,
            !Blocked && allowed && suppressionAck ? now + .08 : now,parryGain,UserObservation.Rate,UserObservation.Gauge??-1,UserObservation.SwordReady));
    }
    string lastObject = "";
    public void ObserveFlickCue(FlickMotion.Cue cue){Write(new{type="flick_motion_cue",cue});Files.Log("칼털기 상승 후 하강 검출; 효과 출력 요청");}
    public void ObserveFinisherRestore(StaggerFinisher.Request request){Write(new{type="finisher_restore",request});Files.Log("일격 원본 효과 복구 요청: "+request.Id+" 유형="+request.Signature);}
    public void Silence() { StaggerFinisher.Clear();FlickMotion.Clear(); FinisherFlick.Clear();ParrySpatial.Clear();ParryContact.Clear();ParryKinematics.Clear();ParryMotion.Clear();SheatheRuntime.Cancel(); OwnsOutput = false; ReplacesBaseOutput=false; OriginalHaptics.PrototypeOwnsOutput=false; PrototypeHost.CurrentSpecialKind=""; synth.Set(new("off", Files.Now, gain, double.NegativeInfinity, 0)); }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; ParryResearch.Close(); Silence(); Control(false); Write(new { type = "stop",stagger_pcm=StaggerFinisher.OutputAudit, last_sequence = lastLoggedSequence, missing_sequences = missingSequences }); log.Dispose();
    }
}

static class PrototypeTests
{
    public static int DefenseCoverage()
    {
        var root=Files.Read(Files.At("config.json"));
        PreparedWaves.ReadOnlyCachePath=Path.Combine(root["original_mod"]!.GetValue<string>(),"data","waves");
        var prepared=PreparedWaves.Load();using var samples=prepared.Samples;
        DefenseAnchors.Configure(samples,prepared.Effects);PrototypeHost.Enabled=true;
        var originalDeflect=samples["ext:defense_sound_250823922#0"];var improvedDeflect=samples[DefenseAnchors.Sample("deflect")];
        if(improvedDeflect.Length!=originalDeflect.Length || improvedDeflect.Any(v=>!float.IsFinite(v)))throw new Exception("Invalid improved impact");
        int onset=FeedbackTaste.Onset(originalDeflect)*2;
        double oldEnergy=originalDeflect.Skip(onset).Take(2400).Sum(v=>(double)v*v),newEnergy=improvedDeflect.Skip(onset).Take(2400).Sum(v=>(double)v*v);
        if(newEnergy<=oldEnergy||newEnergy>oldEnergy*1.17||improvedDeflect.Take(onset).Where((v,i)=>v!=originalDeflect[i]).Any())throw new Exception("Impact enhancement bounds");
        var parryProfile=samples[DefenseAnchors.Sample("parry")];
        if(parryProfile.Length!=23040 || parryProfile.Max(Math.Abs)>.15f)
            throw new Exception("Parry friction profile invalid");
        double clock=0;var mixer=new Mixer(samples,1,()=>clock);var logs=new List<string>();
        var queue=new FeedbackQueue(mixer,prepared.Effects,logs.Add,()=>clock);
        string[] ids=prepared.Effects.Available.Values.Where(e=>e.Kind is "contact" or "guard" or "parry" or "deflect").Select(e=>e.Id).ToArray();
        long sequence=0;
        foreach(string id in ids)
        foreach(string kind in new[]{"parry","deflect"})
        {
            clock+=1;queue.Clear();logs.Clear();queue.SetDefense(kind,clock);
            queue.Extended(id,++sequence,sequence,clock,defenseKind:kind);queue.Dispatch(true,clock);
            string expected="sample="+DefenseAnchors.Sample(kind)+" ";
            if(!logs.Any(line=>line.Contains("PLAY ") && line.Contains(expected)))
                throw new Exception("Defense coverage failed: "+id+" -> "+kind+" / "+string.Join(";",logs));
        }
        PrototypeHost.CurrentSpecialKind="DEAD_HEAT";
        int clashCases=0;
        foreach(string id in ids.Where(id=>DefenseAnchors.IsClash(prepared.Effects.Available[id].Kind,"DEAD_HEAT")))
        {
            clock+=1;queue.Clear();logs.Clear();queue.SetDefense("none",clock);
            queue.Extended(id,++sequence,sequence,clock,technique:"deadheat");queue.Dispatch(true,clock);
            if(!logs.Any(line=>line.Contains("PLAY ") && line.Contains("sample=proto:anchor:clash ")))
                throw new Exception("Contact pulse coverage failed: "+id);
            clashCases++;
        }
        PrototypeHost.CurrentSpecialKind="";
        var clash=samples[DefenseAnchors.Sample("clash")];
        if(clash.Length!=17280 || clash.Any(v=>!float.IsFinite(v))||!clash.Skip(7680).Any(v=>Math.Abs(v)>.0001)) throw new Exception("Invalid impact/ring waveform");
        PrototypeHost.CurrentSpecialKind="DEAD_HEAT";clock+=1;queue.Clear();logs.Clear();queue.SetDefense("none",clock);
        string retriggerId=ids.First(id=>DefenseAnchors.IsClash(prepared.Effects.Available[id].Kind,"DEAD_HEAT"));
        queue.Extended(retriggerId,++sequence,sequence,clock,technique:"deadheat");queue.Dispatch(true,clock);var first=new float[1024];mixer.Fill(first,256);
        clock+=.06;queue.Extended(retriggerId,++sequence,sequence,clock,technique:"deadheat");queue.Dispatch(true,clock);var again=new float[1024];mixer.Fill(again,256);
        if(!first.SequenceEqual(again)||logs.Count(x=>x.Contains("PLAY "))!=2)throw new Exception("Repeated collision did not restart impact/ring");
        PrototypeHost.CurrentSpecialKind="";
        Console.WriteLine(JsonSerializer.Serialize(new{sound_ids=ids.Length,defense_cases=ids.Length*2,clash_cases=clashCases,semantic_selection="passed",controller_output="not_opened"}));
        return 0;
    }
    public static int CacheCheck()
    {
        var config = Files.Read(Files.At("config.json"));
        PreparedWaves.ReadOnlyCachePath = Path.Combine(config["original_mod"]!.GetValue<string>(), "data", "waves");
        var prepared = PreparedWaves.Load();
        using var samples = prepared.Samples;
        int checkedCount = 0;
        foreach (string key in samples.Keys.Take(32))
        {
            var values = samples[key];
            if (values.Length % 2 != 0 || values.Any(v => !float.IsFinite(v))) throw new InvalidDataException("Invalid cached sample");
            checkedCount++;
        }
        Console.WriteLine(JsonSerializer.Serialize(new { cache_registrations = samples.Count, checked_samples = checkedCount,
            event_routes = prepared.Effects.SoundEvents.Count, original_cache_access = "read_only" }));
        return 0;
    }
    public static int Replay(string path)
    {
        var policy = new PrototypePolicy(); long last = -1, frames = 0;
        var modes = new Dictionary<string, int>();
        foreach (string line in File.ReadLines(path))
        {
            var state = JsonNode.Parse(line)!["state"]!;
            foreach (var sample in state["samples"]?.AsArray() ?? [])
            {
                if (sample!["seq"]!.GetValue<long>() <= last) continue;
                var frame = PrototypeFrame.ReadSample(state, sample);
                last = frame.Sequence; frames++;
                var decision = policy.Update(frame, true, frame.Elapsed);
                if ((frame.Paused || !frame.PauseKnown) && decision.Owns) throw new Exception("Paused replay produced output");
                if ((frame.Finished || frame.Canceled) && decision.Mode is not ("off" or "BOOST:EMBER")) throw new Exception("Ended special action produced continuous output");
                modes[decision.Mode] = modes.GetValueOrDefault(decision.Mode) + 1;
            }
        }
        if (frames == 0) throw new Exception("Replay had no frames");
        Console.WriteLine(JsonSerializer.Serialize(new { replay_frames = frames, modes, pause_finish_cancel_checks = "passed" }));
        return 0;
    }
    public static int Run()
    {
        static void Check(bool value, string name) { if (!value) throw new Exception("Test failed: " + name); }
        var p = new PrototypePolicy();
        var f = new PrototypeFrame(1, 0, false, true, "BLADE_LOCK", "CONST", true, false, false, true, "a", 4, 52, false, -1, null);
        Check(p.Update(f, true, 0).Owns, "blade lock");
        Check(!p.Update(f with { Paused = true }, true, 1).Owns, "pause stops output");
        Check(!p.Update(f with { Finished = true }, true, 2).Owns, "finish stops retained object");
        Check(!p.Update(f with { Canceled = true }, true, 3).Owns, "cancel stops output");
        Check(!p.Update(f, false, 4).Owns, "stale/focus/output gating");
        Check(!p.Update(f with {Kind="DEAD_HEAT"},true,4.1).Owns,"dead heat does not replace existing contact haptics with a loop");
        Check(!new PrototypeDecision("off","boost",true,true).ReplacesBase,"boost accent does not erase existing contact effects");
        var sustain=new PrototypePolicy();
        var held=f with {Kind="",Present=false,ActionBits=268435456};
        Check(!sustain.Update(held,true,0).Owns,"parry posture alone does not start friction");
        Check(sustain.Update(held,true,.01,true).Mode=="PARRY:FRICTION","confirmed parry starts friction");
        Check(sustain.Update(held,true,1.8).Mode=="PARRY:FRICTION","friction lasts beyond the old 240ms pulse");
        Check(!sustain.Update(held with {ActionBits=0},true,2).Owns,"parry exit stops friction");
        Check(!sustain.Update(held,true,2.1).Owns,"old confirmation is not reused for a new parry");
        sustain.Update(held,true,2.2,true);
        Check(!sustain.Update(held with {Paused=true},true,2.3).Owns,"pause breaks the friction latch");
        Check(!sustain.Update(held,true,2.4).Owns,"unpause alone does not restart an old contact");
        Check(p.Update(f with { Boost = true, Kind = "" }, true, 5).BoostPulse, "boost edge");
        Check(!p.Update(f with { Boost = true, Kind = "" }, true, 6).BoostPulse, "no repeated boost");
        var q = new PrototypePolicy(); q.Update(f, true, 0);
        Check(!q.Update(f, true, 13).Owns, "episode limit");
        var synth = new PrototypeSynth(); var buffer = new float[1024];
        synth.Set(new("BLADE_LOCK:CONST",0,.5f,double.NegativeInfinity,1)); synth.Mix(buffer,256,.1);
        Check(buffer.Any(v => v != 0) && buffer.All(float.IsFinite), "waveform");
        Check(Enumerable.Range(0,256).All(i => buffer[i*4] == 0 && buffer[i*4+1] == 0 && buffer[i*4+2] == buffer[i*4+3]), "channel routing");
        for (int i = 0; i < 100; i++) { Array.Clear(buffer); synth.Mix(buffer,256,2+i*.006); }
        Check(buffer.All(v => Math.Abs(v) < 1e-6), "lease expiry silences waveform");
        FeedbackTasteChecks.Run();
        var quiet = new float[1920]; Array.Fill(quiet, .2f, 960, 960);
        var early = new Mixer(new Dictionary<string,float[]> { ["quiet"] = quiet }, 1, () => 0);
        early.Play("quiet", skipLeadingFrames:480); Array.Clear(buffer); early.Fill(buffer,256);
        Check(buffer[2] == .2f, "quiet prefix advances ten milliseconds");
        var sharp = Enumerable.Range(0,1920).Select(i => .2f + i*.0001f).ToArray();
        var protectedMixer = new Mixer(new Dictionary<string,float[]> { ["sharp"] = sharp }, 1, () => 0);
        protectedMixer.Play("sharp", skipLeadingFrames:480); Array.Clear(buffer); protectedMixer.Fill(buffer,256);
        Check(buffer[2] == .2f, "existing impact is not trimmed");
        foreach (string family in new[] { "contact", "guard", "parry", "deflect" })
        {
            Check(DefenseAnchors.Resolve(family,"deflect","parry",false)=="deflect", "event deflect beats sound family");
            Check(DefenseAnchors.Resolve(family,"parry","deflect",false)=="parry", "event parry beats sound family");
            Check(DefenseAnchors.Resolve(family,"none","parry",false)==null, "explicit none is not borrowed");
            Check(DefenseAnchors.Resolve(family,"parry","parry",true)==null, "special cut remains separate");
        }
        Check(DefenseAnchors.Resolve("attack","parry","parry",false)==null,"attack is not a defense contact");
        Check(!DefenseAnchors.IsClash("attack","DEAD_HEAT") && !DefenseAnchors.IsClash("footsteps","DEAD_HEAT"),"swings and footsteps do not generate clash pulses");
        Check(!DefenseAnchors.IsClash("contact","BLADE_LOCK"),"blade-lock friction is not replaced with repeated hits");
        var fallback = new DefenseFallback();
        JsonNode Notification(long seq,double at) => JsonNode.Parse($$"""{"clock":{{at}},"hook_events":[{"seq":{{seq}},"name":"confirmed_defense:deflect","clock":{{at}},"frame":12}]}""")!;
        fallback.Read(Notification(1,0),0,0);fallback.ObservePrimary(0);
        Check(fallback.Take(.03,true)==null,"primary prevents duplicate fallback");
        fallback.Read(Notification(2,1),1,0);
        Check(fallback.Take(1.03,true)?.Kind=="deflect","confirmed sound-independent fallback");
        fallback.Read(Notification(3,2),2,0);
        Check(fallback.Take(2.03,false)==null,"pause cancels fallback");
        fallback.Read(Notification(4,3),3,.3);
        Check(fallback.Take(3.03,true)==null,"old confirmation is not replayed");
        Console.WriteLine("PASS: state policy, pause/finish/cancel/stale gating, boost edge, episode limit, waveform/channel routing and output lease");
        return 0;
    }
}
