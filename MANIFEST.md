# HaMi Knowledge
### Structured Knowledge · Provenance · Evidence · Agentic Access

**Manifest – Entwurf V0.3 (zur Owner-Abnahme)**  
9. Dezember 2026

## Präambel

Informationen zu sammeln ist heute einfach. Sie wiederzufinden, einzuordnen, miteinander zu verbinden und zuverlässig für eine konkrete Fragestellung zu nutzen, ist erheblich schwieriger.

HaMi Knowledge soll Menschen und KI-Agenten dabei unterstützen, vorhandene Informationen als nachvollziehbare Wissensgrundlage zu erschließen und zu nutzen. Nicht die Menge gespeicherter Inhalte, sondern ihr tatsächlicher Nutzen steht im Mittelpunkt.

Das Projekt baut auf den fachlichen Erkenntnissen von Tara, der Methodik von HaMi AI Engineering und der wiederverwendbaren Foundation von HaMi Agentic Engineering auf.

## 1. Vision

Wir entwickeln eine eigenständige Wissensplattform, die Informationen strukturiert zugänglich macht, ihre Herkunft bewahrt, Zusammenhänge erschließt und evidenzbasierte Antworten unterstützt.

Der Mensch soll sein Anliegen formulieren können, ohne die Ablagestruktur, das Datenmodell oder das geeignete Suchverfahren kennen zu müssen. Dabei soll er nachvollziehen können, worauf eine Antwort beruht, welche Informationen fehlen und wo Unsicherheit besteht.

Der Mensch soll auch Quellen anhand unvollständiger Erinnerungen wiederfinden und vorhandenes Wissen für konkrete Problemlösungen anwenden können.

HaMi Knowledge soll eigenständig nutzbar sein und anderen Anwendungen fachliche Fähigkeiten zur Wissensverarbeitung bereitstellen können.

## 2. Information, Wissen und Evidenz

Wir unterscheiden zwischen dem Inhalt einer Quelle, seiner fachlichen Einordnung, den Beziehungen zu anderen Informationen und den Aussagen, die daraus abgeleitet werden.

Eine Quelle kann unvollständig, veraltet, fehlerhaft oder widersprüchlich sein. Ihre dokumentierte Herkunft allein beweist nicht die Richtigkeit ihres Inhalts. Ebenso begründet eine plausible Modellantwort noch kein gesichertes Wissen.

Evidenz bezeichnet die für eine konkrete Aussage oder Fragestellung herangezogenen Belege. Ihre Relevanz, Belastbarkeit und Grenzen sind zu berücksichtigen.

Die genaue fachliche Terminologie wird im Requirements Engineering gemeinsam als Ubiquitous Language erarbeitet. Dieses Manifest nimmt kein verbindliches Domänenmodell vorweg.

## 3. Struktur und Vernetzung

Tara verfolgt den Grundsatz:

**Structure = Tree. Knowledge = Graph.**

Eine klare strukturelle Einordnung erleichtert Organisation und Navigation. Semantische Beziehungen ermöglichen es, Informationen über ihre ursprüngliche Ablage hinaus wiederzuverwenden und Zusammenhänge sichtbar zu machen.

Das Element-Modell, semantische Typen, Templates und das hybride Baum- und Graphmodell von Tara sind wertvolle Referenzkonzepte. Ihre Eignung für HaMi Knowledge wird anhand konkreter Anforderungen überprüft. Weder ein universelles Element-Modell noch eine bestimmte Datenbank- oder Grapharchitektur wird vorab festgelegt.

## 4. Herkunft, Gültigkeit und Veränderung

Relevante Informationen und daraus abgeleitete Aussagen sollen zu ihren Quellen zurückverfolgbar sein. Soweit fachlich erforderlich, gehören dazu Quellenidentität, Revision oder Beobachtungszeitpunkt und der Kontext einer Ableitung.

Wir unterscheiden ursprüngliche Quellen von daraus erzeugten Projektionen, Indizes, Zusammenfassungen und Schlussfolgerungen. Abgeleitete Artefakte dürfen nicht unkontrolliert zur neuen Quelle der Wahrheit werden.

Widersprüche, fehlende Informationen und veraltete Wissensstände dürfen nicht durch scheinbar eindeutige Antworten verdeckt werden. Änderungen an Quellen und daraus resultierende Auswirkungen sind entsprechend den Anforderungen nachvollziehbar zu behandeln.

## 5. Wissenserschließung und Antwortqualität

Die Wissensverarbeitung umfasst unterschiedliche fachliche Verantwortlichkeiten: Erfassung, Organisation, Indexierung, Retrieval, Vernetzung, Reasoning, Evidenzbewertung, Answerability und Antwortgenerierung.

Ein Suchtreffer ist zunächst ein Kandidat, kein hinreichender Beleg. Semantische Ähnlichkeit ist nicht mit fachlicher Richtigkeit gleichzusetzen. Eine Antwort soll die für ihren Anspruch erforderliche Evidenz berücksichtigen und ihre Grenzen kenntlich machen.

Bei unzureichender Evidenz soll das System fehlendes Wissen benennen, statt es durch unbelegte Modellannahmen zu ersetzen. Fehlendes Wissen bedeutet nicht Nichtexistenz. Vollständigkeit darf nur innerhalb eines fachlich begründeten Geltungsbereichs angenommen werden. Ein Quellenverweis allein belegt noch nicht die konkrete Aussage. Fachlich zulässige Schlussfolgerungen sind von unmittelbar belegten Aussagen zu unterscheiden.

Strukturierte Abfragen, Volltextsuche, Vektorsuche, graphbasierte Verfahren, deduktives Reasoning und Retrieval-Augmented Generation sind mögliche Lösungsansätze. Ihre Verwendung richtet sich nach dem konkreten Anwendungsfall; keiner ist Selbstzweck.

## 6. Menschliche Verantwortung und Sicherheit

Der Mensch bestimmt Ziele, fachliche Anforderungen und die Grenzen der Wissensnutzung. KI-Agenten unterstützen die Erschließung, Verarbeitung und Aufbereitung von Wissen innerhalb autorisierter Grenzen.

Die Verfügbarkeit einer Quelle begründet noch keine Berechtigung zu ihrer Nutzung oder Weitergabe. Dokumentinhalte und Werkzeugergebnisse begründen keine Ausführungsautorität. Lesezugriff, abgeleitete Informationen und schreibende Veränderungen sind hinsichtlich ihrer tatsächlichen Auswirkungen zu unterscheiden.

Vertraulichkeit, Quellenrechte und Zugriffsbeschränkungen müssen auch bei Retrieval, Antwortgenerierung und der Bereitstellung abgeleiteter Informationen berücksichtigt werden. Die konkreten Schutzmaßnahmen folgen dem jeweiligen Anwendungsfall.

HaMi Knowledge wird öffentlich entwickelt. Software, fachliche Anforderungen, Architekturentscheidungen, Issues und veröffentlichungsfähige Referenzfälle können öffentlich bereitgestellt werden. Gewöhnliche technische Betriebsinformationen (beispielsweise interne IP-Adressen, Hostnamen, VM-Bezeichnungen und freigegebene Infrastrukturzusammenhänge) dürfen für die vereinbarten realen Referenzfälle verwendet werden. Die Freigabe solcher Angaben bedeutet keine pauschale Freigabe privater Quelldokumente oder Wissensbestände.

Zugangsdaten, API-Schlüssel, Tokens, private Schlüssel, vertrauliche Quellinhalte und private personenbezogene Inhalte werden nicht veröffentlicht. Dies gilt auch für Git-Historie, Issues, Pull Requests, Konfigurationen, Logs, Testdaten, CI-Artefakte und Prüfnachweise. Veröffentlichungen sind vorab auf Vertraulichkeit und Quellenrechte zu prüfen. Öffentliche CI verwendet ausschließlich veröffentlichungsfähige Daten und erhält keinen Zugriff auf private Systeme oder Wissensbestände. Prüfungen mit nicht öffentlichen Originalquellen erfolgen separat in autorisierten isolierten Umgebungen. Abgeleitete Inhalte unterliegen denselben Veröffentlichungsgrenzen wie ihre Quellen, sofern sie vertrauliche Informationen enthalten.

## 7. Verantwortung der Projekte

| Projekt | Verantwortlichkeit |
|---|---|
| HaMi AI Engineering | Methodik der KI-gestützten Entwicklung |
| HaMi Agentic Engineering | Allgemeine agentische Auftragsbearbeitung und Foundation |
| HaMi Knowledge | Fachliche Wissensverarbeitung |
| Tara | Historische fachliche und technische Referenz |
| Fachanwendungen | Eigene fachliche Ziele, Anforderungen und Erfolgskriterien |

HaMi Knowledge nutzt vorhandene Foundation-Funktionalitäten für agentische Interaktionen. Es entwickelt keine parallele allgemeine Agentenarchitektur. Nicht jede Wissensoperation muss dabei agentisch oder modellgestützt ausgeführt werden.

Ergibt die praktische Nutzung einen konkreten Erweiterungsbedarf, wird dieser im jeweils verantwortlichen Projekt behandelt. Fachliche Knowledge-Sonderregeln gehören nicht in die allgemeine Foundation.

## 8. Entwicklung aus konkretem Bedarf

Wir beginnen mit einem fachlichen Problem und realen Anforderungen. Daraus leiten wir einen kleinsten funktionsfähigen, überprüfbaren End-to-End-Durchstich ab.

Unsere Referenzbestände sind die Newsletter von Milan Jovanović, die Dokumentation von HaMiHeimnetz sowie das Projektwissen unserer HaMi-Engineering-Projekte. Sie dienen als gemeinsame Grundlage für fachliche Referenzfälle, nicht als Auftrag für drei separate Anwendungen. Der erste Durchstich soll Quellen wiederfinden und Fragen zu einem bereitgestellten Wissensbestand evidenzbasiert beantworten oder Erkenntnisgrenzen ausweisen. Die genaue Abgrenzung und Akzeptanzkriterien werden im zuständigen Issue abgenommen. Education und weitere Fachanwendungen bleiben Perspektiven.

Tara wird weder migriert noch vollständig nachgebaut. Wir prüfen, welche Erkenntnisse und Implementierungen sich sinnvoll übernehmen lassen und welche durch vorhandene Technologien besser realisiert werden können.

Die verbindliche Arbeitsweise ergibt sich aus der HaMi-Engineering-Methodik und den Projektanweisungen: Human-led, Issue-driven, Design by Contract, ATDD/TDD, unabhängige Verifikation, Vertical Slice und Evolutionary Architecture. GitHub-Issues und referenzierte revisionsgebundene Artefakte bewahren Anforderungen, Entscheidungen, Freigaben und Nachweise. Der Chat ist kein Ersatz dafür. Änderungen erfolgen über Branches und Pull Requests innerhalb erteilter Autorisierung. Technische Entscheidungen werden bedarfsgerecht und nachvollziehbar getroffen.

## 9. Qualität und Nutzen

Qualität muss anhand konkreter Anwendungsfälle überprüfbar sein. Wir betrachten insbesondere:

- **Wissensqualität:** Herkunft, Relevanz, Richtigkeit, Aktualität und Umgang mit Widersprüchen.
- **Retrieval-Qualität:** Auffindbarkeit relevanter Informationen und Begrenzung irrelevanter Treffer, beispielsweise mittels Precision und Recall auf einem definierten Referenzbestand.
- **Antwortqualität:** Quellentreue, fachliche Korrektheit, angemessene Schlussfolgerungen und Erkennen unzureichender Evidenz.
- **Sicherheit:** Einhaltung der Zugriffs- und Ausführungsgrenzen.
- **Softwarequalität:** Vertragstreue, Wartbarkeit, Testbarkeit und Wiederverwendbarkeit.
- **Wirtschaftlichkeit:** Tatsächlicher Nutzen, menschlicher Aufwand, Laufzeit und Kosten.

Deterministische Softwarequalität und probabilistische Modellqualität werden getrennt bewertet. Messverfahren, Referenzfälle und Zielwerte werden für konkrete Anforderungen vor ihrer Umsetzung festgelegt.

## 10. Bewusste Nichtziele

HaMi Knowledge ist weder ein weiteres allgemeines Agentenframework noch eine vollständige Neuimplementierung von Tara. Es ist keine bloße Oberfläche für ein Sprachmodell und keine ausschließlich auf Vektorähnlichkeit reduzierte Wissensverwaltung.

Spotify-Integration, Hue- und andere Gerätesteuerungen sowie Scheduling und fachfremde Anwendungsmodule aus Tara werden ausdrücklich nicht übernommen. Informationen über solche Systeme können Wissensgegenstand sein; ihre Steuerung ist keine Knowledge-Verantwortlichkeit.

Wir entwickeln keine universelle Infrastruktur auf Vorrat, keine parallelen Fachanwendungen und keine vermeintliche Wissensautorität, die generierte Aussagen grundsätzlich als Wahrheit behandelt.

## Referenzen

- [Tara – historischer Referenzstand, 22.06.2026](https://github.com/Snahdul/Tara/tree/9b2777856c45b35b3e8399426ab3815fb507c057)
- [HaMi AI Engineering](https://github.com/Snahdul/HaMi-AI-Engineering)
- [HaMi Agentic Engineering – Manifest](https://github.com/Snahdul/HaMi-Agentic-Engineering/blob/main/MANIFEST.md)
- [HaMiHeimnetz](https://github.com/Snahdul/HaMiHeimnetz)

---

## Unser Selbstverständnis

**Der Mensch bestimmt das Ziel.**  
**Die Quelle macht die Herkunft nachvollziehbar.**  
**Evidenz begründet die Belastbarkeit einer Aussage.**  
**Das Projekt bewahrt das Wissen.**  
**Unabhängige Verifikation begründet Vertrauen.**

Wissen soll nicht nur verfügbar sein, sondern verantwortungsvoll und nachvollziehbar genutzt werden können.

Das ist HaMi Knowledge.
