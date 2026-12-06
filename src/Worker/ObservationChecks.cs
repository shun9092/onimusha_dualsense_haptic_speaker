using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class ObservationChecks
{
    public static void Run()
    {
        void Check(bool b,string m){if(!b)throw new Exception(m);}
        var sample=JsonNode.Parse("""
        {"targets":{"<SoulBoostSupporter>k__BackingField":{"values":{"app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField":true}}},"boost_gauge":{"param":{"values":{"_Enabled":true,"_Timer":15,"_Limit":30}}},"action_ids":{"base":{"_Category":0,"_Index":4}},"weapon_gate":{"sword_ready":true,"entries":[{"<WeaponType>k__BackingField":0,"_IsWeaponOn":true,"<IsWeaponVisible>k__BackingField":true}]}}
        """)!;
        UserObservation.Read(sample);Check(UserObservation.Gauge==.5,"Actual elapsed timer gives half remaining");
        Check(SheatheRuntime.CanStart(Files.Now),"Known sheath pose may start");
        sample["action_ids"]!["base"]!["_Index"]=1;UserObservation.Read(sample);Check(!SheatheRuntime.CanStart(Files.Now),"Same generic sound outside sheath must not start");
        sample["action_ids"]!["base"]!["_Index"]=4;
        sample["weapon_gate"]!["entries"]!.AsArray().Add(JsonNode.Parse("""{"<WeaponType>k__BackingField":16,"_IsWeaponOn":true}"""));
        UserObservation.Read(sample);Check(!SheatheRuntime.CanStart(Files.Now),"Other active weapon blocks sheath");
        var values=sample["boost_gauge"]!["param"]!["values"]!;values["_Limit"]=60.0;
        UserObservation.Read(sample);Check(UserObservation.Gauge==.75,"Actual limit is used without hardcoded duration");
        sample["targets"]!["<SoulBoostSupporter>k__BackingField"]!["values"]!["app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField"]=false;
        UserObservation.Read(sample);Check(UserObservation.Gauge==0,"Forced early end must override nonempty timer");
        sample["targets"]!["<SoulBoostSupporter>k__BackingField"]!["values"]!["app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField"]=true;values["_Limit"]=0.0;
        UserObservation.Read(sample);Check(UserObservation.Gauge==null,"Invalid timer remains unknown");
        UserObservation.Read(JsonNode.Parse("{}")!);
    }
}
