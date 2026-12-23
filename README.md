BEATSYNC ETS2 - PROBLEMI E CORREZIONI DI TUTTE LE VERSIONI

Nota: le modifiche dalla 1.1 in poi non sono state compilate né provate
durante lo sviluppo. "Corretto" vuol dire corretto nel codice, da verificare in gioco.

ALPHA 0.1 (C++) e 0.2 (C#)
I sorgenti non sono stati caricati in questa chat. Dal confronto che hai incollato:
- 0.1: niente interfaccia, niente configurazione tasti, bassi e beat solo di base.
- 0.2: rilevamento beat parziale, impostazioni non salvate, AUX e supplementari non separati.

ALPHA 1.0
Problemi:
- Non si compilava (errore CS0266 alla riga 385: uint al posto di int).
- Invio tasti con struttura di dimensione sbagliata: i tasti molto probabilmente non arrivavano.
- Impostazioni salvate in parte sovrascritte al riavvio.

ALPHA 1.1
Corretto: i tre problemi della 1.0.
Aggiunto: modalità bassi/beat, scelta dispositivo audio, STOP e tasto Pausa.
Problemi rimasti: seguiva soprattutto i bassi; le note lunghe non tenevano la luce accesa.

ALPHA 1.2
Aggiunto: "Segui la canzone" (luce accesa sulle note lunghe, lampi sui colpi).
Problema: non seguiva tutta la canzone, troppo lenta.

ALPHA 1.3
Migliorato: controllo del suono ogni 10 ms, meno ritardo, bassi separati dal resto.

ALPHA 1.4 (versione intermedia)
Riapertura automatica dell'audio e quattro frecce legate ai fari.
Problema: le frecce non seguivano il beat.

ALPHA 1.5
Aggiunto: Z e C sul beat, quattro frecce ogni 8 colpi, F sui bassi, J sui bassi forti.
Problema: poteva restare la vecchia modalità salvata dalla 1.1.

ALPHA 1.6
Corretto: parte sempre in "Segui la canzone"; pausa tra una freccia e l'altra.
Aggiunto: messaggi di controllo sotto la barra audio.

ALPHA 1.7
Problema: l'abbagliante si bloccava; sequenza delle luci con J sbagliata.
Corretto: mai più abbagliante fisso (K); F rilasciato dopo circa 2 secondi;
J 1 volta = luci basse sempre accese, ancora 1 volta = luci normali.

ALPHA 1.8
Problema: le quattro frecce restavano accese e coprivano Z e C.
Corretto: le frecce si spengono da sole.

ALPHA 1.9 (ultima)
Problema: il tasto X dava fastidio con la radio di HaulMP.
Corretto: quattro frecce sul tasto "=".

ANCORA DA FARE O DA VERIFICARE
- Compilare e provare la 1.9 in gioco.
- Ascoltare solo Spotify (per ora ascolta tutto il dispositivo audio scelto).
- Profili TruckersMP e Convoy.
- Grafica nuova.
- Controllare se il server permette le macro per le luci.

PRIMA DI AVVIARE
Parti con luci e frecce spente. Premi Pausa nel gioco per fermare tutto.
Tasti: Z, C, =, F, J.
