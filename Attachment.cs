using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace CreamBear;

internal sealed record Attachment(string Name,string Text,string? Image)
{
    public string Id {get;}=Guid.NewGuid().ToString("N");
    const string Images=".png .jpg .jpeg .bmp";
    const string Documents=".txt .md .log .csv .json .xml .cs .js .ts .py .html .css .yaml .yml";

    public static Attachment Read(string file)
    {
        var ext=Path.GetExtension(file).ToLowerInvariant();
        bool image=Images.Split(' ').Contains(ext);
        if(!image && !Documents.Split(' ').Contains(ext))
            throw new InvalidDataException("请选择图片或 UTF-8 文本、代码文件。");
        using var stream=File.OpenRead(file);
        if(stream.Length>(image?12*1024*1024:48000))
            throw new InvalidDataException(image?"请选择 12 MB 以内的图片。":"文件过大，请选择较短的文本片段。");
        var name=Path.GetFileName(file);
        if(!image)
        {
            using var reader=new StreamReader(stream,new UTF8Encoding(false,true),true);
            var text=reader.ReadToEnd();
            if(string.IsNullOrWhiteSpace(text)||text.Contains('\0')||text.Length>11000)
                throw new InvalidDataException("请选择非空的纯文本文件，最多 11000 字符。");
            return new(name,text,null);
        }
        using var input=System.Drawing.Image.FromStream(stream);
        if((long)input.Width*input.Height>40000000)throw new InvalidDataException("图片像素过多，请缩小后发送。");
        if(input.PropertyIdList.Contains(0x112) && input.GetPropertyItem(0x112)?.Value is {Length:>=2} orientation)
            input.RotateFlip(orientation[0] switch {
                6=>RotateFlipType.Rotate90FlipNone, 3=>RotateFlipType.Rotate180FlipNone,
                8=>RotateFlipType.Rotate270FlipNone, _=>RotateFlipType.RotateNoneFlipNone
            });
        return Encode(input,name);
    }

    public static Attachment Screen(Rectangle rect)
    {
        using var bitmap=new Bitmap(rect.Width,rect.Height);
        using(var g=Graphics.FromImage(bitmap))
            g.CopyFromScreen(rect.Location,System.Drawing.Point.Empty,rect.Size);
        return Encode(bitmap,"屏幕截图");
    }

    // Re-encode the pixels, discarding EXIF, path and embedded metadata.
    static Attachment Encode(System.Drawing.Image input,string name)
    {
        var jpeg=ImageCodecInfo.GetImageEncoders().First(c=>c.FormatID==ImageFormat.Jpeg.Guid);
        foreach(int edge in new[]{1920,1440,1080,800})
        {
            double scale=Math.Min(1d,(double)edge/Math.Max(input.Width,input.Height));
            using var output=new Bitmap(Math.Max(1,(int)(input.Width*scale)),Math.Max(1,(int)(input.Height*scale)));
            using(var g=Graphics.FromImage(output))
            {
                g.Clear(Color.White);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(input,0,0,output.Width,output.Height);
            }
            using var data=new MemoryStream();
            using var options=new EncoderParameters(1);
            options.Param[0]=new(System.Drawing.Imaging.Encoder.Quality,edge==800?65L:86L);
            output.Save(data,jpeg,options);
            if(data.Length<=512000)return new(name,"",Convert.ToBase64String(data.ToArray()));
        }
        throw new InvalidDataException("图片过大，请裁剪后再试。");
    }

    public async Task<string> Extract()
    {
        var engine=OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("zh-Hans-CN"))
            ?? OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidDataException("未安装 Windows OCR 语言包。");
        using var stream=new InMemoryRandomAccessStream();
        using(var writer=new DataWriter(stream))
        {
            writer.WriteBytes(Convert.FromBase64String(Image!));
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder=await BitmapDecoder.CreateAsync(stream);
        using var pixels=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore);
        var result=await engine.RecognizeAsync(pixels);
        return string.Join("\n",result.Lines.Select(l=>l.Text));
    }
}
