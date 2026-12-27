namespace CreamBear;

internal sealed partial class Desktop
{
    Wardrobe wardrobe=Wardrobe.Empty();
    Outfit? draft;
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
        void Picture(Outfit item)=>Post(new {type="picture",item.Info.Id,item.Png});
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
            if(operation=="pick")
            {
                if(wardrobe.Items.Count>=Wardrobe.Limit)throw new InvalidDataException("形象库已满，请先移除一个形象。");
                string path;
                if(preview!=null)path=Path.Combine(AppContext.BaseDirectory,"web","bear.png");
                else
                {
                    if(pet || !IsActive){ShowLooks("cancel");return;}
                    var picker=new Microsoft.Win32.OpenFileDialog {
                        Title="导入小熊形象 · 仅保存在本机",Filter="PNG 和 JPG 图片|*.png;*.jpg;*.jpeg",
                        CheckFileExists=true,Multiselect=false
                    };
                    if(picker.ShowDialog(this)!=true){ShowLooks("cancel");return;}
                    path=picker.FileName;
                }
                draft=await Task.Run(()=>Outfit.Import(path));
            }
            else if(operation=="discard")draft=null;
            else
            {
                var next=operation switch {
                    "apply"=>wardrobe.Apply(msg.GetProperty("look").Deserialize<Look>(JsonSerializerOptions.Web),draft),
                    "remove"=>wardrobe.Remove(msg.GetProperty("id").GetString()??""),
                    _=>throw new InvalidDataException("未知形象操作。")
                };
                await Task.Run(()=>next.Save(LooksFile));
                wardrobe=next;
                draft=null;
            }
            ShowLooks(operation);
        }
        catch(InvalidDataException ex){ShowLooks("failed",ex.Message);}
        catch{ShowLooks("failed","处理形象失败，请检查图片格式和本机存储权限。");}
        finally{looksBusy=false;}
    }
}
