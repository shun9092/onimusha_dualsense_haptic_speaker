namespace OnimushaDualSense;
static class FlickPreview
{
    public static int Run()
    {
        if(Files.GameRunning()!=false)throw new InvalidOperationException("게임과 다른 테스트 콘솔을 종료한 뒤 실행하세요.");
        using var mutex=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool created);if(!created)throw new InvalidOperationException("다른 모드 콘솔을 먼저 종료하세요.");
        if(Hid.Find().Count!=1)throw new InvalidOperationException("DualSense/Edge를 하나만 연결하세요.");
        UserProfiles.Load();var clear=new float[FinisherFlick.Material.Length];for(int i=0;i<clear.Length;i++)clear[i]=FinisherFlick.Material[i]*1.15f;
        var data=new Dictionary<string,float[]>{{"reference",FinisherFlick.PreviousMaterial},{"current",FinisherFlick.Material},{"clear",clear}};
        var mixer=new Mixer(data,1){CatchUpToWallClock=false};
        using var hid=new HidRecovery(()=>new Hid(),Files.Log);
        using var output=new RuntimeOutputCoordinator(hid,Files.Log,()=>new Audio(mixer),()=>new BluetoothHaptics(mixer,hid,Files.Log),Hid.Find);
        string[] ids=["reference","current","clear"];string[] labels=["A: 이전 칼 털기 (짧은 효과)","B: 새 세부 칼 털기 (게임 적용)","C: 새 칼 털기 1.15배 후보 (게임에는 미적용)"];
        File.Delete(Files.Data("stop.request"));
        double began=Files.Now;int next=0;
        try
        {
            while(Files.Now-began<8&&!File.Exists(Files.Data("stop.request")))
            {
                double now=Files.Now;output.Update(now);hid.TrySend(Protocol.Report(),now);
                if(now-began>2&&!output.HasSink)throw new IOException("햅틱 출력 장치를 찾지 못했습니다.");
                if(next<3&&now-began>=2+next*2)
                {Console.WriteLine(labels[next]);mixer.Stop();if(!mixer.Play(ids[next]))throw new IOException("체험 파형 재생 실패");next++;}
                Thread.Sleep(8);
            }
        }
        finally{mixer.Stop();hid.Release();}
        Console.WriteLine("A/B/C 중 무엇이 느껴졌는지 알려주세요. 게임 내 칼 털기 강도는 변경하지 않았습니다.");return 0;
    }
}
