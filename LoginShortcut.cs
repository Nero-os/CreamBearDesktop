using System.Runtime.InteropServices;

namespace CreamBear;

// The shortcut itself is the preference. Reading it must never enable or repair it.
internal sealed class LoginShortcut(string folder,string executable)
{
    const string Description="奶油小熊 · 登录 Windows 时启动";
    const string Arguments="--startup";
    public string LinkPath => Path.Combine(folder,"奶油小熊.lnk");

    public (bool Enabled,bool OtherVersion) Read()
    {
        if(string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new InvalidDataException("无法访问 Windows 启动文件夹。");
        if(!File.Exists(LinkPath) && !Directory.Exists(LinkPath))return (false,false);
        if((File.GetAttributes(LinkPath) & (FileAttributes.ReparsePoint | FileAttributes.Directory))!=0)
            throw Conflict();
        string target="";
        WithLink(LinkPath,link=>{
            target=link.TargetPath;
            if(link.Description!=Description || link.Arguments!=Arguments ||
               !string.Equals(Path.GetFileName(target),"CreamBear.exe",StringComparison.OrdinalIgnoreCase))
                throw Conflict();
        });
        return (true,!string.Equals(target,executable,StringComparison.OrdinalIgnoreCase));
    }

    public void Set(bool enabled)
    {
        var current=Read();
        if(!enabled)
        {
            if(current.Enabled)File.Delete(LinkPath);
            return;
        }
        if(current==(true,false))return;
        if(!File.Exists(executable) || !string.Equals(Path.GetFileName(executable),"CreamBear.exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请从 CreamBear.exe 打开小熊后再开启自启。");
        // Save the complete link before replacing a previous version.
        var temp=Path.Combine(folder,$"CreamBear-{Guid.NewGuid():N}.lnk");
        try
        {
            WithLink(temp,link=>{
                link.TargetPath=executable;
                link.WorkingDirectory=Path.GetDirectoryName(executable);
                link.Arguments=Arguments;
                link.Description=Description;
                link.Save();
            });
            File.Move(temp,LinkPath,current.Enabled);
        }
        finally {if(File.Exists(temp))File.Delete(temp);}
    }

    static InvalidDataException Conflict()=>new("启动文件夹已有同名项目，已保留原文件。请先在 Windows 中检查。");

    static void WithLink(string path,Action<dynamic> use)
    {
        var type=Type.GetTypeFromProgID("WScript.Shell",throwOnError:true)!;
        object shell=Activator.CreateInstance(type)!;
        try
        {
            object shortcut=((dynamic)shell).CreateShortcut(path);
            try {use(shortcut);}
            finally {Marshal.ReleaseComObject(shortcut);}
        }
        finally {Marshal.ReleaseComObject(shell);}
    }
}
