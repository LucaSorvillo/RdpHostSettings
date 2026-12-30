# RDP Host Settings

App per Windows 11 che configura il PC a cui ti colleghi con Desktop remoto. Riunisce in una finestra sola le impostazioni sparse tra Criteri di gruppo e registro, mostra che cosa cambia prima di scriverlo e sa tornare indietro.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshot/preset-anteprima-scuro.png">
  <img alt="La pagina Preset con le differenze tra il PC e BetterRDP gaming" src="docs/screenshot/preset-anteprima-chiaro.png">
</picture>

> **Versione 0.9.0, in prova.** La lettura è stata controllata su un PC vero. La scrittura è pronta e provata in simulazione, ma non ancora sulle impostazioni reali di Windows.

## Che cosa fa

- **Preset**: Default di Windows, BetterRDP standard, BetterRDP gaming e le combinazioni che salvi tu.
- **Criteri di gruppo**: tutti i criteri del computer di Remote Desktop Session Host, con i nomi e i testi del tuo Windows e gli stessi tre stati di gpedit.
- **Registro**: i valori utili che non hanno un criterio, come il limite dei fotogrammi al secondo.
- **Backup**: lo stato iniziale del PC, uno prima di ogni modifica, esportazione e importazione.
- **Generale**: Desktop remoto, autenticazione a livello di rete e stato del servizio.

Nulla viene scritto finché non premi Applica e il PC non si riavvia mai da solo. L'app non usa la rete e non raccoglie dati.

## Prima di applicare una modifica

- Tieni un secondo modo per entrare nel PC, per esempio lo schermo collegato: un'impostazione sbagliata può impedirti di ricollegarti.
- Chiudi gpedit e riaprilo dopo. Tiene una copia dei criteri e, se salvi da lì, può sovrascrivere le modifiche dell'app.
- Le modifiche valgono dopo un riavvio.

Per ricevere connessioni di Desktop remoto serve Windows 11 Pro, Enterprise o Education.

## Installazione

I due pacchetti contengono già .NET. Per ora si creano con `build.ps1`, come spiegato sotto.

| File | Dove tiene backup e preferenze |
|---|---|
| `RdpHostSettings-setup-x64.exe`, installer | `%ProgramData%\RdpHostSettings`, modificabile solo dagli amministratori |
| `RdpHostSettings-portable-x64.exe`, un solo file | `RdpHostSettings-data`, accanto all'exe |

Se puoi scegliere, usa l'installer. Il portable copia i suoi file nella cartella temporanea dell'utente, dove altri programmi possono modificarli, e poi gira da amministratore.

I pacchetti non hanno firma digitale, quindi Windows avvisa che l'autore è sconosciuto. La disinstallazione non cambia le impostazioni di Desktop remoto e chiede se conservare i backup.

## Compilare

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup
powershell -ExecutionPolicy Bypass -File build.ps1
```

I pacchetti finiscono in `dist\`.

## Provarla senza toccare il PC

```powershell
dotnet run --project src/RdpHostSettings -- --simulate
```

`--simulate` lavora su un PC finto e non scrive nulla. Altri scenari: `--simulate=betterrdp-standard-solo-registro`, `--simulate=betterrdp-gaming`, `--simulate=valori-misti`, oppure il percorso di un file JSON.

## Nel repository

- `src/RdpHostSettings.Core`: catalogo, criteri, backup, scrittura. `src/RdpHostSettings`: interfaccia WinUI 3.
- `docs/verifiche.md`: da dove vengono nomi e valori, e che cosa fanno davvero su Windows 11.

## Crediti

I valori dei due preset BetterRDP vengono da [BetterRDP](https://github.com/Upinel/BetterRDP) di Upinel, licenza Apache 2.0. Le licenze delle librerie sono in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Progetto indipendente, non collegato a Microsoft o a BetterRDP.
