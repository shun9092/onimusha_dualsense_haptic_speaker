using System.Diagnostics;

namespace OnimushaDualSense;

static class Program
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string command = args.FirstOrDefault() ?? "help";
        try
        {
            AppHost.Initialize();
            switch (command)
            {
                case "engine-speaker-check": return EngineSpeakerLease.Check();
                case "engine-speaker-diagnose": return EngineSpeakerRunner.Run(args,true);
                case "engine-speaker-test": return EngineSpeakerRunner.Run(args,false);
                case "engine-speaker-route-check": return EngineSpeakerRunner.Run([..args,"--silent-route"],false);
                case "speaker-check": return ControllerSpeakerChecks.Run();
                case "speaker-graph-check": return ControllerSpeakerChecks.ActualGraphs();
                case "speaker-preview": return ControllerSpeakerChecks.Preview(args);
                case "assets-prepare": return AutoAssets.Prepare(args);
                case "assets-verify": return AutoAssets.Verify(args);
                case "assets-game-check": return AutoAssets.CheckGame(args);
                case "assets-native-prepare": return AutoAssets.PrepareNative(args);
                case "assets-speaker-prepare": return SpeakerBanks.Prepare(args);
                case "assets-ps5-prepare": return Ps5Haptics.Prepare(args);
                case "ps5-haptics-check": return Ps5Haptics.Check();
                case "haptic-choice-preview": return HapticChoicePreview.Run(args);
                case "ps5-haptics-coverage": return Ps5Haptics.Coverage(args[1],args[2]);
                case "ps5-live-replay": return Ps5Haptics.LiveReplay(args[1],args[2],args[3]);
                case "speaker-bank-check": return SpeakerBanks.Check();
                case "outside-launch-check": return OutsideLaunch.Check();
                case "outside-launch-fixture": return OutsideLaunch.Fixture(args);
                case "supervise": return Supervisor.Run(args);
                case "release-output": Automation.ReleaseHardware();return 0;
                case "automation-check": return AutomationChecks.Run();
                case "automation-fixture": return AutomationChecks.Fixture(args);
                case "attack-restoration-replay": return AttackRestorationReplay.Run(args[1]);
                case "stagger-finisher-replay": return StaggerFinisher.Replay(args[1]);
                case "flick-motion-replay": return FlickMotion.Replay(args[1]);
                case "blade-flick-preview": return FlickPreview.Run();
                case "finisher-recovery-replay": return FinisherFlick.Replay(args[1]);
                case "sheathe-recording-replay": return SheatheReplay.Run(args[1]);
                case "parry-kinematics-replay": return ParryKinematics.Replay(args[1]);
                case "parry-direction-replay": return ParrySpatial.Replay(args[1]);
                case "weapon-recording-check": return WeaponRecognition.Replay(args[1]);
                case "user-integration-check": return UserIntegrationChecks.Run();
                case "left-input-check":
                    using(var input=new LeftTriggerInput())
                    {
                        for(int i=0;i<100&&!input.Known(Files.Now);i++)Thread.Sleep(20);
                        Files.Save(Files.At("l2-input-check.json"),new{known=input.Known(Files.Now),analog=input.Analog,status=input.Status,output_reports_sent=false});
                        Console.WriteLine($"L2 input known={input.Known(Files.Now)} analog={input.Analog} status={input.Status}; no output reports sent");
                        return input.Known(Files.Now)?0:2;
                    }
                case "prototype": return PrototypeHost.Run(args);
                case "prototype-selftest": return PrototypeTests.Run();
                case "prototype-replay": return PrototypeTests.Replay(args[1]);
                case "prototype-cache-check": return PrototypeTests.CacheCheck();
                case "prototype-defense-coverage": return PrototypeTests.DefenseCoverage();
                case "prototype-calibrate": return DefenseCalibration.Run();
                case "native-haptics-check": return OriginalHaptics.Validate();
                case "native-haptics-preview": return OriginalHaptics.Preview();
                case "haptic-ab": return HapticAb.Run(args);
                case "setup": Setup.Run(args); return 0;
                case "uninstall": Setup.Uninstall(); return 0;
                case "run": return Bridge.Run(args);
                case "stop": File.WriteAllText(Files.Data("stop.request"), "stop"); return 0;
                case "launch":
                    var config = Configuration.Read();
                    if (string.IsNullOrWhiteSpace(config.Game)) throw new InvalidOperationException("Run Setup.cmd first");
                    bool autoLaunchGame = ShouldAutoLaunchGame(config, args);
                    Files.EchoLogsToConsole = false;
                    foreach (string line in LaunchInstructions(autoLaunchGame)) Console.WriteLine(line);
                    if (autoLaunchGame)
                    {
                        Console.WriteLine("Starting Onimusha: Way of the Sword from Steam...");
                        Process.Start(new ProcessStartInfo("steam://rungameid/2638890") { UseShellExecute = true });
                    }
                    return Bridge.Run(args);
                case "prepare-waves": PreparedWaves.Prepare(args.Contains("--force")); return 0;
                case "diagnose":
                    Console.WriteLine($"Onimusha DualSense 1.3.1 / {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
                    Console.WriteLine("Game running: " + Files.GameRunning());
                    Console.WriteLine("DualSense HID devices: " + Hid.Find().Count);
                    Console.WriteLine("Steam game: " + Setup.Discover()); return 0;
#if DEVELOPER
                case "inspect": Inspector.Launch(); return 0;
                case "inspect-server": return Inspector.Run(!args.Contains("--no-open"));
                case "diagnose-audio": Audio.Diagnose(); return 0;
                case "test": return Tests.Run();
                case "audit-haptics": HapticAudit.Run(); return 0;
                case "verify-prepared": HapticAudit.VerifyPrepared(); return 0;
                case "prepare-sounds":
                    if (args.Length != 3) throw new ArgumentException("prepare-sounds <extracted-root> <decoder-exe>");
                    SoundHaptics.Prepare(Path.GetFullPath(args[1]), Path.GetFullPath(args[2])); return 0;
                case "prepare-defense":
                    if (args.Length != 3) throw new ArgumentException("prepare-defense <extracted-root> <decoder-exe>");
                    DefenseSounds.Prepare(Path.GetFullPath(args[1]), Path.GetFullPath(args[2])); return 0;
#endif
                default:
                    Console.WriteLine("Onimusha DualSense 1.3.1\nCommands: setup, launch, run, stop, uninstall, diagnose, prepare-waves");
                    return command == "help" ? 0 : 1;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("ERROR: " + e.Message);
            try { Files.Log(e.ToString()); } catch { }
            return (args.Contains("--supervised")||args.FirstOrDefault()=="supervise")&&Automation.Fatal(e)?78:1;
        }
    }

    internal static bool ShouldAutoLaunchGame(Configuration config, string[] args) =>
        config.AutoLaunchGame && !args.Contains("--no-game");

    internal static string[] LaunchInstructions(bool autoLaunchGame) => autoLaunchGame
        ? [
            "The Onimusha DualSense MOD is running while this window is open.",
            "To stop the MOD, close this window."
        ]
        : [
            "The Onimusha DualSense MOD is running while this window is open.",
            "To stop the MOD, close this window.",
            "Automatic game launch is disabled.",
            "Start Onimusha: Way of the Sword manually from Steam."
        ];
}
