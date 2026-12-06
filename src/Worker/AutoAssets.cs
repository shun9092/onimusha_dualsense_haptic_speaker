using System.Security.Cryptography;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// First-run provisioning only. Never called by the audio/render loop.
static class AutoAssets
{
    const string NativeBank="natives/stm/sound/wwise/pl_cmn_haptics.sbnk.1.x64";
    const string NativeHash="69e3807cba8cedeafbd8ca3773e4c3b0fa3cd70255e952bf8a28f9bbe06b59d5";
    public static int CheckGame(string[] args)
    {
        string game=Automation.Arg(args,"--game")??throw new InvalidDataException("Missing game");
        if(Files.GameRunning()!=false)throw new InvalidOperationException("게임을 종료한 뒤 설치하세요.");
        Console.WriteLine("STEP: 게임 자료 버전 확인 중");string pak=Setup.Download("pak");
        string scratch=Files.Data("game-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(scratch);
        try{
            var resources=new Dictionary<string,string>(Setup.Resources){[NativeBank]=NativeHash};
            string list=Path.Combine(scratch,"paths.list"),output=Path.Combine(scratch,"extracted");File.WriteAllText(list,string.Join('\n',resources.Keys)+"\n");
            foreach(string pack in new[]{Path.Combine(game,"re_chunk_000.pak")}.Concat(Directory.GetFiles(game,"re_chunk_000.pak.patch_*.pak").Order(StringComparer.Ordinal)))Setup.Exec(pak,"unpack","-p",list,"-i",pack,"-o",output,"--skip-unknown","--override");
            foreach(var item in resources)if(Files.Sha(Path.Combine(output,item.Key))!=item.Value)throw new InvalidDataException("지원하지 않는 게임 자료 버전: "+item.Key);
        }finally{Directory.Delete(scratch,true);}
        Console.WriteLine("STEP: 지원 게임 자료 버전 확인 완료");return 0;
    }
    public static int Verify(string[] args)
    {
        string root=Automation.Arg(args,"--root")??throw new InvalidDataException("Missing asset root");
        var index=Files.Read(Path.Combine(root,"data/waves/index.json"));
        var waves=index["Waves"]?.AsObject()??throw new InvalidDataException("Invalid wave index");
        if(waves.Count<100||index["Events"]?.AsObject().Count<100||index["Parry"] is not JsonObject)throw new InvalidDataException("Incomplete wave index");
        foreach(string section in new[]{"Available","Variants","Choices","Cut","Info"})if(index[section] is not JsonObject)throw new InvalidDataException("Missing cache section "+section);
        int count=0;var checkedFiles=new HashSet<string>();
        foreach(var row in waves)
        {
            string hash=row.Value!["Hash"]!.ToString(),file=row.Value["File"]!.ToString();int length=row.Value["Length"]!.GetValue<int>();
            if(hash.Length!=64||!hash.All(Uri.IsHexDigit)||file!=hash+".wav"||length<=0||length%2!=0)throw new InvalidDataException("Invalid waveform registration");
            if(checkedFiles.Add(file)){
                var wave=PreparedWaves.ReadWave(Path.Combine(root,"data/waves",file),length,hash);
                if(wave.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("Non-finite waveform");
                if(++count%100==0)Console.WriteLine("STEP: 음원 무결성 검사 "+count);
            }
        }
        var triggers=Files.Read(Path.Combine(root,"data/trigger_profiles.json"));
        if(triggers["profiles"] is not JsonArray profiles||profiles.Count!=2)throw new InvalidDataException("Missing trigger profiles");
        foreach(var profile in profiles)Protocol.Feedback(profile!["_PowerList"]!.AsArray().Select(x=>x!.GetValue<float>()).ToArray());
        Console.WriteLine("STEP: 음원·트리거 검사 완료 ("+count+")");return 0;
    }
    public static int Prepare(string[] args)
    {
        string root=Path.GetFullPath(Automation.Arg(args,"--root")??throw new InvalidDataException("Missing asset root"));
        string game=Automation.Arg(args,"--game")??throw new InvalidDataException("Missing game");
        if(Files.GameRunning()!=false)throw new InvalidOperationException("게임을 종료한 뒤 설치하세요.");
        string bundled=Files.Bundled("defense_haptics.json");string nativeManifest=File.ReadAllText(Files.Data("native_haptics.json"));
        Directory.CreateDirectory(Path.Combine(root,"bin"));Directory.CreateDirectory(Path.Combine(root,"data"));
        File.Copy(bundled,Path.Combine(root,"bin/defense_haptics.json"),true);
        Files.Root=root;Files.Save(Files.At("config.json"),new{game,gain=3.0,auto_launch_game=false});
        Console.WriteLine("STEP: 게임 자료 추출·음원 변환 중 (처음 한 번)");
        Setup.Resources[NativeBank]=NativeHash;
        Setup.Run(["setup","--prepare-only","--game",game]);
        return PrepareNative(["assets-native-prepare","--root",root,"--game",game,"--verify-waves"] ,nativeManifest);
    }
    public static int PrepareNative(string[] args,string? manifestText=null)
    {
        string root=Path.GetFullPath(Automation.Arg(args,"--root")??throw new InvalidDataException("Missing asset root"));
        string game=Automation.Arg(args,"--game")??throw new InvalidDataException("Missing game");
        if(Files.GameRunning()!=false)throw new InvalidOperationException("게임을 종료한 뒤 설치하세요.");
        string nativeManifest=manifestText??File.ReadAllText(Files.Data("native_haptics.json"));
        Files.Root=root;Directory.CreateDirectory(Files.Data(""));
        // Prepare the authored PC media with the same high-pass/taper design.
        Console.WriteLine("STEP: 추가 햅틱 자료 준비 중");
        string pak=Setup.Download("pak"),decoder=Setup.Download("decoder");
        string scratch=Files.Data("native-extract-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(scratch);
        try{
            string paths=Path.Combine(scratch,"paths.list"),extracted=Path.Combine(scratch,"extracted");File.WriteAllText(paths,NativeBank+"\n");
            foreach(string pack in new[]{Path.Combine(game,"re_chunk_000.pak")}.Concat(Directory.GetFiles(game,"re_chunk_000.pak.patch_*.pak").Order(StringComparer.Ordinal)))Setup.Exec(pak,"unpack","-p",paths,"-i",pack,"-o",extracted,"--skip-unknown","--override");
            string bank=Path.Combine(extracted,NativeBank);if(Files.Sha(bank)!=NativeHash)throw new InvalidDataException("지원하지 않는 햅틱 자료 버전입니다.");
            var chunks=Setup.Chunks(File.ReadAllBytes(bank));var media=new Dictionary<uint,(int Offset,int Size)>();
            for(int i=0;i<chunks["DIDX"].Length;i+=12)media[BitConverter.ToUInt32(chunks["DIDX"],i)]=(checked((int)BitConverter.ToUInt32(chunks["DIDX"],i+4)),checked((int)BitConverter.ToUInt32(chunks["DIDX"],i+8)));
            var manifest=JsonNode.Parse(nativeManifest)!;var rendered=new List<(JsonNode Row,double[] Wave)>();
            foreach(var row in manifest["events"]!.AsArray()){
                var span=media[row!["media"]!.GetValue<uint>()];string wem=Path.Combine(scratch,"input.wem"),wav=Path.Combine(scratch,"decoded.wav");
                File.WriteAllBytes(wem,chunks["DATA"][span.Offset..checked(span.Offset+span.Size)]);Setup.Exec(decoder,"-i","-W","4","-o",wav,wem);
                var source=ReadNative(wav);
                rendered.Add((row,Filter(source)));
            }
            double scale=.1/Math.Max(1,rendered.Max(x=>x.Wave.Max(v=>Math.Abs(v))));Directory.CreateDirectory(Files.Data("native"));
            foreach(var item in rendered){var values=item.Wave.Select(v=>(float)(v*scale)).ToArray();string hash=Convert.ToHexStringLower(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan())));PreparedWaves.WriteWave(Files.Data("native/"+hash+".wav"),values);item.Row["wave_hash"]=hash;item.Row["length"]=values.Length;}
            Files.Save(Files.Data("native_haptics.json"),manifest);
        }finally{Directory.Delete(scratch,true);}
        return args.Contains("--verify-waves")?Verify(["assets-verify","--root",root]):0;
    }
    static float[] ReadNative(string path)
    {
        byte[] data=File.ReadAllBytes(path);if(data.Length<12||System.Text.Encoding.ASCII.GetString(data,0,4)!="RIFF")throw new InvalidDataException("Invalid authored WAV");
        int pos=12;byte[]? pcm=null;bool format=false;
        while(pos+8<=data.Length){string tag=System.Text.Encoding.ASCII.GetString(data,pos,4);int length=checked((int)BitConverter.ToUInt32(data,pos+4));pos+=8;if(length>data.Length-pos)throw new InvalidDataException("Truncated authored WAV");
            if(tag=="fmt ")format=length>=16&&BitConverter.ToUInt16(data,pos)==3&&BitConverter.ToUInt16(data,pos+2)==2&&BitConverter.ToUInt32(data,pos+4)==48000&&BitConverter.ToUInt16(data,pos+14)==32;
            if(tag=="data")pcm=data[pos..(pos+length)];pos+=length+(length%2);
        }
        if(!format||pcm==null||pcm.Length%8!=0)throw new InvalidDataException("Unsupported authored WAV format");var values=new float[pcm.Length/4];Buffer.BlockCopy(pcm,0,values,0,pcm.Length);if(values.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("Invalid authored samples");return values;
    }
    internal static double[] Filter(float[] source)
    {
        double w=2*Math.PI*60/48000,alpha=Math.Sin(w)/6,c=Math.Cos(w),b0=(1+c)/2/(1+alpha),b1=-(1+c)/(1+alpha),a1=-2*c/(1+alpha),a2=(1-alpha)/(1+alpha);
        var dst=new double[source.Length];
        for(int channel=0;channel<2;channel++)for(int i=channel;i<source.Length;i+=2){double value=b0*source[i];if(i>=2)value+=b1*source[i-2]-a1*dst[i-2];if(i>=4)value+=b0*source[i-4]-a2*dst[i-4];dst[i]=value;}
        int frames=source.Length/2,n=Math.Min(240,frames/2);
        for(int i=0;i<n;i++)for(int ch=0;ch<2;ch++){double t=n==1?0:i/(double)(n-1);dst[i*2+ch]*=t;dst[(frames-1-i)*2+ch]*=t;}
        return dst;
    }
}
