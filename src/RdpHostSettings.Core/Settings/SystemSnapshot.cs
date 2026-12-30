using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Settings;

/// <summary>Lo stato del PC in un certo momento, limitato ai valori che l'app può modificare.</summary>
public sealed class SystemSnapshot
{
    private readonly IReadOnlyDictionary<string, bool> _keys;

    public SystemSnapshot(
        IReadOnlyDictionary<ValueId, ValueState> values,
        IReadOnlyDictionary<string, bool> keys,
        RemoteDesktopStatus remoteDesktop,
        SystemInfo system)
    {
        Values = values;
        _keys = keys;
        RemoteDesktop = remoteDesktop;
        System = system;
    }

    public IReadOnlyDictionary<ValueId, ValueState> Values { get; }

    public RemoteDesktopStatus RemoteDesktop { get; }

    public SystemInfo System { get; }

    public ValueState Get(ValueId id) => Values.GetValueOrDefault(id) ?? ValueState.Absent;

    public bool KeyExists(string key) => _keys.GetValueOrDefault(RegistryPath.Normalize(key));

    public static SystemSnapshot Read(ISystemBackend backend, IEnumerable<ValueId> ids)
    {
        var local = backend.LocalPolicy.Read();
        var values = ids.ToDictionary(id => id, id => new ValueState(backend.Registry.Read(id), local.GetValueOrDefault(id)));
        var keys = values.Keys.Select(id => id.Key).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(key => key, backend.Registry.KeyExists, StringComparer.OrdinalIgnoreCase);
        return new SystemSnapshot(values, keys, backend.RemoteDesktop.Read(), backend.Info.Read());
    }
}
