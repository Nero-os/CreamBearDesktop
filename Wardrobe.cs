using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;

namespace CreamBear;

internal record Framing(int Zoom=100,int X=0,int Y=0)
{
    public bool Valid => Zoom is >=60 and <=220 && X is >=-45 and <=45 && Y is >=-45 and <=45;
}
internal record Look(string Id,string Name,Framing Main,Framing Pet,int Focus=30,bool Flip=false,RigSettings? Rig=null)
{
    public void Validate()
    {
        if(!Guid.TryParseExact(Id,"N",out _) || string.IsNullOrWhiteSpace(Name) || Name.Length>24 ||
           Name.Any(char.IsControl) || Main?.Valid!=true || Pet?.Valid!=true || Focus is <0 or >100 || Rig?.Valid==false)
            throw new InvalidDataException("请检查形象名称和画面位置。");
    }
}
internal record Outfit(Look Info,byte[] Png)
{
    public static Outfit Import(string file)
    {
        if(Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg"))
            throw new InvalidDataException("请选择 PNG 或 JPG 图片。");
        using var stream=File.OpenRead(file);
        if(stream.Length is 0 or >12*1024*1024)throw new InvalidDataException("请选择 12 MB 以内的非空图片。");
        using var input=Image.FromStream(stream);
        if(input.RawFormat.Guid!=ImageFormat.Png.Guid && input.RawFormat.Guid!=ImageFormat.Jpeg.Guid)
            throw new InvalidDataException("仅支持 PNG 或 JPG 图片。");
        if((long)input.Width*input.Height>32_000_000 || Math.Max(input.Width,input.Height)>16384)
            throw new InvalidDataException("图片尺寸过大，请缩小后重试。");
        if(input.PropertyIdList.Contains(0x112) && input.GetPropertyItem(0x112)?.Value is {Length:>=2} orientation)
            input.RotateFlip(orientation[0] switch {
                2=>RotateFlipType.RotateNoneFlipX,3=>RotateFlipType.Rotate180FlipNone,4=>RotateFlipType.RotateNoneFlipY,
                5=>RotateFlipType.Rotate90FlipX,6=>RotateFlipType.Rotate90FlipNone,7=>RotateFlipType.Rotate270FlipX,
                8=>RotateFlipType.Rotate270FlipNone,_=>RotateFlipType.RotateNoneFlipNone
            });
        // Keep alpha, never retain source paths or original metadata.
        double ratio=Math.Min(1,1280.0/Math.Max(input.Width,input.Height));
        using var pixels=new Bitmap(Math.Max(1,(int)Math.Round(input.Width*ratio)),
            Math.Max(1,(int)Math.Round(input.Height*ratio)),PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(pixels))
        using(var attr=new ImageAttributes())
        {
            g.CompositingMode=CompositingMode.SourceCopy;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            attr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(input,new Rectangle(0,0,pixels.Width,pixels.Height),0,0,input.Width,input.Height,GraphicsUnit.Pixel,attr);
        }
        using var encoded=new MemoryStream();
        pixels.Save(encoded,ImageFormat.Png);
        return new(new(Guid.NewGuid().ToString("N"),"新形象",new(),new()),encoded.ToArray());
    }
}

// Keep picture data separate from the frequently saved user profile.
internal record Wardrobe(string Active,List<Outfit> Items)
{
    public const int Limit=6;
    public static Wardrobe Empty()=>new("",[]);
    public Outfit? Find(string id)=>Items.FirstOrDefault(x=>x.Info.Id==id);

    public Wardrobe Apply(Look? selection,Outfit? pending)
    {
        if(selection==null)return this with {Active=""};
        selection.Validate();
        var found=Find(selection.Id);
        if(((found??pending)?.Info.Rig==null)!=(selection.Rig==null))
            throw new InvalidDataException("形象类型不匹配，请重新选择。");
        if(found!=null)return new(selection.Id,Items.Select(x=>x==found?x with {Info=selection}:x).ToList());
        if(pending?.Info.Id!=selection.Id)throw new InvalidDataException("请重新选择图片。");
        if(Items.Count>=Limit)throw new InvalidDataException("最多保存 6 个自定义形象，请先移除一个。");
        return new(selection.Id,[..Items,pending with {Info=selection}]);
    }
    public Wardrobe Remove(string id)
    {
        if(Find(id)==null)throw new InvalidDataException("未找到这个形象。");
        return new(Active==id?"":Active,Items.Where(x=>x.Info.Id!=id).ToList());
    }

    public static Wardrobe Load(string path)
    {
        if(!File.Exists(path))return Empty();
        var raw=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        var result=JsonSerializer.Deserialize<Wardrobe>(raw)??throw new InvalidDataException();
        if(result.Items.Count>Limit || result.Active!="" && result.Find(result.Active)==null)throw new InvalidDataException();
        foreach(var item in result.Items)item.Info.Validate();
        return result;
    }
    public void Save(string path)
    {
        var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),null,DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path+".tmp",bytes);
        File.Move(path+".tmp",path,true);
    }
}
