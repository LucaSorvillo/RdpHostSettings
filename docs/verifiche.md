# Verifiche

Controlli fatti in sola lettura il 30 dicembre 2026, prima di scrivere codice (Fase 0). Nomi, opzioni e "Supportato in" vengono da `TerminalServer.admx` e `TerminalServer.adml` del PC di riferimento, non da documentazione esterna.

## In breve

- I 21 valori dei preset coincidono con `BetterRDP.ps1` e con `UpinelBetterRDP.reg` (commit `136e037`).
- `SelectTransport` = 0 non è tra le opzioni di questo Windows: esistono solo 1 e 2.
- `fEnableVirtualizedGraphics` è usato da due criteri, non da uno.
- Due criteri consigliati non esistono: Allow desktop composition for remote desktop sessions e Do not allow font smoothing.
- `TermDD` non è più un servizio, ma `rdpcorets.dll` cita ancora la sua chiave di registro.
- Windows App SDK 2.7.2 e Windows Community Toolkit funzionano insieme, senza scendere di versione.

## PC di riferimento

| | |
|---|---|
| Edizione | Windows 11 Pro (`EditionID` = `Professional`), 26H2, build 26300 |
| Lingua dell'interfaccia | en-US |
| Formati regionali | it-IT |
| File ADML presenti | en-US, it-IT |
| Dominio o MDM | nessun criterio RDP gestito dall'esterno |

Conseguenze per l'app:

- `ProductName` nel registro vale ancora "Windows 10 Pro": il nome di Windows va ricavato dal numero di build, l'edizione da `EditionID`.
- La lingua va letta dall'interfaccia di Windows, non dai formati regionali: qui sono diverse.

## Strumenti

| Strumento | Stato |
|---|---|
| .NET SDK | 10.0.402 |
| Windows SDK | 10.0.26100.0, con `GPEdit.h` |
| Inno Setup | 6, installato per il singolo utente in `%LOCALAPPDATA%\Programs` |
| Modelli WinUI | non installati; il pacchetto esiste solo in versione alpha (0.0.8-alpha), ma il comando `dotnet new install` funziona |

Il modello `winui-navview` accetta `--packaging Unpackaged`. In Release attiva però il trimming e usa versioni `*` per i pacchetti: vanno corretti entrambi.

## Pacchetti NuGet

| Pacchetto | Versione | Note |
|---|---|---|
| `Microsoft.WindowsAppSDK` | 2.7.2 | ultima stabile |
| `CommunityToolkit.WinUI.Controls.SettingsControls` | 8.3.261208 | ultima stabile; richiede WinUI 1.8 o successivo |
| `CommunityToolkit.Mvvm` | 8.4.2 | ultima stabile |
| `Microsoft.Windows.SDK.BuildTools` | 10.0.28000.3231 | ultima stabile |

Prova fatta con un'app minima, unpackaged e self-contained, con `SettingsCard`, `SettingsExpander`, Mica e un binding MVVM: compila senza avvisi e funziona, sia come file singolo sia come cartella.

| Riferimento | File singolo | Cartella |
|---|---|---|
| `Microsoft.WindowsAppSDK` (completo, con AI, ML e Widgets) | 228 MB | 236 MB |
| `Microsoft.WindowsAppSDK.WinUI` (solo i componenti necessari) | 165 MB | 173 MB |

Due avvertenze per i pacchetti:

- i file sciolti nella cartella del progetto finiscono dentro l'exe, quindi log e output di compilazione vanno tenuti fuori;
- il file singolo si estrae in una cartella temporanea dell'utente, che altri programmi dell'utente possono modificare. Per un'app che gira da amministratore non è l'ideale: per questo il README consiglia l'installer.

## Criteri dei preset

Sono tutti criteri del computer, sotto `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services`. "Ambiente" è Remote Session Environment; "Legacy" è la sua sottocategoria RemoteFX for Windows Server 2008 R2.

| Valore | Nome ADMX | Categoria | Opzioni | Supportato in |
|---|---|---|---|---|
| `SelectTransport` | `TS_SELECT_TRANSPORT` | Connections | 1 = Use only TCP, 2 = Use either UDP or TCP | Windows 8, Server 2012 o successivi |
| `fEnableVirtualizedGraphics` | `TS_SERVER_LEGACY_RFX` | Ambiente | attivata = 1, disattivata = 0 | Windows 8, Server 2012 o successivi |
| `fEnableVirtualizedGraphics` | `TS_EnableVirtualGraphics` | Legacy | attivata = 1, disattivata = 0 | solo Windows 7 e Server 2008 R2 |
| `fEnableRemoteFXAdvancedRemoteApp` | `TS_SERVER_ADVANCED_REMOTEFX_REMOTEAPP` | Ambiente | attivata = 1, disattivata = 0 | Windows 8.1, Server 2012 R2 o successivi |
| `MaxCompressionLevel` | `TS_SERVER_COMPRESSOR` | Ambiente | 0 = Do not use an RDP compression algorithm, 1 = Optimized to use less memory, 2 = Balances memory and network bandwidth, 3 = Optimized to use less network bandwidth | Windows Vista SP1 o successivi |
| `VisualExperiencePolicy` | `TS_SERVER_VISEXP` | Legacy | 1 = Rich multimedia, 2 = Text | solo Windows 7 e Server 2008 R2 |
| `GraphicsProfile` | `TS_SERVER_PROFILE` | Ambiente | 1 = Optimize for server scalability, 2 = Let the system choose experience for network condition, 3 = Optimize for minimum bandwidth usage | Windows 8, Server 2012 o successivi |
| `bEnumerateHWBeforeSW` | `TS_DX_USE_FULL_HWGPU` | Ambiente | attivata = 1, disattivata = 0 | Windows 8, Server 2012 o successivi |
| `AVC444ModePreferred` | `TS_SERVER_AVC444_MODE_PREFERRED` | Ambiente | attivata = 1, disattivata = 0 | Windows 10, Server 2016 o successivi |
| `AVCHardwareEncodePreferred` | `TS_SERVER_AVC_HW_ENCODE_PREFERRED` | Ambiente | attivata = 1, disattivata = 0 | Windows 10, Server 2016 o successivi |
| `VGOptimization_CaptureFrameRate` | `TS_RemoteDesktopVirtualGraphics` | Legacy | 1 = Highest (best quality), 2 = Medium (default), 3 = Lowest | solo Windows 7 e Server 2008 R2 |
| `VGOptimization_CompressionRatio` | `TS_RemoteDesktopVirtualGraphics` | Legacy | 1 = Highest (best quality), 2 = Medium (default), 3 = Lowest | solo Windows 7 e Server 2008 R2 |
| `ImageQuality` | `TS_SERVER_IMAGE_QUALITY` | Ambiente | 1 = Lossless, 2 = High, 3 = Medium, 4 = Low | Windows 8, Server 2012 o successivi |

Valori dei preset che Windows non prevede: `SelectTransport` = 0, `MaxCompressionLevel` = 4, `VGOptimization_CaptureFrameRate` = 60, `VGOptimization_CompressionRatio` = 4. gpedit non ha una voce per mostrarli: come si comporta va controllato nella Fase 5.

Il testo di Windows su `MaxCompressionLevel` precisa che in Windows 8 si usa solo l'algoritmo bilanciato, quindi la scelta potrebbe non avere effetto.

## Criteri consigliati

Categoria: Remote Session Environment.

| Criterio | Nome ADMX | Valore | Opzioni | Supportato in |
|---|---|---|---|---|
| Use WDDM graphics display driver for Remote Desktop Connections | `TS_SERVER_WDDM_GRAPHICS_DRIVER` | `fEnableWddmDriver` | attivata = 1, disattivata = 0 | solo Windows 10 1903, 1909 e 2004 |
| Limit number of monitors | `TS_MAXMONITOR` | `MaxMonitors` | da 1 a 16 | Windows 7, Server 2008 R2 o successivi |
| Limit maximum display resolution | `TS_MAXDISPLAYRES` | `MaxXResolution`, `MaxYResolution` | da 640 a 8192, da 480 a 8192 | Windows 7, Server 2008 R2 o successivi |
| Limit maximum color depth | `TS_COLORDEPTH` | `ColorDepth` | 2 = 15 bit, 3 = 16 bit, 4 = 24 bit, 5 = 32 bit, 999 = Client Compatible | da Windows XP a Windows 7, Server 2003 e 2008 |
| Enforce Removal of Remote Desktop Wallpaper | `TS_DISABLE_REMOTE_DESKTOP_WALLPAPER` | `fNoRemoteDesktopWallpaper` | attivata = 1, disattivata = 0 | Windows XP Professional, Server 2003 o successivi |
| Allow desktop composition for remote desktop sessions | assente | | | |
| Do not allow font smoothing | assente | | | |

## Risposte ai punti da controllare

| Domanda | Risposta |
|---|---|
| Configure RemoteFX e i due Optimize visual experience esistono ancora? | Sì, tutti e tre, ma nella categoria RemoteFX for Windows Server 2008 R2 e supportati solo da Windows 7 e Server 2008 R2 |
| `fEnableVirtualizedGraphics` compare in più criteri? | Sì, in due. Cambiarne uno cambia anche l'altro: l'app deve mostrarli collegati |
| Quale opzione è `GraphicsProfile` = 2? | Let the system choose experience for network condition |
| `AVCHardwareEncodePreferred` ha un menu di opzioni? | No, solo attivata o disattivata |
| Il servizio `TermDD` esiste? | No: mancano il driver e la registrazione del servizio. La chiave contiene solo i valori `FlowControl*` |

## Altri valori di registro

Valori predefiniti, letti nei manifest dei componenti di Windows:

- `InteractiveDelay` in `RDP-Tcp`: **50**. Il 10 che si trova in `Wds\rdpwd\Tds\tcp` è il predefinito di un'altra chiave.
- `SystemResponsiveness`: **20**.
- `FlowControl*`, `DWMFRAMEINTERVAL`, `DisableBandwidthThrottling`, `DisableLargeMtu`: nessun componente li definisce, quindi "assente" è corretto.

Nomi cercati in 5.082 file `.dll`, `.exe` e `.sys` di `System32`:

| Valore | Dove compare |
|---|---|
| `FlowControlDisable`, `FlowControlDisplayBandwidth`, `FlowControlChannelBandwidth` | `rdpcorets.dll`, che cita anche la chiave `Services\TermDD` |
| `InteractiveDelay` | solo `regapi.dll` |
| `FlowControlChargePostCompression`, `VisualExperiencePolicy`, `VGOptimization_CaptureFrameRate`, `VGOptimization_CompressionRatio`, `fEnableWddmDriver` | in nessun file |
| gli altri 13 | in almeno un componente di RDP, video, audio o SMB |

Un nome assente indica che l'impostazione molto probabilmente non ha effetto su questo Windows. Un nome presente non dimostra il contrario.

## Valori attuali

Preset riconosciuto: **BetterRDP standard**, 21 valori su 21, tutti `REG_DWORD`.

| Gruppo | Valori | Stato |
|---|---|---|
| Criteri di gruppo | `AVC444ModePreferred` | nei Criteri di gruppo locali e nel registro |
| Criteri di gruppo | gli altri 11 | "Solo registro": non sono in `Registry.pol`, quindi per gpedit sono "Not Configured" |
| Altri valori di registro | tutti e 9 | presenti |

La chiave `TermDD` esisteva già prima dell'app. Tornando a Default resterà quindi una chiave vuota, senza effetti.

## Note per il lettore ADMX

Il nodo Remote Desktop Session Host contiene 85 criteri: 76 del computer, 2 di entrambe le sezioni e 7 solo dell'utente. L'app gestisce i 78 che valgono per il computer.

- Elementi da supportare: `enum`, `decimal`, `text`, `enabledList`, `disabledList`. Non ci sono `boolean`, `list`, `multiText` o `valueList` nelle opzioni.
- `TS_RemoteDesktopVirtualGraphics` scrive la chiave con una barra finale: i percorsi vanno normalizzati prima dei confronti.
- `TS_NoDisconnectMenu` e `TS_NoSecurityMenu` scrivono in `Software\Microsoft\Windows\CurrentVersion\Policies\Explorer` e non dichiarano `enabledValue`: valgono le regole predefinite (attivata = 1, disattivata = valore eliminato).
- `TS_RDSAppX_WaitForRegistration` usa la sottochiave `AllUserInstallAgent`.
- In diversi criteri "Disattivata" non vale 0: per esempio `TS_AUTO_RECONNECT` usa 1 e `TS_EASY_PRINT` usa 4. Il valore va sempre letto dall'ADMX.
- `TS_DISCONNECT_ON_LOCK_POLICY` e `TS_DISCONNECT_ON_LOCK_AAD_POLICY` citano `SUPPORTED_Windows_11_0_22H2_SERVER`, che non è definito in nessun file ADMX: il loro "Supportato in" resta senza testo.

## Difetti di WinUI 2.7.2 aggirati

Trovati nella Fase 4. Da riprovare quando si aggiorna il Windows App SDK.

- **`ItemsView`**: con un elemento scelto da codice, l'app va in errore quando il focus entra nell'elenco con Tab. Rimedio in `PresetsPage.xaml.cs`.
- **Chiusura**: se .NET libera la memoria dopo che WinUI si è smontata, il processo va in errore mentre esce. Il rimedio è uscire prima, in `App.xaml.cs`.
