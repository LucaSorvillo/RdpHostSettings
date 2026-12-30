using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Simulation;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Tests;

/// <summary>Un PC simulato con i criteri di prova, più qualche scorciatoia.</summary>
internal sealed class TestPc
{
    public const string TerminalServices = @"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services";
    public const string TermDD = @"SYSTEM\CurrentControlSet\Services\TermDD";
    public const string WinStations = @"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations";
    public const string RdpTcp = WinStations + @"\RDP-Tcp";
    public const string SystemProfile = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    public const string Lanman = @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters";

    public static readonly SettingsCatalog Catalog = SettingsCatalog.Load();
    public static readonly PolicyCatalog Policies = ReadPolicies("it-IT");

    public TestPc(string scenario = Scenario.DefaultName, IDataStore? data = null, PolicyCatalog? policies = null)
        : this(Scenario.Load(scenario), data, policies)
    {
    }

    public TestPc(Scenario scenario, IDataStore? data = null, PolicyCatalog? policies = null)
    {
        Backend = new SimulatedBackend(scenario);
        Data = data ?? new MemoryDataStore();
        Session = new HostSession(Backend, Data, Catalog, policies ?? Policies, Time);
    }

    public TestTime Time { get; } = new();

    public SimulatedBackend Backend { get; }

    public IDataStore Data { get; }

    public HostSession Session { get; }

    public SettingsWorkspace Workspace => Session.Workspace;

    public static string FixtureFolder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "PolicyDefinitions");

    public static PolicyCatalog ReadPolicies(string language) => PolicyCatalogReader.Read(FixtureFolder, language);

    public static ValueDescriber Describer(string language = "it") => new(Catalog, Policies, new Localizer(language));

    public static ValueId Ts(string name) => new(TerminalServices, name);

    public static RegistryData D(uint number) => RegistryData.DWord(number);

    public static PolicyDefinition Policy(string name) => Policies.Find(name) ?? throw new InvalidOperationException(name);

    public Preset Preset(string id) => Catalog.GetPreset(id);

    public async Task<ApplyReport> ApplyPreset(string id)
    {
        Workspace.SelectPreset(Preset(id));
        return await Session.ApplyAsync();
    }

    /// <summary>Tutto lo stato del PC in testo, per confrontare prima e dopo.</summary>
    public string Dump() => string.Join('\n',
    [
        .. Backend.Keys.Select(key => "chiave " + key.ToUpperInvariant()).Order(StringComparer.Ordinal),
        .. Backend.Values.Select(pair => $"valore {pair.Key.ToString().ToUpperInvariant()} = {pair.Value.TypeName} {pair.Value}").Order(StringComparer.Ordinal),
        .. Backend.LocalEntries.Select(pair => $"criterio {pair.Key.ToString().ToUpperInvariant()} = {pair.Value.Data?.ToString() ?? "elimina"}").Order(StringComparer.Ordinal),
        Backend.RemoteDesktop.Read().ToString(),
    ]);
}

internal sealed class TestTime : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.Now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan time) => _now += time;
}

/// <summary>Una cartella dei dati in cui non si riesce a scrivere.</summary>
internal sealed class ReadOnlyDataStore : IDataStore
{
    public string? Location => null;

    public IReadOnlyList<string> List(string folder) => [];

    public string? Read(string path) => null;

    public void Write(string path, string content) => throw new UnauthorizedAccessException("Cartella in sola lettura.");

    public void Delete(string path) => throw new UnauthorizedAccessException("Cartella in sola lettura.");
}
