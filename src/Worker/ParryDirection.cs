using System.Numerics;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class ParryDirection
{
    static Vector3? Point(JsonNode? n)
    {
        if(n==null)return null;
        float x=n["x"]?.GetValue<float>()??float.NaN,y=n["y"]?.GetValue<float>()??float.NaN,z=n["z"]?.GetValue<float>()??float.NaN;
        return float.IsFinite(x)&&float.IsFinite(y)&&float.IsFinite(z)?new Vector3(x,y,z):null;
    }
    internal static Vector3 Project(Vector3 p,Vector3 camera,Quaternion rotation)
        =>Vector3.Transform(p-camera,Quaternion.Conjugate(Quaternion.Normalize(rotation)));
    public static object Read(JsonNode sample)
    {
        var raw=sample["blade_joints"];var cam=sample["camera_transform"];
        if(raw?["available"]?.GetValue<bool>()!=true||Point(cam?["position"]) is not Vector3 camera||cam?["rotation"] is not JsonNode r)
            return new{output="symmetric",reason="joint_or_camera_unavailable",contact_verified=false};
        var q=new Quaternion(r["x"]?.GetValue<float>()??float.NaN,r["y"]?.GetValue<float>()??float.NaN,r["z"]?.GetValue<float>()??float.NaN,r["w"]?.GetValue<float>()??float.NaN);
        if(!float.IsFinite(q.LengthSquared())||q.LengthSquared()<.5||q.LengthSquared()>1.5)
            return new{output="symmetric",reason="camera_rotation_invalid",contact_verified=false};
        var points=new List<object>();
        foreach(var entry in raw["entries"] as JsonArray??[])
            foreach(var joint in entry?["joints"] as JsonArray??[])
                if(Point(joint?["position"]) is Vector3 p)
                {
                    var v=Project(p,camera,q);
                    points.Add(new{index=joint?["index"]?.GetValue<int>(),name=joint?["name"]?.ToString(),camera_x=v.X,camera_y=v.Y,camera_z=v.Z});
                }
        return new{output="diagnostic_projection",reason="blade_axis_preview_available_contact_path_unverified",contact_verified=false,projected_candidates=points};
    }
    public static void Check()
    {
        Vector3 camera=new(3,4,5),p=camera+Vector3.UnitX;
        if(Vector3.Distance(Project(p,camera,Quaternion.Identity),Vector3.UnitX)>1e-5)throw new Exception("Camera-relative projection");
        var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI/2);
        if(Vector3.Distance(Project(camera+Vector3.Transform(Vector3.UnitX,q),camera,q),Vector3.UnitX)>1e-5)throw new Exception("Rotated camera projection");
        var unknown=System.Text.Json.JsonSerializer.Serialize(Read(JsonNode.Parse("{}")!));
        if(!unknown.Contains("symmetric")||!unknown.Contains("false"))throw new Exception("Unverified contact remains symmetric");
    }
}
