using System.Text;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Tests;

public class RegistryPolFileTests
{
    [Fact]
    public void Values_and_delete_markers_are_read()
    {
        var file = File(
            Entry(TestPc.TerminalServices, "ImageQuality", 4, BitConverter.GetBytes(60u)),
            Entry(TestPc.TerminalServices, "**del.MaxCompressionLevel", 1, Encoding.Unicode.GetBytes(" \0")),
            Entry(@"Software\Test", "Testo", 1, Encoding.Unicode.GetBytes("a;b]c\0")),
            Entry(@"Software\Test", "Espandibile", 2, Encoding.Unicode.GetBytes("%TEMP%\0")),
            Entry(@"Software\Test", "Righe", 7, Encoding.Unicode.GetBytes("uno\0due\0\0")),
            Entry(@"Software\Test", "", 0, []));

        var entries = RegistryPolFile.Read(file);

        Assert.Equal(5, entries.Count);
        Assert.Equal(TestPc.D(60), entries[TestPc.Ts("ImageQuality")].Data);
        Assert.True(entries[TestPc.Ts("MaxCompressionLevel")].IsDelete);
        Assert.Equal(RegistryData.Text("a;b]c"), entries[new ValueId(@"Software\Test", "Testo")].Data);
        Assert.Equal(RegistryData.Text("%TEMP%", expandable: true), entries[new ValueId(@"Software\Test", "Espandibile")].Data);
        Assert.Equal(RegistryData.MultiText(["uno", "due"]), entries[new ValueId(@"Software\Test", "Righe")].Data);
    }

    [Fact]
    public void Empty_files_have_no_entries()
    {
        Assert.Empty(RegistryPolFile.Read([]));
        Assert.Empty(RegistryPolFile.Read(File()));
    }

    [Fact]
    public void Damaged_files_are_rejected()
    {
        var file = File(Entry(TestPc.TerminalServices, "ImageQuality", 4, BitConverter.GetBytes(60u)));

        Assert.Throws<InvalidDataException>(() => RegistryPolFile.Read(file[..^6]));
        Assert.Throws<InvalidDataException>(() => RegistryPolFile.Read(Encoding.ASCII.GetBytes("non è un file .pol")));
    }

    private static byte[] File(params byte[][] entries) =>
        [.. Encoding.ASCII.GetBytes("PReg"), .. BitConverter.GetBytes(1), .. entries.SelectMany(entry => entry)];

    private static byte[] Entry(string key, string name, int type, byte[] data) =>
    [
        .. Encoding.Unicode.GetBytes("[" + key + "\0;" + name + "\0;"), .. BitConverter.GetBytes(type),
        .. Encoding.Unicode.GetBytes(";"), .. BitConverter.GetBytes(data.Length),
        .. Encoding.Unicode.GetBytes(";"), .. data, .. Encoding.Unicode.GetBytes("]"),
    ];
}
