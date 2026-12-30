using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.ViewModels;

/// <summary>Il testo copiato per un valore di registro: la prima riga si può incollare nella barra di regedit.</summary>
internal static class RegistryClipboard
{
    public static string Format(ValueId id, RegistryData? data, Localizer text) =>
        $"HKEY_LOCAL_MACHINE\\{id.Key}\n{id.Name}" + (data is null ? $" = {text["Value_Absent"]}" : $" ({data.TypeName}) = {data}");
}
