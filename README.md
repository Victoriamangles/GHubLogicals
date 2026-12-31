# GHubLogicals
An Ghubs Software thats better work

Ein kleines, werbefreies Windows-Programm als Ersatz für Logitech G HUB.
*A small, ad-free open-source replacement for Logitech G HUB on Windows (German UI).*

## Funktionen

- **Headset G935:** Equalizer mit Vorlagen, Mithörton, Mikrofon, Beleuchtung (auch komplett aus), G-Tasten, Akkuanzeige
- **Logitech-Mäuse mit HID++ 2.0** (z. B. G502 X Plus): Tastenbelegung mit Makros und G-Shift, DPI-Stufen, Abfragerate, Licht
- **Jede andere Maus:** Mittel-, Seiten- und Kipptasten frei belegen
- **Lenkrad G29:** Lenkwinkel, Rückstellkraft, Drehzahl-Lämpchen
- **Profile**, die automatisch zum Programm im Vordergrund wechseln
- Einstellungen sichern und laden, Akzentfarbe, automatische Updates

## Installieren

1. `GHubLogicals.exe` aus dem neuesten [Release](../../releases/latest) laden
2. Starten und die Installation bestätigen (Administratorrechte nötig)

Windows 10/11, 64 Bit. .NET muss nicht installiert sein. Die Datei ist nicht signiert,
daher kann Windows SmartScreen warnen („Weitere Informationen“ → „Trotzdem ausführen“).

## Getestet

Mit G935 und G502 X Plus. Das G29 und andere Mausmodelle sind noch nicht an echter
Hardware erprobt. Rückmeldungen und Fehlerberichte sind willkommen.

## Selbst bauen

Mit dem .NET 10 SDK: `powershell -ExecutionPolicy Bypass -File release.ps1`

## Neue Version veröffentlichen

1. `<Version>` in `GHubLogicals.csproj` erhöhen
2. `release.ps1` ausführen
3. Release mit dem Tag `vX.Y.Z` anlegen und `release\GHubLogicals.exe` anhängen

Installierte Programme prüfen regelmäßig das neueste Release und aktualisieren sich
(Prüfsumme wird kontrolliert). Die Adresse steht in `Updater.cs` (`Repo`).

## Hinweis

Unabhängiges Projekt, nicht von Logitech unterstützt oder geprüft. Logitech, G HUB und
die Produktnamen sind Marken ihrer Inhaber. Benutzung auf eigene Gefahr.

Lizenz: MIT
