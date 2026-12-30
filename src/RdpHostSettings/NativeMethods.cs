using System.Runtime.InteropServices;

namespace RdpHostSettings;

internal static partial class NativeMethods
{
    [LibraryImport("user32.dll")]
    public static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBox(nint window, string text, string caption, uint type);

    /// <param name="languages">Elenco di nomi separati da caratteri nulli.</param>
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetProcessPreferredUILanguages(uint flags, string languages, out uint count);

    public const uint IconError = 0x10;

    public const uint LanguageName = 0x8;
}
