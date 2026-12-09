using System.Text.Json;
using System.Text.Json.Nodes;

namespace OnimushaDualSense;

interface IRuntimeOutputSink : IDisposable
{
    double OutputLatency { get; }
    int Underflows { get; }
    void CheckHealth();
}

sealed class AudioOutputSink(Audio audio) : IRuntimeOutputSink
{
    public double OutputLatency => audio.OutputLatency;
    public int Underflows => audio.Underflows;
    public void CheckHealth() => audio.CheckHealth();
    public void Dispose() => audio.Dispose();
}

sealed class BluetoothOutputSink(BluetoothHaptics haptics) : IRuntimeOutputSink
{
    public double OutputLatency => 0;
    public int Underflows => 0;
    public void CheckHealth() { }
    public void Dispose() => haptics.Dispose();
}

enum RuntimeOutputRoute { Audio, Bluetooth }

sealed class RuntimeOutputCoordinator : IDisposable
{
    public const double PollIntervalSeconds = .5;
    const int StableObservations = 2;
    readonly HidRecovery hid;
    readonly Action<string> log;
    readonly Func<IRuntimeOutputSink> openAudio;
    readonly Func<IRuntimeOutputSink> openBluetooth;
    readonly Func<List<Hid.Device>> find;
    IRuntimeOutputSink? sink;
    RuntimeOutputRoute route = RuntimeOutputRoute.Audio;
    string? observedKey, stableKey;
    int observations;
    int absentObservations;
    double nextPoll, nextOpen;
    bool disposed;

    public RuntimeOutputCoordinator(HidRecovery hid, Action<string> log,
        Func<Audio> openAudio, Func<BluetoothHaptics> openBluetooth, Func<List<Hid.Device>> find)
        : this(hid, log, () => new AudioOutputSink(openAudio()), () => new BluetoothOutputSink(openBluetooth()), find) { }

    internal RuntimeOutputCoordinator(HidRecovery hid, Action<string> log,
        Func<IRuntimeOutputSink> openAudio, Func<IRuntimeOutputSink> openBluetooth, Func<List<Hid.Device>> find)
    {
        this.hid = hid; this.log = log; this.openAudio = openAudio; this.openBluetooth = openBluetooth; this.find = find;
    }

    public double OutputLatency => sink?.OutputLatency ?? 0;
    public int AudioUnderflows => sink?.Underflows ?? 0;
    internal RuntimeOutputRoute Route => route;
    internal bool HasSink => sink != null;

    internal static RuntimeOutputRoute SelectRoute(Hid.Device? device) =>
        device?.Transport == HidTransport.Bluetooth && device.ReportLength >= BluetoothHapticsProtocol.ReportLength
            ? RuntimeOutputRoute.Bluetooth : RuntimeOutputRoute.Audio;

    public void Update(double now)
    {
        if (disposed) throw new ObjectDisposedException(nameof(RuntimeOutputCoordinator));
        if (now >= nextPoll)
        {
            nextPoll = now + PollIntervalSeconds;
            try { Observe(find(), now); }
            catch (System.ComponentModel.Win32Exception e) { log($"C# companion: HID poll failed with native error {e.NativeErrorCode}; retaining the current output route."); }
        }

        if (sink != null)
        {
            try { sink.CheckHealth(); }
            catch (AudioDeviceUnavailableException e)
            {
                log($"C# companion: audio output health check failed ({e.Message}); reopening the audio path.");
                sink.Dispose(); sink = null; nextOpen = now + PollIntervalSeconds;
            }
        }
        if (sink == null && now >= nextOpen) TryOpen(now);
    }

    void Observe(List<Hid.Device> devices, double now)
    {
        if (devices.Count > 1) { absentObservations = 0; return; }
        if (devices.Count == 0)
        {
            observedKey = null; observations = 0;
            if (++absentObservations >= StableObservations && stableKey != null) SetStable(null, now);
            return;
        }
        absentObservations = 0;
        var candidate = devices[0]; string key = Key(candidate);
        if (key == observedKey) observations++; else { observedKey = key; observations = 1; }
        if (observations >= StableObservations && stableKey != key) SetStable(candidate, now);
    }

    void SetStable(Hid.Device? candidate, double now)
    {
        string? previousKey = stableKey;
        stableKey = candidate == null ? null : Key(candidate);
        var selected = SelectRoute(candidate);
        if (selected != route) { ChangeRoute(selected, now); return; }
        if (previousKey != stableKey)
        {
            sink?.Dispose(); sink = null;
            nextOpen = now;
        }
        // A new USB/Bluetooth path can have the same route but a stale native handle.
        hid.Rebind();
        log(candidate == null ? "C# companion: no supported HID device; retrying output discovery." :
            $"C# companion: stable {candidate.Transport} HID candidate selected; output route remains {route}.");
    }

    void ChangeRoute(RuntimeOutputRoute selected, double now)
    {
        sink?.Dispose(); sink = null;
        hid.Rebind();
        route = selected;
        nextOpen = now;
        log($"C# companion: output route changed to {route}; retrying the current sink.");
    }

    void TryOpen(double now)
    {
        try
        {
            sink = (route == RuntimeOutputRoute.Bluetooth ? openBluetooth : openAudio)();
            log(route == RuntimeOutputRoute.Bluetooth ? "C# companion: Bluetooth HID haptics stream active; direct PCM output selected." :
                "C# companion: DualSense HID recovery active; four-channel WASAPI open.");
        }
        catch (InvalidOperationException e)
        {
            log($"C# companion: {route} output unavailable ({e.Message}); retrying.");
            nextOpen = now + PollIntervalSeconds;
        }
    }

    static string Key(Hid.Device device) => $"{device.Transport}:{device.ReportLength}:{device.Product}:{device.Path}";

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        sink?.Dispose(); sink = null;
    }
}

static class Bridge
{
    // A bounded polling interval that trims idle CPU/USB traffic while keeping companion latency low.
    const int CompanionLoopSleepMilliseconds = 8;
    // Keep a margin below the one-second freshness watchdog when a write is delayed.
    const double ControlHeartbeatSeconds = .5;
    const double ControlWatchdogSeconds = 1.0;
    const double FocusSettleSeconds = .6, AudioHoldSeconds = 1.0;
    const double SoulTriggerPulseSeconds = .22;
    // Only the rift-sealing profile vibrates; the bow keeps its plain resistance.
    const int SpawnerTriggerProfile = 1;
    // In vibration mode the per-zone value is actuator force, so the profile
    // powers are lifted to keep the trigger firm while it grinds.
    const float SpawnerVibrationBoost = 1.5f;

    internal static byte[] SelectLeftTrigger(Configuration config, bool gameplay, bool nativeOwnsLeft,
        double now, double lastControl, double soulPulseUntil, byte[] nativeLeft, byte[] soulVibration, byte[] gauntletIdle)
    {
        // Gameplay snapshots can remain fresh while every control-file write fails.
        if (!config.AdaptiveTriggers || now - lastControl > ControlWatchdogSeconds) return Protocol.Off;
        if (nativeOwnsLeft || !gameplay) return nativeLeft;
        return config.SoulVibration > 0 && now < soulPulseUntil ? soulVibration : gauntletIdle;
    }

    public static int Run(string[] args)
    {
        using var mutex = new Mutex(false, @"Local\OnimushaDualSenseBridge", out bool created);
        if (!created) { Files.Log("Another companion is already running."); return 0; }
        File.Delete(Files.Data("stop.request"));
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; File.WriteAllText(Files.Data("stop.request"), "stop"); };
        var config = Configuration.Read();
        if (!File.Exists(Path.Combine(config.Game, "OnimushaWotS.exe"))) throw new InvalidOperationException("Run Setup.cmd first");
        string statePath = Path.Combine(config.Game, "reframework/data/onimusha_dualsense_bridge.json");
        string controlPath = Path.Combine(config.Game, "reframework/data/onimusha_dualsense_control.json");
        double seconds = 0;
        int arg = Array.IndexOf(args, "--seconds"); if (arg >= 0) seconds = double.Parse(args[arg + 1], System.Globalization.CultureInfo.InvariantCulture);
        var prepared = PreparedWaves.Load();
        using var samples = prepared.Samples;
        var extensions = prepared.Effects; SampleStore.FinishLoading();
        var profiles = Files.Read(Files.Data("trigger_profiles.json"))["profiles"]!.AsArray().ToDictionary(p => p!["_Type"]!.GetValue<int>(), p => p!);
        var effects = profiles.ToDictionary(p => p.Key, p => Protocol.Feedback(
            p.Value["_PowerList"]!.AsArray().Select(n => n!.GetValue<float>()).ToArray(), config.AdaptiveTriggerStrength));
        // Rift sealing is the spawner profile. A trigger runs one mode at a
        // time, so vibration takes over that profile's resistance curve.
        var spawner = profiles[SpawnerTriggerProfile];
        byte[] spawnerVibration = Protocol.Vibration(
            spawner["_PowerList"]!.AsArray().Select(n => Math.Min(1, n!.GetValue<float>() * SpawnerVibrationBoost)).ToArray(),
            spawner["_Frequency"]!.GetValue<float>(), config.AdaptiveTriggerStrength * config.RiftVibration);
        // Trigger vibration is only felt while the trigger is pressed, and the
        // soul event carries no press position, so every zone stays active.
        byte[] soulVibration = Protocol.Vibration([.5f, .6f, .7f, .8f, .8f, .8f, .7f, .6f, .5f, .45f],
            .55f, config.AdaptiveTriggerStrength * config.SoulVibration);
        // The gauntlet hum stays armed through gameplay: trigger vibration is
        // only felt while the trigger is held, so the hardware gates it to
        // exactly the time the gauntlet is drawing. Lowest audible amplitude.
        byte[] gauntletHum = Protocol.Vibration([.12f, .12f, .12f, .12f, .12f, .12f, .12f, .12f, .12f, .12f],
            .15f, config.AdaptiveTriggerStrength * config.GauntletVibration);
        float gauntletResistance=Files.Read(Files.At("config.json"))["gauntlet_resistance"]?.GetValue<float>()??.65f;
        if(!float.IsFinite(gauntletResistance)||gauntletResistance<0||gauntletResistance>1)throw new InvalidDataException("gauntlet_resistance must be 0..1");
        byte[] gauntletIdle=Protocol.Feedback(profiles[0]["_PowerList"]!.AsArray().Select(n=>n!.GetValue<float>()).ToArray(),config.AdaptiveTriggerStrength*gauntletResistance);
        if(args.Contains("--speaker")&&args.Contains("--engine-speaker"))throw new InvalidDataException("추출 음원과 엔진 스피커 출력을 동시에 시작할 수 없습니다.");
        using var engineSpeaker=args.Contains("--engine-speaker")?OpenEngineSpeaker(config.Game):null;
        engineSpeaker?.SetSpatial(args.Contains("--engine-spatial"));
        engineSpeaker?.SetObservation(args.Contains("--engine-observe"));
        engineSpeaker?.UseExistingListener(args.Contains("--engine-existing-listener"));
        float engineVolume=engineSpeaker==null?0:EngineSpeakerLease.VolumeArgument(args);
        using var speaker=args.Contains("--speaker")?new ControllerSpeaker(Files.Data("speaker/routes.json"),volumePercent:ControllerSpeaker.VolumeArgument(args)):null;
        var mixer = new Mixer(samples, config.Gain){CatchUpToWallClock=false,Speaker=speaker?.Pcm};
        if(speaker!=null)Files.Log($"USB controller speaker test enabled: {speaker.EventCount} matched event graphs; independent random rules, incomplete DSP emulation.");
        if (PrototypeHost.Enabled) { DefenseAnchors.Configure(samples, extensions); OriginalHaptics.Load(samples,extensions);SheatheRuntime.Register(extensions);FlickMotion.Register(samples,extensions);StaggerFinisher.Register(samples,extensions); }
        var userConfig = Files.Read(Files.At("config.json"));
        Ps5Haptics.Load(samples, extensions, Ps5Haptics.Choices(userConfig), config.Gain); FeedbackOff.Load(userConfig); FeedbackGain.Load(userConfig); mixer.Strength = FeedbackGain.Master(userConfig);
        using var prototype = PrototypeHost.Enabled ? new PrototypeController(config.Game, mixer) : null;
        DateTime configStamp = File.GetLastWriteTimeUtc(Files.At("config.json")); double nextConfigCheck = 0;
        bool lastFocus = false; double focusChanged = 0, audioHoldUntil = double.NegativeInfinity;
        InGamePreview? preview = null;
        try { preview = new InGamePreview(new PreviewResolver(samples, config.Gain), mixer); } catch (Exception e) when (ReadableError(e)) { Files.Log("In-game preview unavailable: " + e.Message); }
        var queue = new FeedbackQueue(mixer, extensions, Files.Log);
        var inbox = new Inbox(){DropInitialEvents=SupervisedWorker.Active};
        var reader = new ChangedJsonReader();
        string routesToken = Guid.NewGuid().ToString("N");
        string routesPath = Path.Combine(config.Game, "reframework/data/onimusha_dualsense_routes.json");
        if (!Files.Atomic(routesPath, new { token = routesToken, sound_events = extensions.SoundEvents }))
            throw new IOException("Cannot publish sound routes");
        bool outputEnabled = false;
#if DEVELOPER
        var defenseTrace = new DefenseTrace();
#endif
        bool WriteControl(bool suppress)
        {
#if DEVELOPER
            // `trace_lua_session` scopes the trace ACK to the exact Lua
            // lifetime that produced the rows. A companion restart alone must
            // never acknowledge rows from a later script reload.
            return Files.Atomic(controlPath, new { timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), suppress_legacy = suppress, output_enabled = outputEnabled, adaptive_triggers = config.AdaptiveTriggers, routes_token = routesToken, ack_session = inbox.Session == null ? null : JsonNode.Parse(inbox.Session), ack_event = inbox.LastEvent, defense_trace = true, trace_session = defenseTrace.Session, trace_lua_session = defenseTrace.LuaSession, trace_ack = defenseTrace.LastSeq });
#else
            return Files.Atomic(controlPath, new { timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), suppress_legacy = suppress, output_enabled = outputEnabled, adaptive_triggers = config.AdaptiveTriggers, routes_token = routesToken, ack_session = inbox.Session == null ? null : JsonNode.Parse(inbox.Session), ack_event = inbox.LastEvent });
#endif
        }
        using var hid = new HidRecovery(() => new Hid(), Files.Log);
        using var leftTriggerInput=new LeftTriggerInput();
        RuntimeOutputCoordinator? outputs = null;
        try
        {
            outputs = new RuntimeOutputCoordinator(hid, Files.Log,
                () => new Audio(mixer),
                () => new BluetoothHaptics(mixer, hid, Files.Log),
                Hid.Find);
#if DEVELOPER
            using var audition = new Audition();
#endif
            var lifetime = new GameLifetime();
            JsonNode? state = null; Accepted? last = null;
            double began = Files.Now, nextProcess = 0, lastStatus = 0, lastControl = began, controlAttempt = double.NegativeInfinity;
            int lastTrigger = int.MinValue;
            double soulPulseUntil = double.NegativeInfinity;
            bool? lastSuppress = null;
            bool? lastOutputEnabled = null;
            SupervisedWorker.Ready();
            while (!File.Exists(Files.Data("stop.request")))
            {
                double now = Files.Now;
                if(!SupervisedWorker.Tick()){Files.Log("Supervisor or bound game was lost; stopping output.");break;}
                outputs.Update(now);
                now = Files.Now;
#if DEVELOPER
                audition.Read(samples, queue, now);
                if (audition.Active)
                {
                    outputEnabled = false;
                    if (lastSuppress != true || lastOutputEnabled != false || now - lastControl > ControlHeartbeatSeconds)
                        if (WriteControl(true)) { lastSuppress = true; lastOutputEnabled = false; lastControl = Files.Now; }
                    bool freshGame = (DateTime.UtcNow - File.GetLastWriteTimeUtc(statePath)).TotalSeconds < .75;
                    bool ack = false;
                    if (freshGame) try { ack = Files.Read(statePath)["legacy_suppressed"]?.GetValue<bool>() == true; } catch (Exception e) when (ReadableError(e)) { }
                    hid.TrySend(Protocol.Report(), now);
                    audition.Tick(mixer, Focus.IsGame(), ack && now - lastControl < 1, freshGame, now, outputs.OutputLatency);
                    Thread.Sleep(CompanionLoopSleepMilliseconds); continue;
                }
#endif
                bool soundOutputAvailable = outputs.HasSink;
                if (now >= nextProcess)
                {
                    if (lifetime.ShouldExit(Files.GameRunning(), now)) { Files.Log("Game process exited; shutting down."); break; }
                    nextProcess = now + 1;
                }
                bool focus = Focus.IsGame();
                // 3.24.5: Alt+Tab pauses the game and its menu sound arrives around the focus switch; ignore events until focus has been steady.
                if (focus != lastFocus) { lastFocus = focus; focusChanged = Files.Now; if (!focus) { mixer.Stop("focus_lost"); speaker?.Stop(); } }
                bool focusSteady = focus && Files.Now - focusChanged >= FocusSettleSeconds;
                try
                {
                    if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(statePath)).TotalSeconds < .75)
                    {
                        var next = reader.ReadChanged(statePath);
                        now = Files.Now;
                        var accepted = next == null ? null : inbox.Accept(next, now,
                            Math.Max(0, (DateTime.UtcNow - reader.LastWriteTimeUtc).TotalSeconds));
                        if (accepted != null)
                        {
                            state = next!; last = accepted;
                            speaker?.Activity(soundOutputAvailable&&outputs.Route==RuntimeOutputRoute.Audio,focus&&accepted.Active&&state["gameplay_allowed"]?.GetValue<bool>()==true,focus&&accepted.UiAllowed,inbox.Session);
#if DEVELOPER
                            defenseTrace.Consume(state);
#endif
                            queue.SetNativeBow(focus && accepted.NativeBow);
                            queue.SetDefense(focus && accepted.Active && state["gameplay_allowed"]?.GetValue<bool>() == true
                                ? state["defense_kind"]?.GetValue<string>() ?? "none" : "none", now);
                            StaggerFinisher.SetPrimaryState(state["defense_state"]?.GetValue<long>()??0,now,accepted.Active&&focus&&config.Gain>0);
                            // 3.24.4: a looping PS5 effect must stop even when the Stop event arrives while paused or unfocused.
                            foreach (var ev in accepted.Events)
                                if (ev["kind"]?.ToString() == "ps5_stop") Ps5Loops.StopEvent(ev["id"]!.ToString(), mixer);
                            if (focus && config.Gain > 0)
                                foreach (var ev in accepted.Events)
                                {
                                    string kind = ev["kind"]!.GetValue<string>();
                                    if (kind == "stop") {queue.Clear();Ps5Loops.Clear(mixer);SheatheRuntime.Cancel();speaker?.Stop();}
                                    else if (kind == "defense_stop") queue.StopParry(ev["id"]!.ToString());
                                    else if (kind == "extended")
                                    {
                                        string id = ev["id"]!.ToString();
                                        if (Ps5Loops.StopRoute(id, mixer)) continue; // older Lua: the Stop route arrives as an extended event
                                        bool allowed = id.StartsWith("ui_", StringComparison.Ordinal)
                                            ? accepted.UiAllowed : accepted.Active && state["gameplay_allowed"]?.GetValue<bool>() == true;
                                        prototype?.ObserveBaseEvent(ev, allowed, state["defense_kind"]?.ToString() ?? "none");
                                        if (allowed && !focusSteady) { FeedbackSeen.Note(id, DateTimeOffset.Now); FeedbackSeen.Skipped(id, "focus_change"); allowed = false; }
                                        if (allowed)
                                        {
                                            double eventTime = now - Inbox.EventAge(state, ev, accepted.SnapshotAge);
                                            speaker?.Observe(id,ev["switches"],eventTime,now,allowed);
                                            if (ev["defense_kind"] is JsonNode defense) queue.SetDefense(defense.GetValue<string>(), now);
                                            if(id=="user_sheathe_start")FeedbackSeen.Note("sheathe",DateTimeOffset.Now);if(SheatheRuntime.Event(id,now)){Files.Log($"Sheathe event {id} seq={ev["seq"]}");continue;}
                                            if(extensions.Available.TryGetValue(id,out var interrupt)&&interrupt.Kind is "attack" or "contact" or "parry" or "deflect" or "guard" or "damage" or "dodge")SheatheRuntime.Cancel();
                                            FeedbackSeen.Note(id, DateTimeOffset.Now);
                                            if (FeedbackOff.Has(id)) { FeedbackSeen.Skipped(id, "off"); continue; } // switched off in the version window
                                            if (id == "soul") soulPulseUntil = eventTime + SoulTriggerPulseSeconds;
                                            queue.Extended(id, ev["seq"]!.GetValue<long>(), ev["frame"]!.GetValue<long>(), eventTime, ev["switches"], ev["technique"]?.GetValue<string>() ?? "", ev["defense_kind"]?.GetValue<string>());
                                        }
                                    }
                                }
                        }
                    }
                }
                catch (Exception e) when (ReadableError(e)) { }
                now = Files.Now;
                bool active = last != null && now - inbox.Last < .75 && last.Active && focus;
                bool uiAllowed = last != null && now - inbox.Last < .75 && last.UiAllowed && focus;
                bool gameplay = active && state?["gameplay_allowed"]?.GetValue<bool>() == true;
                speaker?.Activity(soundOutputAvailable&&outputs.Route==RuntimeOutputRoute.Audio,gameplay,uiAllowed,inbox.Session);
                engineSpeaker?.Tick(soundOutputAvailable&&outputs.Route==RuntimeOutputRoute.Audio&&(gameplay||uiAllowed),engineVolume);
                prototype?.Update(now, config.Gain>0 && focus && gameplay && soundOutputAvailable && last?.NativeBow != true,
                    state?["legacy_suppressed"]?.GetValue<bool>() == true,queue.HasAudibleWork);
                // The original bridge already validates focus, pause and gameplay freshness.
                // A secondary diagnostic publication must never mute its confirmed contact/UI events.
                if (prototype?.Blocked == true) UserObservation.Rate=1;
                foreach(var impact in StaggerFinisher.TakePreemptions(now,gameplay&&prototype?.Blocked==false&&soundOutputAvailable))
                    queue.BeginFinisher(impact,now);
                queue.SetNativeBow(gameplay && last!.NativeBow);
                int trigger = active ? last!.Trigger : -1;
                outputEnabled = config.Gain > 0 && soundOutputAvailable && (active || uiAllowed);
                queue.SetDefense(gameplay ? state?["defense_kind"]?.GetValue<string>() ?? "none" : "none", now);
                queue.SetActivity(config.Gain > 0 && soundOutputAvailable && gameplay, config.Gain > 0 && soundOutputAvailable && uiAllowed);
                foreach(var restored in StaggerFinisher.Take(now,gameplay&&prototype?.Blocked==false&&soundOutputAvailable))
                {
                    prototype?.ObserveFinisherRestore(restored);
                    queue.Extended(restored.Id,restored.Sequence,restored.Frame,restored.Time,restored.Switches,technique:"issen");
                }
                if (prototype?.TakeFallback(now, gameplay && !prototype.ReplacesBaseOutput) is { } fallback)
                {
                    FeedbackSeen.Note("prototype_" + fallback.Kind + "_fallback", DateTimeOffset.Now); // counted on its sound's row (3.24.6)
                    queue.Extended("prototype_" + fallback.Kind + "_fallback", -fallback.Sequence, fallback.Frame, now,
                        defenseKind: fallback.Kind);
                }
                if(gameplay&&prototype?.Blocked==false&&FlickMotion.TakeCue(now) is { } cleanup)
                {
                    prototype.ObserveFlickCue(cleanup);
                    queue.Extended(FlickMotion.EventId,-cleanup.Sequence,cleanup.Sequence,now,technique:"flick_motion");
                }
                queue.Dispatch(state?["legacy_suppressed"]?.GetValue<bool>() == true, Files.Now);
                Ps5Loops.Tick(Files.Now, mixer, gameplay && config.Gain > 0 && soundOutputAvailable);
                preview?.Tick(Files.Now);
                if (Files.Now >= nextConfigCheck)
                {
                    // 3.24.4: the version window saves while the game runs; apply PC/PS5 choices and on/off without a restart.
                    nextConfigCheck = Files.Now + .3;
                    try
                    {
                        var stamp = File.GetLastWriteTimeUtc(Files.At("config.json"));
                        if (stamp != configStamp)
                        {
                            configStamp = stamp; var fresh = Files.Read(Files.At("config.json"));
                            Ps5Haptics.Load(samples, extensions, Ps5Haptics.Choices(fresh), config.Gain); FeedbackOff.Load(fresh); FeedbackGain.Load(fresh); mixer.Strength = FeedbackGain.Master(fresh);
                            Files.Log($"Haptic choices applied live: PS5 shared={Ps5Haptics.SharedEvents}, off={FeedbackOff.Count}, strength={mixer.Strength * 50:0}%, adjusted={FeedbackGain.Count}");
                            Files.Atomic(Files.Data("live_applied.json"), new { config_written = stamp.ToString("o"), applied = DateTimeOffset.Now.ToString("o"), ps5_shared = Ps5Haptics.SharedEvents, off = FeedbackOff.Count, strength = (int)Math.Round(mixer.Strength * 50), adjusted = FeedbackGain.Count });
                        }
                    }
                    catch (Exception e) when (ReadableError(e)) { Files.Log("Live haptic choice reload skipped: " + e.Message); }
                }
                if (prototype?.ReplacesBaseOutput == true) queue.Clear("prototype_replaces_base");
                bool suppress = soundOutputAvailable && (queue.RequiresSuppression(gameplay, uiAllowed, now) || prototype?.OwnsOutput == true);
                // Sink recovery must disable Lua's pre-suppression promptly,
                // even when the suppression request was already false.
                if ((suppress != lastSuppress || outputEnabled != lastOutputEnabled || now - lastControl > ControlHeartbeatSeconds)
                    && now - controlAttempt >= .05)
                {
                    controlAttempt = now;
                    if (WriteControl(suppress))
                    {
                        lastControl = Files.Now;
                        if (suppress != lastSuppress) Files.Log($"Suppression request={suppress}");
                        lastSuppress = suppress;
                        lastOutputEnabled = outputEnabled;
                    }
                }
                now = Files.Now;
                if (now - lastControl > ControlWatchdogSeconds || now - inbox.Last >= .75)
                {
                    prototype?.Silence();
                    queue.Clear(); active = false; gameplay = false; trigger = -1; suppress = false;
                    speaker?.Stop();
                    engineSpeaker?.Tick(false,0);
                    soulPulseUntil = double.NegativeInfinity;
                }
                if (trigger != lastTrigger) { Files.Log($"Trigger={trigger}; active={active}"); lastTrigger = trigger; }
                byte[] right = Protocol.Off, left = Protocol.Off;
                // Left-trigger effects, most specific first: a native profile
                // owns its trigger outright, then the absorption accent, then
                // a non-oscillating idle resistance underneath both.
                bool nativeOwnsLeft = false;
                // Native trigger selection follows the primary bridge, not secondary probe availability.
                if (config.AdaptiveTriggers && effects.TryGetValue(trigger, out var effect))
                {
                    if (config.RiftVibration > 0 && trigger == SpawnerTriggerProfile) effect = spawnerVibration;
                    int which = profiles[trigger]["_Which"]!.GetValue<int>();
                    if (which is 0 or 2) right = effect; if (which is 1 or 2) { left = effect; nativeOwnsLeft = true; }
                }
                bool l2Known=leftTriggerInput.Known(now),l2Held=leftTriggerInput.Held(now);
                byte[] gauntletOutput=gauntletResistance>0?gauntletIdle:Protocol.Off;
                // Use non-oscillating resistance on L2 even when input is known/released.
                // The physical trigger travel determines when resistance is felt.
                left = SelectLeftTrigger(config, gameplay, nativeOwnsLeft, now, lastControl,
                    soulPulseUntil, left, soulVibration, gauntletOutput);
                // 3.24.5: an in-game sample or PS5 loop plays as an extra voice; keep the controller in audio-haptic mode while it sounds (paused or not).
                bool extrasAudible = soundOutputAvailable && mixer.ExtrasActive;
                if (extrasAudible) audioHoldUntil = now + AudioHoldSeconds;
                bool audioMode = suppress || extrasAudible || (soundOutputAvailable && now < audioHoldUntil);
                hid.TrySend(Protocol.Report(right, left, audioMode,speaker==null&&engineSpeaker==null?null:soundOutputAvailable&&outputs.Route==RuntimeOutputRoute.Audio&&(gameplay||uiAllowed)?ControllerSpeaker.HardwareVolume:(byte)0), now);
                if (now - lastStatus > 2)
                {
                    Files.Log($"L2 input known={l2Known} analog={leftTriggerInput.Analog} held={l2Held} status={leftTriggerInput.Status}; gauntlet=non-vibrating resistance");
                    prototype?.OutputHealth(outputs.OutputLatency, outputs.AudioUnderflows, mixer.SkippedFrames, mixer.Playing);
                    if (Files.Atomic(Files.Data("status.json"), new { running = true, active, trigger, extended_plays = queue.ExtraPlays,
                        extended_audio_active = mixer.Playing, defense_kind = queue.DefenseKind, parry_plays = queue.ParryPlays,
                        skipped_extensions = queue.Skipped, suppression_requested = suppress, sound_reference_events = extensions.SoundEvents.Count,
                        audio_underflows = outputs.AudioUnderflows, output_latency_ms = outputs.OutputLatency * 1000,
                        output_skipped_frames = mixer.SkippedFrames, control_writes = hid.ControlWrites,
                        control_reports_coalesced = hid.CoalescedReports, stale_events_dropped = inbox.StaleEvents,
                        lua_stale_events_dropped = state?["stale_events_dropped"]?.DeepClone(),
                        engine_speaker=engineSpeaker?.ReadStatus(),controller_speaker=speaker?.Status(),session = inbox.Session, heartbeat_age = now - inbox.Last, lua_errors = state?["errors"]?.DeepClone() })) lastStatus = now;
                }
                FeedbackSeen.Flush(now);
                if (seconds > 0 && now - began >= seconds) break;
                Thread.Sleep(CompanionLoopSleepMilliseconds);
            }
            return 0;
        }
        finally
        {
            FeedbackSeen.Flush(0, force: true);
            speaker?.Stop();
            engineSpeaker?.Stop();
            if(speaker!=null||engineSpeaker!=null)hid.TrySend(Protocol.Report(audio:false,speakerVolume:0),Files.Now);
            outputs?.Dispose();
            mixer.Stop(); outputEnabled = false;
            try { WriteControl(false); }
            finally { hid.Release(); Files.Atomic(Files.Data("status.json"), new { running = false }); Files.Log("Output stopped; both triggers released.");SupervisedWorker.Close(); }
        }
    }
    // 3.23.0: haptics must keep running when the speaker path is unavailable (plugin missing, tester open).
    static EngineSpeakerLease? OpenEngineSpeaker(string game){try{return new EngineSpeakerLease(game,2);}catch(InvalidOperationException e){Files.Log("Engine speaker unavailable; haptics continue: "+e.Message);return null;}}
    static bool ReadableError(Exception e) => e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or InvalidDataException or KeyNotFoundException or NullReferenceException or FormatException;
}
