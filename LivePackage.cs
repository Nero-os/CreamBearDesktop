using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;

namespace CreamBear;

internal record RigSettings(Dictionary<string,string> Actions,Dictionary<string,string> Parameters,
    bool Physics=true,bool Gaze=true,bool Idle=true,string Voice="")
{
    public bool Valid => Actions is {Count:<=32} && Parameters is {Count:<=24} && Voice is {Length:<=500}
        && Actions.Concat(Parameters).All(x=>x.Key.Length<=48 && x.Value is {Length:<=256});
}

// Resolve only resources referenced by a model manifest. No archive extraction, scripts, sounds or remote URLs.
internal static class LivePackage
{
    const int MiB=1024*1024;
    const string Manifest=".model3.json";
    static readonly StringComparison Ignore=StringComparison.OrdinalIgnoreCase;
    static string Relative(string value)
    {
        var parts=value.Replace('\\','/').Split('/').Where(p=>p!=".").ToArray();
        if(parts.Length is 0 or >24 || value.Length>480 ||
            parts.Any(p=>string.IsNullOrEmpty(p) || p.Trim()!=p || p.EndsWith('.') ||
                p.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                System.Text.RegularExpressions.Regex.IsMatch(p,@"^(CON|NUL|PRN|AUX|LPT\d|COM\d)(\.|$)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
            throw new InvalidDataException("模型引用了不允许的路径，请将资源放在模型目录内。");
        return string.Join('/',parts);
    }
    static void Regular(string path)
    {
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("不支持链接文件或链接目录。");
    }
    static string Single(IEnumerable<string> names)
    {
        var found=names.Where(n=>n.EndsWith(Manifest,Ignore)).Take(2).ToArray();
        return found.Length switch {
            1=>found[0],0=>throw new InvalidDataException("未找到 .model3.json。请选择导出后的 Cubism 模型。"),
            _=>throw new InvalidDataException("发现多个模型，请单独选择要导入的 .model3.json。")
        };
    }

    public static (Outfit Item,byte[] Package) Import(string path)
    {
        path=Path.GetFullPath(path);
        Regular(path);
        if(Directory.Exists(path))
            path=Single(Directory.EnumerateFiles(path,"*.model3.json",new EnumerationOptions {
                RecurseSubdirectories=true,MaxRecursionDepth=5,AttributesToSkip=FileAttributes.ReparsePoint
            }));
        if(path.EndsWith(".zip",Ignore))
        {
            using var file=File.OpenRead(path);
            if(file.Length>128*MiB)throw new InvalidDataException("ZIP 请控制在 128 MB 以内。");
            using var archive=new ZipArchive(file,ZipArchiveMode.Read);
            if(archive.Entries.Count>2048)throw new InvalidDataException("压缩包文件过多。");
            var files=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach(var e in archive.Entries)
            {
                if(e.FullName.StartsWith("__MACOSX/",Ignore))continue;
                var name=Relative(e.FullName.TrimEnd('/','\\'));
                if(e.Name=="" || e.Name.StartsWith("._"))continue;
                if(!files.TryAdd(name,e))throw new InvalidDataException("压缩包内有重名文件。");
            }
            var manifest=Single(files.Keys);
            var prefix=manifest[..(manifest.LastIndexOf('/')+1)];
            return Build(manifest[prefix.Length..],name=>files.TryGetValue(prefix+name,out var entry)
                ? entry.Open():throw new InvalidDataException("压缩包缺少模型资源："+name));
        }
        if(!path.EndsWith(Manifest,Ignore))throw new InvalidDataException("请选择 .model3.json 或 ZIP 文件。");
        var folder=Path.GetDirectoryName(path)!;
        return Build(Path.GetFileName(path),name=>{
            string resource=folder;
            foreach(var part in name.Split('/'))
            {
                resource=Path.Combine(resource,part);
                if(!Path.Exists(resource))throw new InvalidDataException("缺少模型资源："+name);
                Regular(resource);
            }
            return File.OpenRead(resource);
        });
    }

    static (Outfit,byte[]) Build(string manifest,Func<string,Stream> open)
    {
        int remaining=64*MiB,clips=0;
        long pixels=0;
        byte[] Read(string file,string suffix,int max)
        {
            if(!file.EndsWith(suffix,Ignore))throw new InvalidDataException("模型资源类型不受支持："+suffix);
            using var stream=open(Relative(file));
            using var output=new MemoryStream();
            byte[] buffer=new byte[65536];
            int size;
            while((size=stream.Read(buffer))!=0)
            {
                remaining-=size;
                if(remaining<0 || output.Length+size>max)
                    throw new InvalidDataException("模型资源超出限制，合计最多 64 MB，单张贴图最多 24 MB。");
                output.Write(buffer,0,size);
            }
            return output.ToArray();
        }
        JsonElement Json(string name,string suffix)
        {
            var bytes=Read(name,suffix,4*MiB);
            return JsonSerializer.Deserialize<JsonElement>(bytes.AsSpan(bytes.AsSpan().StartsWith("\uFEFF"u8)?3:0));
        }
        var model=Json(manifest,Manifest);
        if(!model.TryGetProperty("FileReferences",out var files) ||
           !files.TryGetProperty("Moc",out var mocName) || !files.TryGetProperty("Textures",out var textureList))
            throw new InvalidDataException("清单缺少模型或贴图引用，请重新导出 .model3.json。");
        var moc=Read(mocName.GetString()!,".moc3",24*MiB);
        if(moc.Length<64 || !moc.AsSpan(0,4).SequenceEqual("MOC3"u8))
            throw new InvalidDataException("模型数据无效，请检查 .moc3 文件。");
        var textures=new List<byte[]>();
        foreach(var file in textureList.EnumerateArray())
        {
            var png=Read(file.GetString()!,".png",24*MiB);
            if(png.Length<33 || !png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
                throw new InvalidDataException("模型贴图必须是有效的 PNG。");
            int w=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)),h=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
            if(w is <=0 or >8192 || h is <=0 or >8192 || (pixels+=(long)w*h)>64L*MiB || textures.Count>=12)
                throw new InvalidDataException("贴图过大或过多，请导出更小的贴图。");
            textures.Add(png);
        }
        if(textures.Count==0)throw new InvalidDataException("模型缺少贴图。");
        var library=new List<object>();
        void Clip(JsonElement item,string group,bool expression)
        {
            if(++clips>256)throw new InvalidDataException("动作和表情合计最多 256 个。");
            var file=item.GetProperty("File").GetString()!;
            var suffix=expression?".exp3.json":".motion3.json";
            var data=Json(file,suffix);
            var name=Path.GetFileName(file)[..^suffix.Length];
            if(expression && item.TryGetProperty("Name",out var label))group=label.GetString()??"";
            library.Add(new {name,group,expression,data});
        }
        if(files.TryGetProperty("Motions",out var motions))
            foreach(var group in motions.EnumerateObject())
                foreach(var clip in group.Value.EnumerateArray())Clip(clip,group.Name,false);
        if(files.TryGetProperty("Expressions",out var expressions))
            foreach(var clip in expressions.EnumerateArray())Clip(clip,"",true);
        JsonElement? physics=files.TryGetProperty("Physics",out var physicsPath)
            ? Json(physicsPath.GetString()!,".physics3.json"):null;
        JsonElement? groups=model.TryGetProperty("Groups",out var m)?m:null;
        var title=manifest[..^Manifest.Length].Trim();
        if(title.Length is 0 or >24)title="Live2D 形象";
        var look=new Look(Guid.NewGuid().ToString("N"),title,new(),new(),10,false,new(new(),new()));
        return (new(look,[]),JsonSerializer.SerializeToUtf8Bytes(new {moc,textures,library,groups,physics}));
    }

    public static void Save(string path,byte[] bytes)
    {
        var temp=path+".tmp";
        try
        {
            File.WriteAllBytes(temp,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
            File.Move(temp,path);
        }
        finally {if(File.Exists(temp))File.Delete(temp);}
    }
    public static byte[] Load(string path)=>ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
}
