using System.Buffers.Binary;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// 3.23.0 install-time provisioning of the DualSense speaker banks.
// The PC banks author the speaker-tree actor mixers at -96 dB (PS5: 0/-9/-12 dB). We extract the
// banks from the user's own PAK, verify the exact original bytes, change only the listed 4-byte
// Volume values and verify the result. No game data is shipped; a different game version is refused.
static class SpeakerBanks
{
    internal const string SpecName="speaker_bank_patches.json",ManifestName="speaker_banks.json";
    public static int Prepare(string[] args)
    {
        string root=Path.GetFullPath(Automation.Arg(args,"--root")??throw new InvalidDataException("Missing asset root"));
        string game=Automation.Arg(args,"--game")??throw new InvalidDataException("Missing game");
        if(Files.GameRunning()!=false)throw new InvalidOperationException("게임을 종료한 뒤 설치하세요.");
        var spec=Files.Read(Files.Bundled(SpecName));var banks=spec["banks"]!.AsArray();
        Console.WriteLine("STEP: 듀얼센스 스피커 음원 경로 준비 중");
        string pak=Setup.Download("pak");string scratch=Path.Combine(root,"data","speaker-extract-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(scratch);
        try
        {
            string list=Path.Combine(scratch,"paths.list"),extracted=Path.Combine(scratch,"extracted");
            File.WriteAllText(list,string.Join('\n',banks.Select(b=>b!["path"]!.ToString()))+"\n");
            foreach(string pack in new[]{Path.Combine(game,"re_chunk_000.pak")}.Concat(Directory.GetFiles(game,"re_chunk_000.pak.patch_*.pak").Order(StringComparer.Ordinal)))Setup.Exec(pak,"unpack","-p",list,"-i",pack,"-o",extracted,"--skip-unknown","--override");
            string output=Path.Combine(root,"data","speaker_banks");string staged=output+".pending-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(staged);
            var rows=new JsonArray();
            foreach(var bank in banks)
            {
                string rel=bank!["path"]!.ToString(),name=Path.GetFileName(rel);
                byte[] data=File.ReadAllBytes(Path.Combine(extracted,rel));
                byte[] patched=Apply(data,bank);
                File.WriteAllBytes(Path.Combine(staged,name),patched);rows.Add(new JsonObject{["name"]=name,["path"]=rel,["sha256"]=bank["patched_sha256"]!.ToString()});
            }
            if(Directory.Exists(output))Directory.Delete(output,true);Directory.Move(staged,output);
            Files.Save(Path.Combine(root,"data",ManifestName),new JsonObject{["version"]="3.23.0",["banks"]=rows});
        }
        finally{Directory.Delete(scratch,true);}
        if(!Ready(root))throw new InvalidDataException("스피커 음원 경로 자료 검사에 실패했습니다.");
        Console.WriteLine("STEP: 듀얼센스 스피커 음원 경로 준비 완료 ("+banks.Count+")");return 0;
    }
    // Pure function: refuses anything but the exact verified original.
    internal static byte[] Apply(byte[] data,JsonNode bank)
    {
        if(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data))!=bank["original_sha256"]!.ToString())throw new InvalidDataException("지원하지 않는 게임 사운드 버전: "+bank["path"]);
        var copy=(byte[])data.Clone();
        foreach(var p in bank["patches"]!.AsArray())
        {
            int offset=p!["offset"]!.GetValue<int>();float from=(float)p["from"]!.GetValue<double>(),to=(float)p["to"]!.GetValue<double>();
            if(offset<4||offset+4>copy.Length||BinaryPrimitives.ReadSingleLittleEndian(copy.AsSpan(offset))!=from)throw new InvalidDataException("사운드 자료 위치 검사 실패: "+bank["path"]);
            if(!float.IsFinite(to)||to<-24||to>0)throw new InvalidDataException("허용 범위를 벗어난 음량");
            BinaryPrimitives.WriteSingleLittleEndian(copy.AsSpan(offset),to);
        }
        if(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(copy))!=bank["patched_sha256"]!.ToString())throw new InvalidDataException("수정 결과 검사 실패: "+bank["path"]);
        return copy;
    }
    internal static bool Ready(string root)
    {
        try
        {
            var m=Files.Read(Path.Combine(root,"data",ManifestName));var rows=m["banks"]!.AsArray();if(rows.Count==0)return false;
            foreach(var r in rows)if(Files.Sha(Path.Combine(root,"data","speaker_banks",Path.GetFileName(r!["name"]!.ToString())))!=r["sha256"]!.ToString())return false;
            return true;
        }
        catch(Exception e)when(e is IOException or System.Text.Json.JsonException or NullReferenceException or InvalidOperationException){return false;}
    }
    // Fixture: synthetic bank, no game file opened.
    public static int Check()
    {
        var data=new byte[64];"BKHD"u8.CopyTo(data);BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(20),-96f);
        var expected=(byte[])data.Clone();BinaryPrimitives.WriteSingleLittleEndian(expected.AsSpan(20),-9f);
        string sha(byte[] b)=>Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(b));
        var bank=new JsonObject{["path"]="fixture",["original_sha256"]=sha(data),["patched_sha256"]=sha(expected),["patches"]=new JsonArray(new JsonObject{["offset"]=20,["from"]=-96.0,["to"]=-9.0})};
        if(!Apply(data,bank).SequenceEqual(expected))throw new Exception("patch result");
        int refused=0;
        var wrong=(byte[])data.Clone();wrong[0]^=1;try{Apply(wrong,bank);}catch(InvalidDataException){refused++;}
        var moved=bank.DeepClone();moved["patches"]![0]!["offset"]=24;try{Apply(data,moved);}catch(InvalidDataException){refused++;}
        var loud=bank.DeepClone();loud["patches"]![0]!["to"]=6.0;try{Apply(data,loud);}catch(InvalidDataException){refused++;}
        if(refused!=3)throw new Exception("unsafe input accepted");
        if(Supervisor.SpeakerArguments(new JsonObject()).Length!=0||Supervisor.SpeakerArguments(new JsonObject{["engine_speaker"]=false}).Length!=0)throw new Exception("speaker must default off");
        if(string.Join(' ',Supervisor.SpeakerArguments(new JsonObject{["engine_speaker"]=true}))!="--engine-speaker --engine-volume 50"||string.Join(' ',Supervisor.SpeakerArguments(new JsonObject{["engine_speaker"]=true,["engine_speaker_volume"]=80}))!="--engine-speaker --engine-volume 80")throw new Exception("speaker arguments");
        bool range=false;try{Supervisor.SpeakerArguments(new JsonObject{["engine_speaker"]=true,["engine_speaker_volume"]=101});}catch(InvalidDataException){range=true;}if(!range)throw new Exception("volume range");
        var spec=Files.Read(Files.Bundled(SpecName));int banks=spec["banks"]!.AsArray().Count,patches=spec["banks"]!.AsArray().Sum(b=>b!["patches"]!.AsArray().Count);
        if(banks!=15||patches!=32)throw new Exception("spec size");
        Console.WriteLine($"PASS: speaker bank patch fixture; refusals 3; spec banks {banks} patches {patches}; no game file opened.");return 0;
    }
}
