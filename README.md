# iRacing Overlay

Anzeigen für iRacing unter Windows: Delta, Gang, Sprit, Rangliste, Streckenkarte, Radar und mehr. Eine einzelne Datei, es muss nichts installiert werden.

![Übersicht: Delta, Gang & Tempo, Standings, Relative, Streckenkarte, Radar, Wetter und Infoleiste](docs/bilder/uebersicht.png)

*Alle Bilder zeigen erfundene Demo-Daten. Wo die Anzeigen auf dem Bildschirm stehen, bestimmst du selbst.*

**[⬇ Herunterladen](https://github.com/skydanni/iRacing-Overlay/releases)** · **[Ausführliche Anleitung im Wiki](https://github.com/skydanni/iRacing-Overlay/wiki)**

> **Hinweis:** Version 1.8 ist eine Vorabversion. Die eigene Anordnung je Auto, der Rundenzähler für die Reifen und das neue Aussehen von Vorfall und Renn-Wecker sind im Spiel noch nicht getestet.

## Was es kann

- **16 Anzeigen**, jede einzeln ein- und ausschaltbar, verschiebbar und in Größe und Deckkraft einstellbar
- **Eigene Anordnung für jedes Auto**, wird beim Autowechsel von selbst geladen
- **Profile** für Training, Quali und Rennen, auf Wunsch mit automatischem Wechsel
- **Boxenmenü über den Ziffernblock**: Sprit, Reifen, Fast Repair und Scheibe, ohne in iRacing zu blättern
- **Renn-Wecker**, der dich an die Registrierung fürs nächste Rennen erinnert
- **Start zusammen mit iRacing**, wenn du möchtest

Die Anzeigen nehmen iRacing nie den Fokus, und Mausklicks gehen durch sie hindurch. Schätzungen sind als solche gekennzeichnet oder in der Anleitung genannt.

## Loslegen

1. Auf der [Download-Seite](https://github.com/skydanni/iRacing-Overlay/releases) bei der neuesten Version unter „Assets“ auf `iRacingOverlay.exe` klicken.
2. Die Datei in einen festen Ordner legen und doppelklicken.
3. Falls Windows warnt: „Weitere Informationen“ und dann „Trotzdem ausführen“. Die Warnung kommt, weil das Programm keine gekaufte Signatur hat.
4. iRacing im Modus „Randloses Fenster“ (Borderless) laufen lassen, nicht im Vollbild.

Die Anzeigen erscheinen, sobald du im Auto sitzt. Benötigt wird Windows 10 oder 11 mit 64 Bit.

## Die Anzeigen

| Anzeige | Zeigt |
|---|---|
| Delta | Vorsprung oder Rückstand auf deine Vergleichsrunde |
| Gang & Tempo | Gang mit Schaltpunkt, Tempo, TC- und ABS-Stufe |
| Sprit | Tankinhalt, Verbrauch und ob es bis ins Ziel reicht |
| Standings | Rangliste mit Lizenz, iRating, Reifen, Abständen und Zeiten |
| Relative | 3 Autos vor und 3 hinter dir, dazu Gummi und Nässe |
| Streckenkarte | Alle Autos und wo du nach einem Boxenstopp herauskommst |
| Radar | Autos direkt neben, vor und hinter dir |
| Flagge | Die Flagge, die gerade für dich gilt |
| Vorfall | Warnung vor langsamen oder abgeflogenen Autos voraus |
| Lap Times | Laufende, beste und hochgerechnete Rundenzeit |
| Input | Gas, Bremse, Gang und Lenkung |
| Wetter | Streckenzustand und Regenrisiko |
| Infoleiste | Uhrzeit, Restzeit, Session, SoF und Incidents |
| Setup | Geladenes Setup, nur in Box und Garage |
| Keypad-Leiste | Rückmeldung nach jedem Tastendruck im Boxenmenü |
| Renn-Wecker | Erinnerung zur eingestellten Uhrzeit |

Was jede Farbe und Zahl bedeutet, steht im Wiki unter [Overlays](https://github.com/skydanni/iRacing-Overlay/wiki/Overlays).

## Alles in einem Fenster einstellen

![Einstellungen, Seite Overlays](docs/bilder/seite-overlays.png)

## Selbst bauen

Nur nötig, wenn du am Code arbeiten willst. Benötigt wird das [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build -c Release
dotnet test -c Release
```

Danach startet `Demo starten.cmd` das Programm mit Demo-Daten, ganz ohne iRacing.

Die einzelne `.exe` zum Weitergeben entsteht im Ordner `weitergabe`:

```powershell
dotnet publish src\App\App.csproj -p:PublishProfile=Weitergabe
```

| Ordner | Inhalt |
|---|---|
| `src/Core` | Berechnungen, ohne Oberfläche |
| `src/Sdk` | Verbindung zu iRacing und Demo-Daten |
| `src/App` | Fenster und Anzeigen |
| `tests` | Automatische Tests |

---

Dieses Programm ist privat entwickelt und gehört nicht zu iRacing.
