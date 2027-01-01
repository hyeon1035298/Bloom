using System;
using System.Runtime.InteropServices;
using System.Text;
using Bloom.Native;

namespace Bloom.Search;

/// IShellLinkW, only to read what a shortcut says: its target, arguments and AppUserModelID (no resolve / no disk search).
internal sealed class LinkResolver : IDisposable
{
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr fd, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
        // the rest of the vtable is not used
    }

    [ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID(out Guid clsid);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string? file, bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string file);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string file);
    }

    private object? link;

    public string? Target(string lnk)
    {
        try
        {
            return Load(lnk) is { } l ? TargetOf(l) : null;
        }
        catch
        {
            return null;
        }
    }

    /// Its target, the arguments it starts it with and the AppUserModelID it carries, each null when it has none.
    public (string? Target, string? Arguments, string? AppId) Read(string lnk)
    {
        try
        {
            // a shell link loaded a second time keeps the first file's properties: each file gets a link of its own
            Dispose();
            if (Load(lnk) is not { } l) return default;
            string? target = TargetOf(l);
            var args = new StringBuilder(1024);
            l.GetArguments(args, args.Capacity);
            string id = link is IPropertyStore store ? PropertyStore.Text(store, AppIds.Key) : "";
            string said = args.ToString().Trim();
            return (target, said.Length > 0 ? said : null, id.Length > 0 ? id : null);
        }
        catch
        {
            return default;
        }
    }

    private IShellLinkW? Load(string lnk)
    {
        link ??= Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!);
        if (link is null) return null;
        ((IPersistFile)link).Load(lnk, 0);
        return (IShellLinkW)link;
    }

    private static string? TargetOf(IShellLinkW l)
    {
        var sb = new StringBuilder(520);
        l.GetPath(sb, sb.Capacity, IntPtr.Zero, 0x4 /* SLGP_RAWPATH */);
        string s = Environment.ExpandEnvironmentVariables(sb.ToString());
        return s.Length > 0 ? s : null;
    }

    public void Dispose()
    {
        if (link is not null) Marshal.ReleaseComObject(link);
        link = null;
    }
}
