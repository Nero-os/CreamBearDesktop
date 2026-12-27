namespace CreamBear;

internal sealed partial class Desktop
{
    Wardrobe wardrobe=Wardrobe.Empty();
    Outfit? draft;
    byte[]? draftPackage;
    int rigRequest;
    string RigFile(string id)=>Path.Combine(root,"rig-"+Guid.ParseExact(id,"N").ToString("N")+".dat");

    async Task SendRig(string id,string request)
    {
        int current=++rigRequest;
        try
        {
            byte[] bytes;
            if(draft?.Info.Id==id && draftPackage!=null)bytes=draftPackage;
            else if(wardrobe.Find(id)?.Info.Rig!=null)bytes=await Task.Run(()=>LivePackage.Load(RigFile(id)));
            else throw new InvalidDataException();
            const int chunk=512*1024;
            for(int pos=0;pos<bytes.Length && !closed && current==rigRequest;pos+=chunk)
            {
                // The package is ASCII JSON (binary assets use base64).
                Post(new {type="rig",request,id,part=Encoding.UTF8.GetString(bytes,pos,Math.Min(chunk,bytes.Length-pos)),
                    last=pos+chunk>=bytes.Length});
                if(pos%(chunk*4)==0)await Task.Delay(1);
            }
        }
        catch {Post(new {type="rig",request,id,error="模型存档不可用，请重新导入。"});}
    }
    bool looksBusy,looksUnavailable;
    string LooksFile=>Path.Combine(root,"looks.dat");

    async Task AwaitLook()
    {
        for(int i=0;i<50;i++)
        {
            await Task.Delay(100);
            if(await Core.ExecuteScriptAsync("!$('#looks').inert")=="true")return;
        }
        throw new TimeoutException("形象操作超时");
    }
    async Task AwaitRig()
    {
        for(int i=0;i<60;i++)
        {
            await Task.Delay(100);
            if(await Core.ExecuteScriptAsync("document.body.classList.contains('rigReady')")=="true")return;
        }
        throw new TimeoutException("Live2D 预览超时");
    }

    void LoadLooks()
    {
        if(preview==null)
        {
            try {wardrobe=Wardrobe.Load(LooksFile);}
            catch {looksUnavailable=true;}
        }
    }

    void ShowLooks(string operation="",string error="")
    {
        // Send each processed PNG once per page, independently of profile and chat messages.
        void Picture(Outfit item){if(item.Png.Length>0)Post(new {type="picture",item.Info.Id,item.Png});}
        if(operation=="")foreach(var item in wardrobe.Items)Picture(item);
        if(draft!=null && operation is "" or "pick")Picture(draft);
        Post(new {
            type="looks",operation,wardrobe.Active,items=wardrobe.Items.Select(x=>x.Info),draft=draft?.Info,
            limit=Wardrobe.Limit,available=!looksUnavailable,
            error=looksUnavailable?"无法读取本机形象库，已保留原文件并暂用默认小熊。":error
        });
    }

    async Task ChangeLook(JsonElement msg)
    {
        if(looksBusy || looksUnavailable)return;
        looksBusy=true;
        try
        {
            var operation=msg.GetProperty("operation").GetString();
            if(operation is "pick" or "model" or "folder")
            {
                if(wardrobe.Items.Count>=Wardrobe.Limit)throw new InvalidDataException("形象库已满，请先移除一个形象。");
                string path;
                if(preview!=null)path=Path.Combine(AppContext.BaseDirectory,"web",operation=="pick"?"bear.png":"model");
                else if(operation=="folder")
                {
                    var folder=new Microsoft.Win32.OpenFolderDialog {Title="选择包含 .model3.json 的模型文件夹"};
                    if(pet || !IsActive || folder.ShowDialog(this)!=true){ShowLooks("cancel");return;}
                    path=folder.FolderName;
                }
                else
                {
                    if(pet || !IsActive){ShowLooks("cancel");return;}
                    var picker=new Microsoft.Win32.OpenFileDialog {
                        Title="导入小熊形象 · 仅保存在本机",Filter=operation=="pick"?"PNG 和 JPG 图片|*.png;*.jpg;*.jpeg":
                            "Live2D 模型或压缩包|*.model3.json;*.zip",
                        CheckFileExists=true,Multiselect=false
                    };
                    if(picker.ShowDialog(this)!=true){ShowLooks("cancel");return;}
                    path=picker.FileName;
                }
                if(operation=="pick")
                {
                    draft=await Task.Run(()=>Outfit.Import(path));
                    draftPackage=null;
                }
                else (draft,draftPackage)=await Task.Run(()=>LivePackage.Import(path));
                operation="pick";
            }
            else if(operation=="discard"){draft=null;draftPackage=null;}
            else
            {
                var next=operation switch {
                    "apply"=>wardrobe.Apply(msg.GetProperty("look").Deserialize<Look>(JsonSerializerOptions.Web),draft),
                    "remove"=>wardrobe.Remove(msg.GetProperty("id").GetString()??""),
                    _=>throw new InvalidDataException("未知形象操作。")
                };
                bool add=operation=="apply" && draftPackage!=null && draft?.Info.Id==next.Active;
                var removed=operation=="remove"?wardrobe.Find(msg.GetProperty("id").GetString()!):null;
                if(add)
                {
                    var png=msg.GetProperty("thumbnail").GetBytesFromBase64();
                    if(png.Length is <33 or >1048576 || !png.AsSpan(1,3).SequenceEqual("PNG"u8))
                        throw new InvalidDataException("请等待模型预览完成。");
                    next.Items[^1]=next.Items[^1] with {Png=png};
                }
                await Task.Run(()=>{
                    if(add)LivePackage.Save(RigFile(next.Active),draftPackage!);
                    try {next.Save(LooksFile);}
                    catch {if(add)File.Delete(RigFile(next.Active));throw;}
                });
                wardrobe=next;
                draft=null;
                draftPackage=null;
                if(removed?.Info.Rig!=null)
                {
                    try {File.Delete(RigFile(removed.Info.Id));}
                    catch {Post(new {type="notice",text="形象已移除，模型存档清理失败。"});}
                }
            }
            ShowLooks(operation);
        }
        catch(InvalidDataException ex){ShowLooks("failed",ex.Message);}
        catch(JsonException){ShowLooks("failed","模型清单或配套 JSON 数据格式不正确。");}
        catch{ShowLooks("failed","无法处理形象，请检查模型清单、图片格式和本机存储权限。");}
        finally{looksBusy=false;}
    }
}
