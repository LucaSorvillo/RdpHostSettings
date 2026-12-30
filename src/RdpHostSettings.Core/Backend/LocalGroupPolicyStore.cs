using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Core.Backend;

/// <summary>
/// I Criteri di gruppo locali del computer. Si leggono da Registry.pol; si scrivono con IGroupPolicyObject, così gpedit
/// mostra lo stesso stato dell'app.
/// </summary>
/// <param name="registry">Il registro in cui i criteri diventano attivi.</param>
public sealed partial class LocalGroupPolicyStore(IRegistryStore registry) : ILocalPolicyStore
{
    // Da GPEdit.h e UserEnv.h.
    private const uint OpenLoadRegistry = 1;
    private const uint OpenReadOnly = 2;
    private const uint MachineSection = 2;
    private const uint RefreshForce = 1;

    /// <summary>REGISTRY_EXTENSION_GUID: il componente di Windows che applica Registry.pol.</summary>
    private static readonly Guid RegistryExtension = new("35378EAC-683F-11D2-A89A-00C04FBBCFA2");

    /// <summary>I "Modelli amministrativi" di gpedit: è lo strumento che gpedit registra in gpt.ini quando salva.</summary>
    private static readonly Guid AdministrativeTemplates = new("D02B1F72-3407-48AE-BA88-E8213C6761F1");

    private static readonly TimeSpan RefreshTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Quanto si aspettano ancora i valori dopo l'avviso di Windows, che può riguardare un aggiornamento precedente.</summary>
    private static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    public IReadOnlyDictionary<ValueId, PolicyEntry> Read()
    {
        var file = Path.Combine(Environment.SystemDirectory, "GroupPolicy", "Machine", "Registry.pol");
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var content = new MemoryStream();
            stream.CopyTo(content);
            return RegistryPolFile.Read(content.ToArray());
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            // Nessun criterio locale è mai stato configurato.
            return new Dictionary<ValueId, PolicyEntry>();
        }
    }

    public void Apply(IReadOnlyDictionary<ValueId, PolicyEntry?> changes)
    {
        RunInSingleThreadedApartment(() => Edit(OpenLoadRegistry, (policy, section) =>
        {
            var isEmpty = PolicySection.Write(section, changes);

            // add è falso solo quando se ne va l'ultimo criterio, non ogni volta che se ne toglie uno.
            policy.Save(machine: true, add: !isEmpty, RegistryExtension, AdministrativeTemplates);
        }));
        Refresh(changes);
    }

    /// <summary>Legge i criteri con la stessa interfaccia usata per scriverli, in sola lettura: serve a provarla nei test.</summary>
    internal static void InspectReadOnly(Action<RegistryKey> action) =>
        RunInSingleThreadedApartment(() => Edit(OpenLoadRegistry | OpenReadOnly, (_, section) => action(section)));

    private static void Edit(uint flags, Action<IGroupPolicyObject, RegistryKey> action)
    {
        var policy = (IGroupPolicyObject)new GroupPolicyObject();
        try
        {
            policy.OpenLocalMachineGPO(flags);
            policy.GetRegistryKey(MachineSection, out var handle);
            using var section = RegistryKey.FromHandle(new SafeRegistryHandle(handle, ownsHandle: true));
            action(policy, section);
        }
        finally
        {
            Marshal.FinalReleaseComObject(policy);
        }
    }

    private static void RunInSingleThreadedApartment(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>
    /// Fa applicare i criteri e aspetta la fine. Durante l'aggiornamento Windows toglie e riscrive tutti i valori, quindi
    /// il registro si guarda solo dopo il suo avviso. Se il tempo scade si va avanti: l'esito si vede rileggendo i valori.
    /// </summary>
    private void Refresh(IReadOnlyDictionary<ValueId, PolicyEntry?> changes)
    {
        using var applied = new AutoResetEvent(false);
        if (!RegisterGPNotification(applied.SafeWaitHandle, machine: true))
        {
            throw new Win32Exception();
        }

        try
        {
            if (!RefreshPolicyEx(machine: true, RefreshForce))
            {
                throw new Win32Exception();
            }

            if (!applied.WaitOne(RefreshTimeout))
            {
                return;
            }

            for (var elapsed = Stopwatch.StartNew(); !AreActive(changes) && elapsed.Elapsed < SettleTimeout;)
            {
                applied.WaitOne(PollInterval);
            }
        }
        finally
        {
            UnregisterGPNotification(applied.SafeWaitHandle);
        }
    }

    /// <summary>Le voci tolte non si guardano: se nel registro resta un valore, se ne occupa chi applica le modifiche.</summary>
    private bool AreActive(IReadOnlyDictionary<ValueId, PolicyEntry?> changes) =>
        changes.All(change => change.Value is null || Equals(registry.Read(change.Key), change.Value.Data));

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RefreshPolicyEx([MarshalAs(UnmanagedType.Bool)] bool machine, uint options);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterGPNotification(SafeWaitHandle notification, [MarshalAs(UnmanagedType.Bool)] bool machine);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterGPNotification(SafeWaitHandle notification);
}
