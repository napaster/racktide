using System.Diagnostics;
using System.Runtime.InteropServices;

// The visible window belongs to Chromium, so the launcher's EXE icon alone is
// insufficient. Apply identity only to this owned profile's browser window.
internal sealed class WindowIdentity : IDisposable
{
    nint small, large;
    public static async Task<WindowIdentity> Attach(Process browser, string path)
    {
        var identity = new WindowIdentity();
        if (!File.Exists(path)) return identity;
        var deadline = DateTime.UtcNow.AddSeconds(12);
        nint window = 0;
        while (!browser.HasExited && DateTime.UtcNow < deadline)
        {
            browser.Refresh(); window = browser.MainWindowHandle;
            if (window != 0) break;
            await Task.Delay(150);
        }
        if (window == 0) return identity;
        identity.small = LoadImage(0, path, 1, 32, 32, 0x10);
        identity.large = LoadImage(0, path, 1, 256, 256, 0x10);
        if (identity.small != 0) SendMessageTimeout(window, 0x80, 0, identity.small, 2, 1000, out _);
        if (identity.large != 0) SendMessageTimeout(window, 0x80, 1, identity.large, 2, 1000, out _);
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref iid, out var store) == 0)
        {
            try
            {
                Set(store, 5, "tokrist.RackTide.Console");
                Set(store, 3, path + ",0");
                store.Commit();
            }
            catch (COMException) { /* Shell identity must not disable game-exit ownership. */ }
            finally { Marshal.ReleaseComObject(store); }
        }
        return identity;
    }
    static void Set(IPropertyStore store, uint id, string text)
    {
        var key = new PropertyKey { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = id };
        var value = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(text) };
        try { Marshal.ThrowExceptionForHR(store.SetValue(ref key, ref value)); }
        finally { Marshal.FreeCoTaskMem(value.Pointer); }
    }
    public void Dispose() { if (small != 0) DestroyIcon(small); if (large != 0) DestroyIcon(large); }
    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Pointer; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(nint window, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "LoadImageW")] static extern nint LoadImage(nint instance, string name, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern nint SendMessageTimeout(nint window, uint message, nuint wparam, nint lparam, uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
}
