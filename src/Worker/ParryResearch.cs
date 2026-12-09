using System.Text.Json;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// 3.26.0 research build: records every per-frame defense pose (own blade, hand/arm, opponent
// candidates) and the probe's research events, so the blade-contact point and parry strength
// can be derived offline. Bounded size; only written while a defense pose is being published.
static class ParryResearch
{
    const long MaxBytes=60L*1024*1024;const int KeepFiles=8;
    static StreamWriter? writer;static long bytes,lastEvent;static bool enabled;static double nextFlush,nextEvents;static string lastToken="";
    static readonly ChangedJsonReader reader=new();
    public static string? CurrentPath{get;private set;}
    public static long Frames{get;private set;}
    public static long Events{get;private set;}
    public static void Load(){try{enabled=Files.Read(Files.At("config.json"))["parry_research"]?.GetValue<bool>()==true;}catch(Exception e) when(e is IOException or JsonException or InvalidOperationException){enabled=false;}}
    static void Open()
    {
        if(writer!=null||!enabled)return;
        string folder=Files.Data("parry-research");Directory.CreateDirectory(folder);
        foreach(var old in new DirectoryInfo(folder).GetFiles("parry-*.jsonl").OrderByDescending(f=>f.LastWriteTimeUtc).Skip(KeepFiles-1))try{old.Delete();}catch(IOException){}
        CurrentPath=Path.Combine(folder,"parry-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".jsonl");
        writer=new StreamWriter(CurrentPath,false,new System.Text.UTF8Encoding(false),65536);bytes=0;
        Write(new{type="start",version="3.26.1",note="per-frame defense pose research; opponent and strength fields are candidates, not verified contact"});
    }
    static void Write(object value)
    {
        if(writer==null||bytes>MaxBytes)return;
        string line=JsonSerializer.Serialize(value);writer.WriteLine(line);bytes+=line.Length+1;
        if(Files.Now>=nextFlush){writer.Flush();nextFlush=Files.Now+1;}
    }
    public static void Frame(JsonNode frame)
    {
        if(!enabled)return;
        try{Open();Write(new{type="frame",at=Files.Now,frame=frame.DeepClone(),kinematics=ParryKinematics.Status});Frames++;}
        catch(IOException){}
    }
    public static void ReadEvents(string data,string token)
    {
        if(!enabled||Files.Now<nextEvents)return;nextEvents=Files.Now+.25;
        try
        {
            string path=Path.Combine(data,"onimusha_parry_research.json");if(!File.Exists(path))return;
            var state=reader.ReadChanged(path);if(state==null||state["token"]?.ToString()!=token)return;
            if(token!=lastToken){lastToken=token;lastEvent=0;}
            foreach(var ev in (state["events"] as JsonArray??[]).OfType<JsonObject>().OrderBy(e=>e["seq"]?.GetValue<long>()??0))
            {
                long seq=ev["seq"]?.GetValue<long>()??0;if(seq<=lastEvent)continue;
                Open();Write(new{type="research",at=Files.Now,ev=ev.DeepClone()});lastEvent=seq;Events++;
            }
        }
        catch(Exception e) when(e is IOException or JsonException or InvalidOperationException){}
    }
    public static void Close(){try{writer?.Flush();writer?.Dispose();}catch(IOException){}writer=null;}
    public static void Check()
    {
        Close();lastToken="";lastEvent=0;bool saved=enabled;string root=Files.Root;
        string folder=Path.Combine(Files.Data("startup-fixtures"),"parry-research-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(folder,"data"));
        try
        {
            Files.Root=folder;File.WriteAllText(Files.At("config.json"),"""{"parry_research":true}""");Load();if(!enabled)throw new Exception("Research flag");
            Frame(JsonNode.Parse("""{"seq":1,"clock":1}""")!);
            File.WriteAllText(Path.Combine(folder,"onimusha_parry_research.json"),"""{"token":"t","events":[{"seq":2,"kind":"b"},{"seq":1,"kind":"a"}]}""");
            nextEvents=0;ReadEvents(folder,"t");Close();
            var lines=File.ReadAllLines(CurrentPath!);
            if(lines.Length!=4||!lines[2].Contains("\"kind\":\"a\"")||!lines[3].Contains("\"kind\":\"b\""))throw new Exception("Research log order: "+lines.Length);
            File.WriteAllText(Files.At("config.json"),"{}");Load();if(enabled)throw new Exception("Research must default off");
        }
        finally{Close();Files.Root=root;enabled=saved;Load();}
    }
}
