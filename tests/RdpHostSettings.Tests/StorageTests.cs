using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Simulation;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Tests;

/// <summary>Backup, ripristino, importazione e preset personali.</summary>
public class StorageTests
{
    [Fact]
    public async Task Restoring_the_initial_state_puts_everything_back()
    {
        foreach (var scenario in Scenario.BuiltInNames)
        {
            var pc = new TestPc(scenario);
            var before = pc.Dump();

            await pc.ApplyPreset("betterrdp-gaming");
            pc.Workspace.ResetOtherPolicies(true);
            pc.Workspace.SetSwitch(RemoteDesktopSwitch.Enabled, false);
            await pc.Session.ApplyAsync();
            await pc.ApplyPreset("default");
            Assert.NotEqual(before, pc.Dump());

            pc.Session.SelectBackup(pc.Session.Backups.Initial!);
            Assert.True(pc.Workspace.HasChanges); // prima l'anteprima, poi Applica
            var report = await pc.Session.ApplyAsync();

            Assert.True(report.IsSuccess);
            Assert.Equal(before, pc.Dump());
        }
    }

    [Fact]
    public async Task Every_apply_makes_a_backup_of_the_state_before_it()
    {
        var pc = new TestPc();
        var clean = pc.Dump();
        await pc.ApplyPreset("betterrdp-standard");
        var standard = pc.Dump();
        pc.Time.Advance(TimeSpan.FromMinutes(1));
        await pc.ApplyPreset("betterrdp-gaming");

        var backups = pc.Session.Backups.List();
        Assert.Equal([BackupKind.Initial, BackupKind.Automatic, BackupKind.Automatic], backups.Select(backup => backup.Kind));

        pc.Session.SelectBackup(backups[1]);
        await pc.Session.ApplyAsync();
        Assert.Equal(standard, pc.Dump());

        pc.Session.SelectBackup(backups[2]);
        await pc.Session.ApplyAsync();
        Assert.Equal(clean, pc.Dump());
    }

    [Fact]
    public void Only_the_last_20_automatic_backups_are_kept()
    {
        var pc = new TestPc();
        var imported = pc.Session.Backups.AddImported(pc.Session.Backups.Initial!);
        for (var i = 0; i < 25; i++)
        {
            pc.Time.Advance(TimeSpan.FromMinutes(1));
            pc.Session.Backups.AddAutomatic(pc.Workspace.Current);
        }

        var backups = pc.Session.Backups.List();
        Assert.Equal(20, backups.Count(backup => backup.Kind == BackupKind.Automatic));
        Assert.Equal(pc.Time.GetUtcNow(), backups[1].CreatedAt);
        Assert.Contains(backups, backup => backup.Id == imported.Id);
        Assert.NotNull(pc.Session.Backups.Initial);
    }

    [Fact]
    public async Task The_initial_state_is_never_overwritten_or_deleted()
    {
        var pc = new TestPc();
        var file = pc.Data.Read(pc.Session.Backups.Initial!.Id);
        await pc.ApplyPreset("betterrdp-standard");

        // Un nuovo avvio con un PC già modificato non lo tocca, nemmeno se il file è rovinato.
        _ = new HostSession(pc.Backend, pc.Data, TestPc.Catalog, TestPc.Policies);
        Assert.Equal(file, pc.Data.Read(pc.Session.Backups.Initial!.Id));
        Assert.Throws<InvalidOperationException>(() => pc.Session.Backups.Delete(pc.Session.Backups.Initial!));

        var id = pc.Session.Backups.Initial!.Id;
        pc.Data.Write(id, "rovinato");
        _ = new HostSession(pc.Backend, pc.Data, TestPc.Catalog, TestPc.Policies);
        Assert.Equal("rovinato", pc.Data.Read(id));
        Assert.Null(pc.Session.Backups.Initial);
        Assert.Equal([id], pc.Session.Backups.Unreadable);
    }

    [Fact]
    public void Backups_record_type_absence_key_and_local_policy()
    {
        var backup = new TestPc("valori-misti").Session.Backups.Initial!;
        BackupEntry Entry(ValueId id) => backup.Entries.Single(entry => entry.Id == id);

        Assert.Equal(new ValueState(TestPc.D(3), new PolicyEntry(TestPc.D(2))), Entry(TestPc.Ts("ImageQuality")).State);
        Assert.Equal(new ValueState(null, PolicyEntry.Delete), Entry(TestPc.Ts("MaxCompressionLevel")).State);
        Assert.Equal(ValueState.Absent, Entry(new ValueId(TestPc.TermDD, "FlowControlDisable")).State);
        Assert.False(Entry(new ValueId(TestPc.TermDD, "FlowControlDisable")).KeyExisted);
        Assert.True(Entry(TestPc.Ts("ImageQuality")).KeyExisted);
        Assert.Equal(new BackupSwitches(true, false), backup.Switches);
        Assert.Equal("Windows 11 Pro 26H2 (26300)", backup.Windows);
    }

    [Fact]
    public void Importing_keeps_only_valid_catalog_values()
    {
        var pc = new TestPc("valori-misti");
        var json = BackupStore.Export(pc.Session.Backups.Initial!)
            .Replace("\"name\": \"DWMFRAMEINTERVAL\"", "\"name\": \"PortNumber\"")
            .Replace("\"name\": \"SystemResponsiveness\",\r\n      \"keyExisted\": true,\r\n      \"type\": \"REG_DWORD\",\r\n      \"value\": 10", "\"name\": \"SystemResponsiveness\",\r\n      \"type\": \"REG_DWORD\",\r\n      \"value\": 5000")
            .Replace("\"name\": \"SystemResponsiveness\",\n      \"keyExisted\": true,\n      \"type\": \"REG_DWORD\",\n      \"value\": 10", "\"name\": \"SystemResponsiveness\",\n      \"type\": \"REG_DWORD\",\n      \"value\": 5000");

        var result = StateFile.Import("file", json, TestPc.Catalog);

        Assert.Null(result.Backup!.Switches); // Desktop remoto e NLA non sono nel catalogo
        Assert.Equal(BackupKind.Imported, result.Backup.Kind);
        Assert.Equal(19, result.Backup.Entries.Count);
        Assert.All(result.Backup.Entries, entry => Assert.NotNull(TestPc.Catalog.Find(entry.Id)));
        Assert.Contains(new IgnoredValue(new ValueId(TestPc.WinStations, "PortNumber"), IgnoredReason.NotInCatalog), result.Ignored);
        Assert.Contains(new IgnoredValue(new ValueId(TestPc.SystemProfile, "SystemResponsiveness"), IgnoredReason.InvalidData), result.Ignored);
        Assert.Contains(new IgnoredValue(TestPc.Ts("MaxMonitors"), IgnoredReason.NotInCatalog), result.Ignored);
        Assert.True(result.HasIgnoredSwitches);
    }

    [Fact]
    public void Importing_does_not_report_policies_that_were_not_configured()
    {
        var json = BackupStore.Export(new TestPc("betterrdp-gaming").Session.Backups.Initial!);
        Assert.Empty(StateFile.Import("file", json, TestPc.Catalog).Ignored);
    }

    [Fact]
    public void The_session_adds_what_it_imports_without_overwriting_anything()
    {
        var pc = new TestPc("betterrdp-gaming");
        var backup = pc.Session.Import(BackupStore.Export(pc.Session.Backups.Initial!)).Backup!;
        Assert.Equal(BackupKind.Imported, backup.Kind);
        Assert.Contains(pc.Session.Backups.List(), item => item.Id == backup.Id);

        var saved = pc.Session.Presets.Save("Ufficio", pc.Workspace.CapturePreset());
        var file = PresetStore.Export(saved);
        Assert.Equal("Ufficio (2)", pc.Session.Import(file).Preset!.Name);
        Assert.Equal("Ufficio (3)", pc.Session.Import(file).Preset!.Name);
        Assert.Equal("default (2)", pc.Session.Import(file.Replace("Ufficio", "default")).Preset!.Name);
        Assert.Equal(4, pc.Session.Presets.List().Count);
    }

    [Fact]
    public void Imported_names_are_never_empty_or_too_long()
    {
        var pc = new TestPc();
        var file = PresetStore.Export(pc.Session.Presets.Save("Nome", pc.Workspace.CapturePreset()));
        Assert.Equal("Import", pc.Session.Import(file.Replace("Nome", "  ")).Preset!.Name);
        Assert.True(pc.Session.Import(file.Replace("Nome", new string('x', 500))).Preset!.Name.Length <= PresetStore.MaxNameLength);
    }

    [Theory]
    [InlineData("ciao", StateFileError.UnknownFormat)]
    [InlineData("[]", StateFileError.UnknownFormat)]
    [InlineData("{ \"format\": \"Altro\", \"version\": 1 }", StateFileError.UnknownFormat)]
    [InlineData("{ \"format\": \"RdpHostSettings\", \"version\": \"uno\" }", StateFileError.UnknownFormat)]
    [InlineData("{ \"format\": \"RdpHostSettings\", \"version\": 1 }", StateFileError.UnknownFormat)]
    [InlineData("{ \"format\": \"RdpHostSettings\", \"version\": 1, \"kind\": \"altro\", \"values\": [] }", StateFileError.UnknownFormat)]
    [InlineData("{ \"format\": \"RdpHostSettings\", \"version\": 2, \"cose\": \"nuove\" }", StateFileError.NewerVersion)]
    [InlineData("{ \"format\": \"RdpHostSettings\", \"version\": 1, \"kind\": \"automatic\", \"values\": [] }", StateFileError.NothingUsable)]
    [InlineData("{ \"format\": \"RdpHostSettings\", \"version\": 1, \"kind\": \"automatic\", \"values\": [ { \"key\": \"SYSTEM\\\\X\", \"name\": \"Y\", \"type\": \"REG_DWORD\", \"value\": 1 } ] }", StateFileError.NothingUsable)]
    public void Unusable_files_say_why(string json, StateFileError expected) =>
        Assert.Equal(expected, Assert.Throws<StateFileException>(() => StateFile.Import("file", json, TestPc.Catalog)).Error);

    [Fact]
    public void Values_of_the_wrong_type_are_ignored()
    {
        var json = $$"""
            { "format": "RdpHostSettings", "version": 1, "kind": "automatic", "values": [
              { "key": "{{TestPc.WinStations.Replace(@"\", @"\\")}}", "name": "DWMFRAMEINTERVAL", "type": "REG_SZ", "value": "15" },
              { "key": "{{TestPc.RdpTcp.Replace(@"\", @"\\")}}", "name": "InteractiveDelay", "type": "REG_DWORD", "value": "cinquanta" },
              { "key": "{{TestPc.TermDD.Replace(@"\", @"\\")}}", "name": "FlowControlDisable", "type": "REG_DWORD", "value": 1, "localPolicy": { "type": "REG_DWORD", "value": 1 } },
              { "key": "{{TestPc.TermDD.Replace(@"\", @"\\")}}", "name": "FlowControlDisplayBandwidth", "absent": true } ] }
            """;

        var result = StateFile.Import("file", json, TestPc.Catalog);

        Assert.Equal(["DWMFRAMEINTERVAL", "InteractiveDelay", "FlowControlDisable"], result.Ignored.Select(value => value.Id.Name));
        Assert.All(result.Ignored, value => Assert.Equal(IgnoredReason.InvalidData, value.Reason));
        Assert.Equal(ValueState.Absent, Assert.Single(result.Backup!.Entries).State);
    }

    [Fact]
    public async Task An_exported_backup_can_be_restored_after_importing_it()
    {
        var source = new TestPc("betterrdp-gaming");
        var content = StateFile.Import("file", BackupStore.Export(source.Session.Backups.Initial!), TestPc.Catalog);

        var target = new TestPc();
        target.Session.SelectBackup(target.Session.Backups.AddImported(content.Backup!));
        await target.Session.ApplyAsync();

        Assert.Equal("betterrdp-gaming", target.Workspace.DetectPreset()?.Id);
        Assert.Equal(2, target.Session.Backups.List().Count(backup => backup.Kind != BackupKind.Automatic));
    }

    [Fact]
    public void Personal_presets_can_be_saved_renamed_exported_and_deleted()
    {
        var pc = new TestPc("valori-misti");
        var preset = pc.Session.Presets.Save("  Ufficio ", pc.Workspace.CapturePreset());
        Assert.Equal("Ufficio", Assert.Single(pc.Session.Presets.List()).Name);

        var renamed = pc.Session.Presets.Rename(preset, "Casa");
        var read = Assert.Single(pc.Session.Presets.List());
        Assert.Equal(("Casa", renamed.Id), (read.Name, read.Id));
        Assert.Equal(pc.Workspace.CapturePreset(), read.Values);

        var imported = StateFile.Import("file", PresetStore.Export(renamed), TestPc.Catalog).Preset!;
        Assert.Equal("Casa", imported.Name);
        Assert.Equal(read.Values, imported.Values);

        pc.Session.Presets.Delete(renamed);
        Assert.Empty(pc.Session.Presets.List());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("default")]
    [InlineData("BetterRDP GAMING")]
    [InlineData("custom")]
    [InlineData("ufficio")]
    public void Preset_names_must_be_unique(string name)
    {
        var pc = new TestPc();
        var preset = pc.Session.Presets.Save("Ufficio", pc.Workspace.CapturePreset());

        Assert.False(pc.Session.Presets.IsNameAvailable(name));
        Assert.Throws<InvalidOperationException>(() => pc.Session.Presets.Save(name, pc.Workspace.CapturePreset()));
        Assert.True(pc.Session.Presets.IsNameAvailable("UFFICIO", except: preset));
    }

    [Fact]
    public void Settings_survive_a_restart_of_the_app()
    {
        var pc = new TestPc();
        pc.Session.SaveSettings(pc.Session.Settings with { Language = "en", Theme = AppTheme.Dark });
        Assert.Equal(pc.Session.Settings, new AppSettingsStore(pc.Data).Load());

        pc.Data.Write("settings.json", "{ rovinato");
        Assert.Equal(new AppSettings(), new AppSettingsStore(pc.Data).Load());
    }

    [Fact]
    public void Files_are_stored_in_the_chosen_folder()
    {
        var folder = Directory.CreateTempSubdirectory("RdpHostSettings.Tests").FullName;
        try
        {
            var pc = new TestPc(data: new FileDataStore(folder));
            pc.Session.Backups.AddAutomatic(pc.Workspace.Current);
            var preset = pc.Session.Presets.Save("Prova", pc.Workspace.CapturePreset());
            pc.Session.Presets.Delete(preset);

            Assert.Equal(2, new BackupStore(new FileDataStore(folder), pc.Time).List().Count);
            Assert.True(File.Exists(Path.Combine(folder, "backup", "initial.json")));
            Assert.Empty(Directory.EnumerateFiles(folder, "*.tmp", SearchOption.AllDirectories));
            Assert.Empty(new PresetStore(new FileDataStore(folder), TestPc.Catalog).List());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Presets_with_strange_values_are_cleaned_when_read()
    {
        var pc = new TestPc();
        var values = new Dictionary<ValueId, PresetValue>
        {
            [new ValueId(TestPc.RdpTcp, "PortNumber")] = new(true, TestPc.D(1)),
            [new ValueId(TestPc.WinStations, "DWMFRAMEINTERVAL")] = new(true, TestPc.D(15)),
        };
        pc.Session.Presets.Save("Strano", values);

        Assert.Equal(["DWMFRAMEINTERVAL"], Assert.Single(pc.Session.Presets.List()).Values.Keys.Select(id => id.Name));
    }
}
