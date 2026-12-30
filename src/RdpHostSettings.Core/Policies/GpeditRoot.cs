using System.Runtime.InteropServices;

namespace RdpHostSettings.Core.Policies;

/// <summary>
/// I due nodi in cima all'albero di gpedit, per esempio "Configurazione computer" e "Modelli amministrativi".
/// Non sono nei file ADML: si leggono dalle risorse di gpedit, nella stessa lingua dei criteri.
/// </summary>
public static partial class GpeditRoot
{
    private const uint ComputerConfigurationId = 29; // gpedit.dll
    private const uint AdministrativeTemplatesId = 19; // AdmTmpl.dll
    private const uint LoadAsDataFile = 0x2;
    private const uint LoadAsImageResource = 0x20;

    public static IReadOnlyList<string> Read(string language) =>
    [
        Text("gpedit.dll", ComputerConfigurationId, language) ?? "Computer Configuration",
        Text("AdmTmpl.dll", AdministrativeTemplatesId, language) ?? "Administrative Templates",
    ];

    private static unsafe string? Text(string file, uint id, string language)
    {
        var path = Path.Combine(Environment.SystemDirectory, language, file + ".mui");
        var module = LoadLibraryEx(path, 0, LoadAsDataFile | LoadAsImageResource);
        if (module == 0)
        {
            return null;
        }

        try
        {
            // Con dimensione 0 LoadString restituisce un puntatore al testo dentro la risorsa e la sua lunghezza.
            char* text;
            var length = LoadString(module, id, &text, 0);
            return length > 0 ? new string(text, 0, length) : null;
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint LoadLibraryEx(string path, nint reserved, uint flags);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeLibrary(nint module);

    [LibraryImport("user32.dll", EntryPoint = "LoadStringW")]
    private static unsafe partial int LoadString(nint module, uint id, char** text, int size);
}
