# Architektur

## Ziele

Die Anwendung spielt eine vom Benutzer ausgewählte Audio-Datei einmal pro konfiguriertem Intervall ab, wenn auf dem ausgewählten Windows-Ausgabegerät keine andere Audioausgabe erkannt wird. Sie läuft ohne Konsolenfenster im Hintergrund und kann bei der Benutzeranmeldung starten.

## Komponenten

- **Benutzeroberfläche:** Windows Forms mit Einstellungsfenster und Taskleisten-Symbol.
- **Einstellungen:** lokale JSON-Datei im Benutzerprofil.
- **Audio-Wiedergabe:** NAudio mit MP3-/WAV-Unterstützung und Shared-Mode-WASAPI.
- **Stille-Erkennung:** WASAPI-Loopback mit Pegelmessung; die eigene Wiedergabe wird dabei gesondert behandelt.
- **Ablaufsteuerung:** Timer für Intervalle, Pausieren bei fremder Audioausgabe und kontrollierte Behandlung von Gerätewechseln.
- **Autostart:** optionaler Eintrag für die aktuelle Windows-Benutzeranmeldung.

## Wichtige Grenzen

Die Erkennung fremder Audioquellen während der eigenen Wiedergabe ist technisch anspruchsvoll, weil Windows die Signale mischt. Diese Funktion wird deshalb separat getestet. Die tatsächliche Standby-Verhinderung hängt zusätzlich von der Lautstärke, der Audio-Datei und der Elektronik der Lautsprecher ab.
