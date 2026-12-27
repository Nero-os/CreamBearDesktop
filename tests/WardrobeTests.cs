using System.Drawing;
using System.Drawing.Imaging;

namespace CreamBear;

internal static class WardrobeTests
{
    public static void Run(Action<bool,string> check,string root)
    {
        static bool Rejects(Action action)
        {
            try {action();return false;}
            catch(InvalidDataException){return true;}
        }
        string path=Path.Combine(root,"looks.dat"),file=Path.Combine(root,"透明 图片.png");
        check(Wardrobe.Load(path).Active=="","wardrobe starts on original");
        using(var input=new Bitmap(1500,600))
        {
            input.SetPixel(700,300,Color.Plum);
            input.Save(file,ImageFormat.Png);
            input.Save(file+".jpg",ImageFormat.Jpeg);
        }
        var draft=Outfit.Import(file);
        using(var stream=new MemoryStream(draft.Png))
        using(var decoded=new Bitmap(stream))
            check(decoded.Width==1280 && decoded.GetPixel(0,0).A==0,"wardrobe caps size and preserves alpha");
        var photo=Outfit.Import(file+".jpg");
        check(photo.Png[0]==137 && photo.Info.Id!=draft.Info.Id,"wardrobe re-encodes JPEG");
        var style=draft.Info with {Name="新的小熊",Main=new(156,2,-10),Pet=new(90),Flip=true,Focus=18};
        var empty=Wardrobe.Empty();
        check(Rejects(()=>empty.Apply(style,null)) && Rejects(()=>empty.Apply(style,photo)) &&
            Rejects(()=>empty.Apply(style with {Pet=new(500)},draft)) &&
            Rejects(()=>empty.Apply(style with {Name=" "},draft)),"wardrobe refuses stale drafts and invalid settings");
        var saved=empty.Apply(style,draft);
        saved.Save(path);
        File.Delete(file);
        var loaded=Wardrobe.Load(path);
        check(loaded.Active==style.Id && loaded.Find(style.Id)?.Info==style &&
            loaded.Items.Single().Png.SequenceEqual(draft.Png) && !File.ReadAllBytes(path).AsSpan().StartsWith("{"u8),
            "wardrobe encrypted independent copy, two frames and avatar");
        var changed=loaded.Apply(style with {Name="另一只"},null);
        check(changed.Items.Count==1 && changed.Items[0].Info.Name=="另一只" && loaded.Items[0].Info==style,
            "wardrobe replaces settings without mutating saved state");
        var alternate=changed.Apply(photo.Info,photo);
        var original=alternate.Apply(null,null);
        check(original.Active=="" && original.Items.Count==2 && alternate.Remove(style.Id).Active==photo.Info.Id &&
            alternate.Remove(photo.Info.Id).Active=="","wardrobe restore, delete and fallback");
        while(alternate.Items.Count<Wardrobe.Limit)
        {
            var next=photo with {Info=photo.Info with {Id=Guid.NewGuid().ToString("N")}};
            alternate=alternate.Apply(next.Info,next);
        }
        var extra=photo with {Info=photo.Info with {Id=Guid.NewGuid().ToString("N")}};
        check(Rejects(()=>alternate.Apply(extra.Info,extra)) && alternate.Apply(style,null).Active==style.Id,
            "wardrobe limit still allows switching");
        File.WriteAllText(file+".svg","<svg/>");
        check(Rejects(()=>Outfit.Import(file+".svg")),"wardrobe rejects unsupported files");
    }
}
