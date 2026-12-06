using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class WeaponRecognition
{
    public static string Classify(int[] types,bool known,bool swordReady)
    {
        if(!known)return "unknown";
        var other=types.Where(t=>t!=0&&t!=2).ToArray();
        string key=string.Join(",",other);
        // Numeric observed combinations, not guessed game names. Pairs are one weapon episode.
        return key switch {"50"=>"special_50","51,52"=>"special_51_52","53"=>"special_53","54,55"=>"special_54_55","56"=>"special_56","16"=>"auxiliary_16",""=>swordReady?"sword":"sheathed_or_transition",_=>"unknown_other_"+key};
    }
    public static int Replay(string path)
    {
        var counts=new Dictionary<string,int>();var episodes=new Dictionary<string,int>();
        var boostSamples=new Dictionary<string,int>();var returns=new Dictionary<string,int>();
        string previous="";int total=0;var changes=new List<object>();
        foreach(string line in File.ReadLines(path))
        {
            var p=JsonNode.Parse(line)?["payload"];if(p?["type"]?.ToString()!="sample")continue;
            var state=p["state"]!;
            var sample=new JsonObject{["weapon_gate"]=p["weapon_gate"]?.DeepClone(),["boost_gauge"]=p["boost_gauge"]?.DeepClone()};
            var flags=new JsonObject{["app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField"]=state["Boost"]?.DeepClone()};
            sample["targets"]=new JsonObject{["<SoulBoostSupporter>k__BackingField"]=new JsonObject{["values"]=flags}};
            UserObservation.Read(sample);total++;string mode=UserObservation.WeaponMode;
            counts[mode]=counts.GetValueOrDefault(mode)+1;
            if(UserObservation.BoostActive==true)boostSamples[mode]=boostSamples.GetValueOrDefault(mode)+1;
            if(UserObservation.OtherWeaponActive&&UserObservation.SwordReady)throw new Exception("Other active weapon must block sword-only fire");
            if(mode!=previous)
            {
                episodes[mode]=episodes.GetValueOrDefault(mode)+1;
                if(mode=="sword" && previous is not "" and not "sheathed_or_transition" and not "unknown")returns[previous]=returns.GetValueOrDefault(previous)+1;
                if(mode.StartsWith("special_")||mode=="auxiliary_16"||previous.StartsWith("special_")||previous=="auxiliary_16")
                    changes.Add(new{elapsed=state["Elapsed"]?.GetValue<double>(),previous,mode,boost=UserObservation.BoostActive,sword_ready=UserObservation.SwordReady});
                previous=mode;
            }
        }
        string[] required=["special_50","special_51_52","special_53","special_54_55","special_56"];
        foreach(string group in required)if(!boostSamples.ContainsKey(group)||!returns.ContainsKey(group))throw new Exception("Recording lacks boosted use and sword return: "+group);
        Files.Save(Files.At("weapon-recording-analysis.json"),new{recording=Path.GetFullPath(path),total,sample_counts=counts,episode_counts=episodes,boost_sample_counts=boostSamples,observed_sword_returns=returns,changes,names="numeric identities only; game names unconfirmed",result="passed",controller_output="not_opened"});
        Console.WriteLine($"PASS: {total} recorded samples; all five special groups used during boost and returned to sword; auxiliary 16 tracked separately.");
        return 0;
    }
}
