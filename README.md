# Speaker Anti Standby

Speaker Anti Standby ist eine deutsche Windows-App für aktive Lautsprecher, die nach einer Pause ohne Audiosignal in den Standby schalten. Sie spielt eine ausgewählte MP3- oder WAV-Datei einmal ab, wenn auf dem gewählten Ausgabegerät keine andere Audioausgabe erkannt wird. Danach beginnt das nächste Intervall.

Die Anwendung läuft als Windows-Forms-App mit NAudio und kann über ein Symbol im Infobereich weiterlaufen, wenn das Fenster geschlossen wird.

## Funktionen

- Auswahl einer MP3- oder WAV-Datei
- Intervall von 1 bis 1440 Minuten
- Wiedergabe nur nach erkannter Stille; fremde Audioausgabe pausiert das Intervall
- Auswahl des Wiedergabegeräts oder automatische Verwendung des Systemstandards
- Lautstärkeregelung und sofortige Testwiedergabe
- Start, Pause und Beenden über das Fenster oder das Taskleisten-Symbol
- Optionaler Autostart bei der Windows-Anmeldung
- Einstellungen und Protokoll im lokalen Benutzerprofil
- Einzelinstanz-Sperre, damit nicht versehentlich mehrere Überwachungen laufen

## Voraussetzungen

- Windows 10 oder Windows 11
- .NET 8 Desktop Runtime für eine framework-abhängige Veröffentlichung
- .NET 8 SDK mit Windows-Desktop-Unterstützung zum Kompilieren
- Eine MP3- oder WAV-Datei, deren Lautstärke das eigene Lautsprechersystem zuverlässig wach hält

## Bauen und starten

Im Repository-Stamm unter Windows ausführen:

```powershell
dotnet restore SpeakerAntiStandby.sln
dotnet build SpeakerAntiStandby.sln -c Release
dotnet run --project src/SpeakerAntiStandby/SpeakerAntiStandby.csproj
```

Für eine eigenständige Windows-Anwendung kann beispielsweise folgender Publish-Befehl verwendet werden:

```powershell
dotnet publish src/SpeakerAntiStandby/SpeakerAntiStandby.csproj -c Release -r win-x64 --self-contained true -o out/app
```

Danach `out/app/SpeakerAntiStandby.exe` starten. Für den Autostart sollte die veröffentlichte EXE-Datei verwendet werden, nicht ein temporärer `dotnet run`-Prozess.

## Bedienung

1. Die Pink-Noise-Datei in Audacity oder einem anderen Programm mit kurzen Fade-in- und Fade-out-Bereichen exportieren und als MP3 oder WAV speichern.
2. In der App die Datei über **…** auswählen.
3. Das Intervall in Minuten einstellen. Es muss kürzer als die Standby-Zeit der Lautsprecher sein. Bei einem geschätzten Abschalten nach 15–20 Minuten sind beispielsweise 5–10 Minuten ein sinnvoller Ausgangspunkt.
4. Das Ausgabegerät auswählen. Bei USB-Lautsprechern muss das Teufel-Gerät beziehungsweise der verwendete USB-Audio-Adapter ausgewählt werden; **Systemstandard (automatisch)** folgt dem Standardgerät von Windows.
5. Die zuvor getestete Lautstärke einstellen und **Testwiedergabe** wählen.
6. Mit **Start** die Überwachung aktivieren. Das Fenster kann danach über das Schließen-Symbol in den Infobereich minimiert werden. Über **Beenden** im Symbolmenü wird die App wirklich beendet.

Der Ablauf ist bewusst einmalig pro Intervall: Nach einer stillen Periode wird die Datei genau einmal abgespielt. Erst nach dem Ende dieser Wiedergabe beginnt das nächste Intervall. Wenn eine andere Audioquelle erkannt wird, wird das Intervall pausiert und nach deren Ende neu gestartet.

**Bei Windows-Anmeldung automatisch starten** legt einen Eintrag im Run-Schlüssel des aktuellen Windows-Benutzers an. **Minimiert starten** steuert separat, ob das Fenster nach dem Start ausgeblendet wird. Änderungen über **Einstellungen speichern** übernehmen.

## Einstellungen und Protokoll

Die Dateien liegen unter:

```text
%LOCALAPPDATA%\SpeakerAntiStandby\settings.json
%LOCALAPPDATA%\SpeakerAntiStandby\app.log
```

Bei einem Fehler stehen Details im Protokoll. Die App benötigt keine Netzwerkverbindung und überträgt keine Audiodaten.

## Tests

Die plattformunabhängigen Tests für Pegelberechnung und Einstellungsvalidierung laufen ohne externes Test-Framework:

```powershell
dotnet run --project tests/SpeakerAntiStandby.CoreTests/SpeakerAntiStandby.CoreTests.csproj -c Release
```

Ein Build auf einem Nicht-Windows-System ist mit aktiviertem `EnableWindowsTargeting` möglich, ersetzt aber keinen Laufzeittest unter Windows.

## Wichtige Grenzen

- Die tatsächliche Standby-Verhinderung hängt von Lautsprecher, Audio-Datei, Lautstärke und Windows-Audiomischung ab. Sie muss mit der eigenen Teufel-Anlage getestet werden.
- WASAPI-Loopback liefert das gemischte Ausgabesignal. Die App kombiniert die Pegelmessung daher mit einer Abfrage der Audio-Sessions und blendet ihre eigene Prozess-ID aus. Während der eigenen Wiedergabe kann eine gleichzeitig startende fremde Quelle nicht in jeder Windows-Konfiguration zuverlässig unterschieden werden.
- Wenn das ausgewählte USB-Gerät getrennt wird oder nicht mehr verfügbar ist, kann die Überwachung mit einer Fehlermeldung stoppen. Nach dem Wiederanschließen Gerät auswählen und die Überwachung neu starten.
- Die Teufel Concept C bietet nach der vorliegenden Herstellerantwort keine Einstellmöglichkeit für die automatische Abschaltung. Die App umgeht diese Elektronik nicht, sondern liefert lediglich periodisch ein Audiosignal.

## Projektstruktur

```text
src/SpeakerAntiStandby/       Windows-Forms-Anwendung
tests/SpeakerAntiStandby.CoreTests/  Plattformunabhängige Tests
ARCHITECTURE.md               Technische Übersicht
```
