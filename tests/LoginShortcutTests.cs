namespace CreamBear;

internal static class LoginShortcutTests
{
    public static void Run(Action<bool,string> check,string root)
    {
        // Use an isolated directory and inert files, never the current user's Startup folder.
        string folder=Directory.CreateDirectory(Path.Combine(root,"启动项")).FullName;
        string Exe(string name)
        {
            var dir=Directory.CreateDirectory(Path.Combine(root,name));
            var file=Path.Combine(dir.FullName,"CreamBear.exe");
            File.WriteAllText(file,"");
            return file;
        }
        var old=new LoginShortcut(folder,Exe("旧 版本"));
        var current=new LoginShortcut(folder,Exe("新版"));
        check(old.Read()==(false,false) && !File.Exists(old.LinkPath),"startup off by default");
        old.Set(true);
        old.Set(true);
        check(old.Read()==(true,false) && Directory.GetFiles(folder).Length==1,"startup enabled once");
        check(current.Read()==(true,true) && old.Read()==(true,false),"startup detects moved executable without changing it");
        current.Set(true);
        check(current.Read()==(true,false) && old.Read()==(true,true),"startup retargets on request");
        current.Set(false);
        current.Set(false);
        check(current.Read()==(false,false) && !Directory.EnumerateFileSystemEntries(folder).Any(),"startup disabled and cleaned up");
        File.WriteAllText(current.LinkPath,"unrelated file");
        foreach(bool value in new[]{true,false})
        {
            bool rejected=false;
            try {current.Set(value);}
            catch(InvalidDataException){rejected=true;}
            catch(System.Runtime.InteropServices.COMException){rejected=true;}
            check(rejected && File.ReadAllText(current.LinkPath)=="unrelated file","startup preserves foreign file on "+value);
        }
    }
}
