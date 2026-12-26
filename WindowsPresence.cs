using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CreamBear;

internal static class WindowsPresence
{
    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint Size,Tick; }

    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left,Top,Right,Bottom; }

    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window,out int process);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window,out Bounds rect);

    public static Presence Read(CompanionOptions options)
    {
        int? idle=null;
        if(options.Idle)
        {
            var input=new LastInput{Size=(uint)Marshal.SizeOf<LastInput>()};
            if(GetLastInputInfo(ref input))
                idle=(int)(unchecked((uint)Environment.TickCount-input.Tick)/1000);
        }
        if(!options.Apps)return new(IdleSeconds:idle);
        var handle=GetForegroundWindow();
        if(handle==0 || GetWindowThreadProcessId(handle,out var id)==0)return new(IdleSeconds:idle);
        if(id==Environment.ProcessId)return new("奶油小熊",false,idle);
        string? app=null;
        try
        {
            using var process=Process.GetProcessById(id);
            app=process.ProcessName;
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The foreground process may have exited or have protected metadata.
        }
        bool full=false;
        if(app is not ("explorer" or "ShellExperienceHost" or "SearchHost" or "StartMenuExperienceHost")
            && GetWindowRect(handle,out var r))
        {
            var screen=Forms.Screen.FromHandle(handle).Bounds;
            full=r.Left<=screen.Left && r.Top<=screen.Top && r.Right>=screen.Right && r.Bottom>=screen.Bottom;
        }
        return new(app,full,idle);
    }
}
