using System.IO.Compression;
using System.Text.Json.Nodes;

namespace CreamBear;

internal static class LivePackageTests
{
    public static void Run(Action<bool,string> check,string root)
    {
        var folder=Path.Combine(AppContext.BaseDirectory,"model");
        var manifest=Path.Combine(folder,"CreamBear.model3.json");
        var first=LivePackage.Import(folder);
        var direct=LivePackage.Import(manifest);
        using var json=JsonDocument.Parse(first.Package);
        var model=json.RootElement;
        check(first.Item.Info.Rig?.Valid==true && first.Package.SequenceEqual(direct.Package) &&
            model.GetProperty("library").GetArrayLength()==11 && model.GetProperty("textures").GetArrayLength()==1 &&
            model.GetProperty("physics").GetProperty("PhysicsSettings").GetArrayLength()==2,"Live2D manifest and folder");
        var zip=Path.Combine(root,"模型.zip");
        ZipFile.CreateFromDirectory(folder,zip,CompressionLevel.Fastest,true);
        var packed=LivePackage.Import(zip);
        check(packed.Package.SequenceEqual(direct.Package),"Live2D nested ZIP imports identical assets");
        var path=Path.Combine(root,"model.dat");
        LivePackage.Save(path,packed.Package);
        check(!File.ReadAllBytes(path).SequenceEqual(packed.Package) && LivePackage.Load(path).SequenceEqual(packed.Package),
            "Live2D encrypted assets");
        var info=first.Item.Info with {Rig=new(new(){{"nod","clip1"}},new(){{"ParamEyeLOpen","Left"}})};
        var book=Wardrobe.Empty().Apply(info,first.Item);
        var state=Path.Combine(root,"rig-book.dat");
        book.Save(state);
        var saved=Wardrobe.Load(state).Find(info.Id)!.Info;
        check(saved.Rig?.Actions["nod"]=="clip1" && saved.Rig.Parameters["ParamEyeLOpen"]=="Left","Live2D mapping round trip");
        static bool Refused(Action call)
        {
            try {call();return false;}catch(InvalidDataException){return true;}
        }
        check(Refused(()=>book.Apply(info with {Rig=null},null)),"Live2D rejects model type changes");
        using(var archive=ZipFile.Open(zip,ZipArchiveMode.Update))archive.CreateEntry("../escape.png");
        check(Refused(()=>LivePackage.Import(zip)) && !File.Exists(Path.Combine(root,"escape.png")),"Live2D unsafe archive rejected without extraction");
        var temp=Path.Combine(root,"test.model3.json");
        var node=JsonNode.Parse(File.ReadAllText(manifest))!;
        foreach(var name in new[]{"../outside.moc3","https://example.org/a.moc3","C:/x.moc3","unavailable.moc3"})
        {
            node["FileReferences"]!["Moc"]=name;
            File.WriteAllText(temp,node.ToJsonString());
            check(Refused(()=>LivePackage.Import(temp)),"Live2D refuses missing or nonlocal resource");
        }
        var old=JsonSerializer.Deserialize<Look>("""{"Id":"abcdef","Name":"old","Main":{},"Pet":{}}""");
        check(old?.Rig==null,"Live2D existing image records remain valid");
    }
}
