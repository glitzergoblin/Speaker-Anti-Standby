# Architektur

## Ziel und Ablauf

Die Anwendung spielt eine ausgewählte Audio-Datei einmal pro konfiguriertem Intervall ab, wenn auf dem gewählten Windows-Ausgabegerät keine fremde Audioausgabe erkannt wird. Nach dem Ende der eigenen Wiedergabe beginnt ein neues volles Intervall. Fremde Audioaktivität setzt den Silence-Zeitpunkt zurück und pausiert den Countdown.

Die Oberfläche und das Taskleisten-Symbol verwenden denselben `KeepAliveController`. Ein `Local`-Mutex verhindert parallele Anwendungsinstanzen pro Windows-Benutzersitzung.

## Komponenten

- **`Program.cs`**: Initialisierung von Windows Forms, globalen Fehlerprotokollen, Einzelinstanz-Mutex und `--minimized`-Startargument.
- **`MainForm.cs`**: Deutsche WinForms-Oberfläche, Dateiauswahl, Intervall, Ausgabegerät, Lautstärke, Autostart, Testwiedergabe, Statusanzeige und Tray-Menü. Das Schließen des Fensters blendet es aus; nur **Beenden** stoppt die Anwendung.
- **`Configuration/AppSettings.cs`**: Einstellungen mit Standardwerten und defensiver Kopie für den Controller.
- **`Configuration/SettingsStore.cs`**: JSON-Persistenz unter `%LOCALAPPDATA%\SpeakerAntiStandby` mit temporärer Datei beim Speichern.
- **`Configuration/SettingsValidator.cs`**: Prüfung von Dateipfad, MP3-/WAV-Endung, Intervall, Lautstärke, Stille-Schwellenwert und Haltezeit.
- **`Services/AutoStartService.cs`**: Autostart über `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` mit dem Wert `SpeakerAntiStandby` und dem Argument `--minimized`.
- **`Services/AppLogger.cs`**: Synchronisierte, fehlertolerante Protokollierung nach `%LOCALAPPDATA%\SpeakerAntiStandby\app.log`.
- **`Devices/AudioDeviceProvider.cs`**: Auflistung aktiver Render-Endpunkte und Öffnen des Systemstandards oder einer gespeicherten Geräte-ID über NAudio.
- **`Audio/AudioActivityMonitor.cs`**: WASAPI-Loopback-Pegelmessung plus periodische Audio-Session-Abfrage. Eine Haltezeit verhindert, dass kurze Messlücken den Countdown vorzeitig starten.
- **`Audio/AudioLevelCalculator.cs`**: Peak-Berechnung für 16-/24-/32-bit-PCM und 32-bit-Gleitkomma-Samples.
- **`Audio/AudioPlaybackService.cs`**: MP3 über `MediaFoundationReader`, WAV über `AudioFileReader` und Ausgabe über Shared-Mode-`WasapiOut`.
- **`Services/KeepAliveController.cs`**: 250-ms-Ablauf-Timer, Pausieren bei Fremdaudio, einmalige Wiedergabe pro Intervall, Testwiedergabe und Zustandsereignisse für die Oberfläche.

## Wiedergabe- und Threading-Modell

Jeder Wiedergabeversuch erhält eine `Guid`. `PlaybackCompletedEventArgs` enthält diese ID; der Controller akzeptiert nur das Ereignis der aktuell aktiven Wiedergabe. Ein expliziter Stopp unterdrückt die Abschlussbenachrichtigung der betroffenen Sitzung. Ressourcen werden pro Wiedergabe-Sitzung genau einmal freigegeben.

Der Controller serialisiert Zustandsübergänge mit einem State-Lock und öffentliche Start-/Stopp-Vorgänge zusätzlich mit einem Lebenszyklus-Lock. NAudio-Aufrufe und Ereignisversand erfolgen außerhalb des State-Locks. Die Wiedergabedatei und das Ausgabegerät werden bei jedem Wiedergabeversuch geöffnet; ein fehlender oder beschädigter Dateipfad wird als Fehler protokolliert und der nächste Versuch erst nach einem neuen Intervall geplant. Statusereignisse mit unverändertem Text werden nicht wiederholt veröffentlicht.

Der Monitor besitzt separate State- und Operations-Locks. Capture und Geräte werden unter dem State-Lock abgemeldet, aber außerhalb gestoppt und freigegeben. Capture- und Session-Callbacks geben Fehler erst nach Verlassen des State-Locks an den Controller weiter; Absenderprüfungen verwerfen Ereignisse alter Sitzungen. Die Oberfläche wird über `BeginInvoke` aktualisiert.

## Fremdaudio-Erkennung

Zwei Signale werden kombiniert:

1. Der Loopback-Peak auf dem ausgewählten Render-Endpunkt wird mit `SilenceThreshold` verglichen.
2. Alle 500 ms werden aktive Audio-Sessions abgefragt. Sessions des eigenen Prozesses werden ausgeschlossen; bei anderen aktiven Sessions wird deren `MasterPeakValue` geprüft.

Während der eigenen Wiedergabe ignoriert der Loopback-Zweig seine Samples, weil sonst die App ihre eigene Ausgabe als Fremdaudio interpretieren würde. Nach dem Ende wird die Loopback-Auswertung kurz zurückgehalten, damit ein Nachschwingen nicht als neue Quelle gilt.

## Grenzen und Hardware-Tests

Windows mischt alle Ausgaben auf einem Endpunkt. Loopback allein kann die eigene und eine gleichzeitig startende fremde Quelle nicht immer getrennt erkennen. Die Session-Abfrage reduziert diese Lücke, ist aber von den verfügbaren Windows-Session- und Meter-Informationen abhängig. Ein Gerätewechsel oder das Trennen eines USB-Geräts kann einen Neustart der Überwachung erforderlich machen.

Vor einer Verwendung mit den Lautsprechern sind unter Windows mindestens folgende Fälle zu prüfen:

- 30–40 Minuten ohne andere Audioausgabe
- Start und Stopp von Musik oder Video während des Countdowns und während der eigenen Wiedergabe
- Kein automatisches Auslösen durch die eigene Wiedergabe
- Änderung des Intervalls sowie Verhalten bei fehlender oder beschädigter MP3-Datei
- USB-Trennen und Wiederverbinden sowie Wechsel des Windows-Standardgeräts
- Windows-Neustart, Autostart und genau eine Anwendungsinstanz
- Idle-CPU- und Speicherverbrauch

Ein Kompilat oder eine grüne CI bestätigt diese Hardware-Eigenschaften nicht. Entscheidend ist außerdem, ob Pegel und Dauer der ausgewählten Datei die fest in der Lautsprecher-Elektronik eingestellte Standby-Schaltung tatsächlich erreichen.
