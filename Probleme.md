
# Probleme während des Spiels

## Map

- Einheiten laufen am Rand der Map hinaus.

- Bei der Landschaft sehen in der Wüste viele Teile der Hintergrundgrafik gleich aus. Unterschiedliche Varianten einer Kachel wären gut,
damit die Landschaft abwechslungsreicher aussieht.

- Die Grasbüschel bei der Wüstenlandschaft werden über den Einheiten gezeichnet

- Die Verteilung der Ölquellen bei den automatisch erstellten Karten ist ungünstig. Es sollten 2 pro Lager sein. Es können auch bei manchen Lagern
eine oder drei sein, die leicht zu bekommen sind.

## Soundeffekte

- Die Soundeffekte für die Schotenkanone und den Blitzgenerator sind nicht gut. Sie sollten ähnlicher zum Original sein.

- Der Soundeffekt für das aufstellen eines Gebäudes ist nicht gut.

- Die Soundeffekte beim Schuß der Jägerflugzeuge bzw. Pterodons sind extrem nervig. Das sollte verbessert werden.

## Gebäude

- Beim Blizzgenerator fehlt die Aufladeanimation mit den Funken vor dem eigentlichen Blitz.

- Die Kampfstärke oder Treffergenauigkeit des Blitzgenerators scheint etwas zu hoch zu sein, er vernichtet viele Einheiten sofort.

- Wenn ich beim Upgrade ein Gebäuse auswählen will, dann muss man exakt einen kleinen Teil mit der Maus treffen, um das Upgrade für dieses Gebäude auszuwählen.
Der gültige Auswahlbereich sollte etwas größer sein.

- Bei den Energiebarrieren der Series9/Mechanoids soll sich der obere Teil nicht drehen. Er steht fest.

## Einheiten

- Die Flugzeuge bleiben beim Angriff stehen und verhalten sich wie Bodeneinheiten. Sie fliegen nicht, sie warten i der Luft.
Sie sollen sich in der Luft realistischer bewegen.

- Bomber wirft die Bomben nicht ab sondern greift wie eine Bodeneinheit an. Sie sollen im Flug bombem abwerfen.

- Jäger greifen auch wie Bodeneinheiten an. Sie sollen wie Jagdflugzeuge im Flug angreifen.

- Der Tanker dreht sich nicht zur Ölquelle sondern springt um 180 Grad. Das beim Energiekonverter ähnlich ist.

- Der Schnitter sollte größere Schritte machen, nicht nur solche kleinen Tippelschritte. Im Moment sieht die Bewegung unnatürlich aus.
Das betrifft auch den Kauterisator.

- Bei der Reparatureinheit der Series9/Mechanoids fehlt der Reparaturarm. Die Animation des Reparaturarms fehlt während der Reparatur.

- Reparatureinheit soll automatisch beschädigte Einheiten in der Nähe reparieren, wie im Originalspiel.

- Nur einige wenige Bodeneinheiten können Lufteinheiten angreifen, nicht alle. Schnitter kann z.B. keine Lufteinheiten angreifen. Das ist in CCE falsch implementiert.

- Wenn ich die Reparatureinheit ausgewählt habe und dann mit der Maus zu reparierende Einheiten suche, dann soll der Lebensbalken angezeigt werden, wenn ich mit der Maus
über einer eigenen Einheit bin, damit ich sehen kann, ob die Einheit repariert werden muss.

- Die Startpunkte der Geschosse scheinen falsch zu sein. Sie kommen nicht von den Einheiten sondern starten irgendwo daneben.

## Probleme mit der Minimap

- Die Minimap hängt im Original vom Upgrade des Vorpostens ab. Sie wird besser umso mehr upgrades der Vorposten hat.
Das ist bei CCE anders implementiert.

- Radar, also Anzeige der Einheiten auf der Minimap, fehlt in der Minimap ganz. Die Radarfunktion soll wie beim Original Abhängig vom upgrade der Feuerleitzentrale sein.

## Probleme mit dem KI Bot Argon

- AI Bot Argon baut gar keinen Druck auf den Gegner aus. Er wartet viel zu lange mit Angriffen. Er ist viel zu leicht zu besiegen.

- Er zieht sich viel zu schnell zurück anstatt anzugreifen.

## Annahmen zur Umsetzung

- Kartenrand = die zwei Kacheln, die die Kamera im Mehrspieler- und Botspiel ausblendet.
- Öl = zwei Quellen je Startplatz in zehn Kacheln Entfernung auf den 30 generierten Karten. Zusätzliche Quellen bleiben umkämpft.
- Wüste = fließende Sand- und Bodenvarianten sowie variierte Felsen und Pflanzen. Kleine Pflanzen liegen unter den Einheiten.
- Klang = eigene Synthese. Schotenkanone mit tiefem Plasmaimpuls, Blitzgenerator mit Knistern und Donner, Jäger mit kurzem leisem Feuerstoß, Bau mit Einrastgeräusch.
- Blitzgenerator = Funken bis zum Entladungsbild, rund 30 % weniger Schaden gegen Einheiten, Genauigkeit von 255 auf 204.
- Upgrade = komplette Gebäudefläche inklusive Dach. Direkte Treffer am Gebäudefuß haben Vorrang. Energiebarriere = Insektenfalle (120).
- Flugzeuge = wiederholte Überflüge bei Angriffsbefehl. Jäger feuern nach vorn, Bomber werfen kurz vor dem Ziel ab. Ohne Auftrag bleibt die Landung erhalten.
- „Kauterisator“ = achtbeiniger Blitzläufer (70). Der Name kommt in CCE nicht vor. Beim Schnitter (71) und Blitzläufer ändert sich nur der Gang.
- Reparatur = Reparaturdrohne (23) und Reparaturprototypen. Im Leerlauf suchen sie die nächste beschädigte, stehende eigene Einheit im Umkreis von vier Kacheln. Fahrbefehle haben Vorrang.
- Flugabwehr = vorhandene Waffenfreigaben gelten schon beim Befehl. Gelandete Flugzeuge zählen als Bodenziele.
- Minikarte = Hauptquartier ab Stufe 1, pro Stufe ein weiterer Bildpunkt je Kachel. Radar der Waffensteuerung ab Stufe 1 für eigene und verbündete Einheiten, ab 2 für sichtbare Gegner, ab 3 auch für ungetarnte gegnerische Einheiten im Nebel.
- Argon = ausgewogen ab fünf Einheiten, 20 % Vorteil am Ziel und 15 % gegenüber der bekannten Armee. Rückzug unter 85 % gegnerischer Stärke oder bei schlechten Verlusten. Frühester Angriff auf Minimal nach 15, auf Niedrig nach 10 Minuten.
- Nach zehn Sekunden kann Argon mit drei Vierteln des Trupps aufbrechen. Geparkte Tanker ohne Auftrag machen mobilen Hauptquartieren und Förderanlagen Platz.
