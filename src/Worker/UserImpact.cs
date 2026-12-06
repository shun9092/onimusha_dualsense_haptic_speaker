namespace OnimushaDualSense;
static class UserImpact
{
    public const string Prefix="user:impact:";
    public static int Onset(float[] a)
    {
        float peak=a.Length==0?0:a.Max(Math.Abs),threshold=Math.Max(.00001f,peak*.04f);
        for(int i=0;i<a.Length/2;i++)if(Math.Max(Math.Abs(a[i*2]),Math.Abs(a[i*2+1]))>=threshold)return i;
        return -1;
    }
    public static string Prepare(IDictionary<string,float[]> samples,string source,string kind)
    {
        string key=Prefix+kind+":"+source;if(samples.ContainsKey(key))return key;
        float[] material=kind switch{"flick"=>FinisherFlick.Material,"guard"=>UserProfiles.Guard,"projectile"=>UserProfiles.Projectile,"clash"=>UserProfiles.Clash,_=>UserProfiles.Deflect};
        var original=samples[source];int desired=Onset(original),start=Math.Max(0,Onset(material));
        if(kind=="flick")start=0; // Keep the authored light preparation, rather than trimming it as silence.
        if(desired<0)desired=start;
        if(kind is "guard" or "flick")desired=0; // Confirmed guard event is the impact, not the later ringing audio.
        int length=desired*2+material.Length-start*2;
        if(length>96000*12)throw new InvalidDataException("Impact source duration");
        var wave=new float[length];Array.Copy(material,start*2,wave,desired*2,material.Length-start*2);
        samples[key]=wave;return key;
    }
}
