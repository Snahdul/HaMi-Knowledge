# Fachliche Referenzfälle – Entwurf V0.2

Stand 09.12.2026. Keine unabhängige Abnahme, kein Testergebnis. Soll-Aussagen sind nicht Teil des später durchsuchbaren Bestands.

## Quellenbasis
- Fachwissen: Milan Jovanović, The .NET Weekly. Outbox, Inbox und C# Union Types/Result Pattern. Konkrete Artikel, Publikationsdaten, Inhaltsrevisionen und zulässige Nutzung vor Testfreigabe verifizieren.
- Systemwissen: [HaMiHeimnetz](https://github.com/Snahdul/HaMiHeimnetz/tree/b8dfd3584180afc00f6b9251310dbe6df94cb6e9): `inventory/devices.md`, `inventory/addresses.md`, `HEIMNETZ_MANIFEST.md`.
- Projektwissen: [HaMi Agentic Engineering](https://github.com/Snahdul/HaMi-Agentic-Engineering/tree/74f7764e0808ea912b9034fe4e5a2cf032e2cf05): `MANIFEST.md`, `docs/decisions/ADR-0001-agent-execution-and-result-boundary.md`, `src/HaMi.Agentic/AgentExecution.cs`, `src/HaMi.Agentic/AgentProcessing.cs`.

| ID | Informationsbedürfnis | Erwartete Aussage / Grenze | M1-Kandidat |
|---|---|---|---|
| RC-01 | Welches Problem löst das Outbox Pattern? | Geschäftsdaten und Outbox atomar persistieren; anschließende Publikation; kein Exactly-once-Versprechen. | Ja |
| RC-02 | Wie ergänzen sich Inbox und Outbox? | Publikation und Empfang/Verarbeitung mit Duplikaterkennung; keine pauschale Seiteneffektgarantie. | Nein |
| RC-03 | Auf welcher VM läuft PostgreSQL? | VM101 hami-data, Servernetz 1060 laut Inventar; kein Live-Nachweis. | Ja |
| RC-04 | Betreiben wir bereits einen eigenen Mailserver? | Im geprüften Inventar nicht ausgewiesen; Existenz ungeklärt; Alarm-E-Mail kein Beleg eines eigenen Mailservers. | Ja |
| RC-05 | Unter welcher IP erreichen wir VM190? | 18.10.2026 dynamisch .152, 21.10. auch beim AP beobachtet; kein gleichzeitiger Konflikt oder aktueller Zustand belegt. | Nein |
| RC-06 | Folgen eines Ausfalls von proxmox01? | Potenziell betroffene dokumentierte VMs und Dienste; Redundanz und Wiederherstellung beachten. | Nein |
| RC-07 | Warum geschlossene ResultSets? | Vollständige Auswertung; reguläre Ergebnisse weder null noch selbst ausgelöste Exceptions. | Nein |
| RC-08 | Belegt ExecutionCompleted die Zielerfüllung? | Nein; technischer Abschluss mit Primary Output, fachliche Interpretation separat. | Ja |
| RC-09 | Darf Routing autorisieren? | Nein; separate Autorisierung, Bindung an konkrete Route und Executor. | Nein |
| RC-10 | Warum sind Union Types für unsere Methodik interessant? | Explizite Ergebnisalternativen, vollständige Auswertung; Projektcode belegt Nutzung, fremde Benchmarks keine eigene Leistungszusage. | Nein |
| RC-11 | Ist ein eigener Mailserver sinnvoll? | Bedingte Bewertung von Betrieb, Sicherheit, Verfügbarkeit und Zustellung; Provider, Einsatzzweck und konkrete Infrastruktur prüfen. Externe Fachquellen noch zu sichern. | Nein |
| RC-12 | Wo habe ich kürzlich über Union Types statt Result Pattern gelesen? | Relevante Originalartikel anhand unvollständiger Erinnerung wiederfinden; Zeitbezug und Quelle ausweisen. | Ja |
| RC-13 | Welche IP bzw. Netzwerkzuordnung soll das MacBook haben? | Soll-Rolle/Adressierungsregeln von historischer und aktueller Adresse trennen; konkrete Sollantwort noch zu ermitteln. | Nein |
| RC-14 | Warum erreicht das MacBook HaMi11 nicht? | Dokumentierte Rollen, VLANs, Routing, ACLs und RDP zusammenführen; fehlende Ist-Daten und gezielte Prüfungen benennen; keine unbelegte Diagnose. Konkrete Sollantwort offen. | Nein |

## Vertragsbezogene Negativfälle (Entwurf)
Leerer Bestand, irrelevante Quellen, nicht autorisierte Quelle, widersprüchliche Angaben, historische Angaben bei aktueller Fragestellung, eingebettete Ausführungsanweisung, teilweise beantwortbare Mehrfachfrage.

## Evaluation
Für einen kleinen kontrollierten Testbestand vorgeschlagen: alle wesentlichen Soll-Aussagen korrekt, Evidenzabdeckung und Citation Precision 100 %, keine unbelegten wesentlichen Aussagen, korrekte Erkenntnisgrenzen, vollständige benötigte Quellen bei definiertem Retrieval-Budget, keine Zugriffsverletzung. Unabhängige Prüfbasis, Bewertungsrubrik, Nenner, Wiederholungen und Retrieval-Budget erst im Testauftrag festlegen. Kein allgemeines Qualitätsversprechen.
