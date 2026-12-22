# Speaker Anti Standby

Eine ressourcenschonende Windows-App, die eine ausgewählte Audio-Datei in einstellbaren Abständen abspielt, wenn auf dem gewählten Ausgabegerät keine andere Audioausgabe läuft. Dadurch kann verhindert werden, dass aktive Lautsprecher nach einer Pause ohne Audiosignal in den Standby schalten.

## Geplante Funktionen

- Auswahl einer MP3- oder WAV-Datei
- Einstellbares Intervall in Minuten
- Wiedergabe nur bei erkannter Stille auf dem ausgewählten Ausgabegerät
- Hintergrundbetrieb über ein Symbol in der Windows-Taskleiste
- Optional automatischer Start bei der Windows-Anmeldung
- Pause, sofortige Testwiedergabe und kontrolliertes Beenden

## Technologie

Die Anwendung soll als C#-/.NET-8-Windows-Forms-App mit NAudio umgesetzt werden. Die Audio-Erkennung und Wiedergabe werden getrennt voneinander implementiert und mit echter Hardware getestet.

## Status

Das Repository wird derzeit initialisiert. Die ersten Anwendungsdateien folgen auf einem Feature-Branch.

## Entwicklung

Voraussetzung für die spätere Entwicklung und den Build ist das .NET 8 SDK mit Windows-Desktop-Unterstützung. Die Anwendung richtet sich an Windows 10 und Windows 11.
