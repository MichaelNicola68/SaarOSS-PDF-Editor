# SaarOSS PDF Editor

Eine eingescannte Seite ergänzen, eine private Adresse schwärzen und vor dem Versand prüfen, was sich geändert hat. Mit dem **Doppelblick** ziehst du die Trennlinie direkt über das Dokument. Links siehst du das Original, rechts die Bearbeitung.

**[Downloads und Prüfsummen](https://github.com/MichaelNicola68/SaarOSS-PDF-Editor/releases) · [Praxisbeispiel](Artikel.md) · [English](#english) · [saaross.de](https://saaross.de/)**

![Doppelblick im Windows-Editor. Die Trennlinie zeigt links das Original und rechts die Schwärzung im Beispieldokument.](SaarOSS-PDF-Doppelblick.png)

## Welche Datei brauche ich?

| System | Download | Start nach dem Entpacken |
| --- | --- | --- |
| Windows x64 | [1.0.0 · Setup](https://github.com/MichaelNicola68/SaarOSS-PDF-Editor/releases/download/2026.12.30/SaarOSS-PDF-Editor-1.0.0-Setup-x64.zip) | MSI für das aktuelle Benutzerkonto öffnen |
| Windows x64 | [1.0.0 · Portabel](https://github.com/MichaelNicola68/SaarOSS-PDF-Editor/releases/download/2026.12.30/SaarOSS-PDF-Editor-1.0.0-Portable-x64.zip) | `SaarOSS.PDF.exe` starten |
| Linux Mint 21.x / 22.x, Ubuntu-Basis, x64 | [1.1.0 · DEB](https://github.com/MichaelNicola68/SaarOSS-PDF-Editor/releases/download/2026.12.30/SaarOSS-PDF-Editor-1.1.0-Linux-Mint-x64.zip) | DEB per Doppelklick installieren |

Die Pakete sind unsigniert. Vergleiche den SHA-256-Wert des ZIP mit [SHA256SUMS.txt](SHA256SUMS.txt). Unter Windows geht das mit `Get-FileHash .\SaarOSS-PDF-Editor-*.zip -Algorithm SHA256`, unter Mint mit `sha256sum SaarOSS-PDF-Editor-*.zip`. **START.txt** und **Anleitung.html** liegen jedem Paket bei.

## In zwei Minuten ausprobieren

1. Wähle **Beispiel ausprobieren**. Das Dokument enthält eine fiktive E-Mail-Adresse.
2. Ziehe mit **Schwärzen** einen Rahmen mit etwas Rand um die gesamte Adresse.
3. Bewege den Regler unter **Doppelblick**. Schalte danach auf **Bearbeitung zeigen**, um nur die Ausgabe zu sehen.
4. Wähle **PDF exportieren**, setze bei Bedarf ein Passwort und öffne die fertige Datei erneut zur Kontrolle.

Bei einer Schwärzung baut der Editor alle Seiten der Ausgabe als Bilder neu auf. Dabei gehen die durchsuchbare Textebene und interaktive Elemente verloren. Prüfe bei Formularen, Links und signierten Dokumenten die Ausgabe besonders sorgfältig. Bewahre das Original auf. **Projektdateien enthalten auch die ursprünglichen Inhalte.** Gib nur die geprüfte PDF weiter.

## Werkzeuge und Geräte

- Text einfügen, einzelne Stellen ersetzen, zeichnen, einen Bereich markieren oder ein Bild platzieren.
- PDFs zusammenfügen, Seiten drehen, verschieben, kopieren, ergänzen und entfernen.
- Lokale Texterkennung für die aktuelle Seite mit Windows-OCR, sofern verfügbar, oder Tesseract unter Mint.
- PDF mit AES-256 und Passwort exportieren. Projekte lassen sich später auf der jeweiligen Plattform weiterbearbeiten.
- Alle Seiten, einen Bereich oder die aktuelle Seite drucken. Unter Windows über WIA einzeln scannen. Unter Mint mit SANE vom Flachbett oder aus dem automatischen Einzug scannen.

<details>
<summary>Linux Mint · Startbild und automatischer Einzug</summary>

![Startfenster des Editors für Linux Mint](SaarOSS-PDF-Start.png)

**Scanner suchen → Papierquelle → Einzug (ADF) → Stapel scannen**. Der Treiber bestimmt, ob Duplex verfügbar ist. Vorder- und Rückseiten zählen einzeln. Standardmäßig liegt das Limit bei 50 Seiten, höchstens 200 je Durchgang. Bei Stopp oder Papierstau bleiben vollständig empfangene Seiten im geöffneten Scanfenster. Prüfe die letzte Seite, bevor du fortsetzt.

![Einzug im Scanfenster mit simuliertem SANE-Gerät](SaarOSS-PDF-Einzug.png)

Die Mint-Abbildungen stammen aus dem Oberflächentest mit einem simulierten Scanner.

</details>

## Quellcode und Tests

| Plattform | Erstellen | Selbsttest |
| --- | --- | --- |
| [Windows](Windows/) | Im Ordner Windows mit .NET 10 SDK `Build.cmd` ausführen. [Hinweise zu WiX und OCR](Windows/Dev.txt) | `SaarOSS.PDF.exe --test NeuerTestordner` |
| [Linux Mint](LinuxMint/) | Im Ordner LinuxMint mit .NET 10 SDK, Python 3, dpkg und den [Systempaketen](LinuxMint/package.py) einmalig `sh build.sh` ausführen | `saaross-pdf --test` |

22 Windows-Prüfungen und 35 Prüfungen der Mint-Programmbibliothek bestanden. Die Mint-Tests liefen mit Windows-Laufzeit und simulierten Geräten. Native Mint-Installation, physischer Druck, echte Scanner und eine separate Testinstallation des MSI sind noch offen. Einzelheiten stehen im Prüfbericht des jeweiligen Pakets.

## English

SaarOSS PDF Editor is a local, open-source PDF editor for Windows and Linux Mint. Choose **EN** on the home screen and select **Try a sample**. Use the comparison slider to check changes, add text and images, rearrange pages, redact private details and export a password-protected PDF. Redaction turns all output pages into images. Project files retain the originals. Share only the verified PDF.

Choose the Windows installer, portable Windows build or Mint DEB in [Releases](https://github.com/MichaelNicola68/SaarOSS-PDF-Editor/releases). Extract the ZIP and open **Anleitung.html** for English instructions. Windows supports single-sheet WIA scanning. Mint also supports SANE feeder scanning and driver-dependent duplex. The packages are unsigned. Mint installation and physical devices have not been tested.

## Projekt

**SaarOSS.de – Michael Nicola** · Programmiert von ChatGPT (OpenAI) · [GPL-3.0-only](LICENSE)

Für eingebundene Komponenten gelten die jeweiligen Lizenzhinweise für [Windows](Windows/Lizenzen.txt) und [Linux Mint](LinuxMint/Lizenzen.txt). Bei Fehlerberichten bitte Betriebssystem, Version und Schritte zum Nachstellen nennen. Keine privaten Dokumente oder Passwörter in öffentliche Issues hochladen.
