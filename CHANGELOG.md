# Concilium – novità per versione

Numerazione: versionamento semantico (MAGGIORE.MINORE.CORREZIONE); finché la serie è 0.x l'app è in sviluppo.
La versione si cambia in un solo punto: `<Version>` in `Concilium.csproj`.
Compare nel titolo della finestra, nelle proprietà del file `.exe` e viene scambiata tra i partecipanti
(chi ha una versione diversa dalla tua è segnalato nell'elenco con ⚠).

## 1.0.0

- **Prima versione stabile.**
- Nomi degli sviluppatori (Danilo De Simone, Dino Apicella): nel riquadro «Informazioni su Concilium», nella pagina Informazioni dei Settaggi, nelle proprietà dell'exe (autori, azienda, copyright), in README, SECURITY e THIRD-PARTY-NOTICES, e in un'intestazione di due righe (SPDX AGPL-3.0-or-later e copyright) in ogni file sorgente.
- Build: aggiunti `.gitignore` (esclude `/obj`, `/bin`, `/dist`) e `Directory.Build.targets` (evita l'errore di lettura del repository Git con alcune versioni dell'SDK). Nessun workflow Git nel progetto.
- **Licenze dentro l'exe**: nuovo pulsante «Licenza…» (riquadro «Informazioni su Concilium» e pagina Informazioni dei Settaggi) che apre una finestra con la licenza AGPL, gli avvisi di terze parti e le licenze del runtime .NET 8.0.33 (cartella `licenses/` del progetto). Tutti i testi sono incorporati nell'exe.
- Il pulsante «Dona» del riquadro «Informazioni su Concilium» ora apre https://ko-fi.com/kimi1985.
- Aggiunto il file `LICENSE.txt` (testo completo dell'AGPL v3). Controllate le righe di copyright di NAudio e Concentus in `THIRD-PARTY-NOTICES.md`.
- `build.bat` ora in inglese; nel README (inglese e italiano) è scritto anche il comando `dotnet publish` completo per compilare senza `build.bat`.
- Testo di presentazione di Concilium rivisto: «Vedendolo crescere, ci siamo convinti del suo potenziale e abbiamo deciso di donarlo al resto del mondo.» (tradotto in tutte le lingue).

## 0.33.2

- **Barra rossa della condivisione**: ripristinata com'era nella 0.32.3 (striscia con la freccia alta 16 pixel, freccia dentro la striscia). Resta solo la correzione invisibile della 0.33.0: se Windows la sposta cambiando monitor o scala, torna al centro in alto.

## 0.33.1

- **Barra rossa della condivisione**: la striscia con la freccia (l'unica parte visibile quando la barra è nascosta) passa da 16 a 12 pixel. La freccia resta dentro la striscia e si clicca come prima. Tolta la riga di 2 pixel introdotta nella 0.33.0.

## 0.33.0

- **Meno sfarfallio nell'elenco**: il nome di una persona resta fisso finché non esce dalla stanza; il ping cambia al massimo ogni 5 secondi e solo se la differenza è visibile (10 ms); le icone di schermo, lavagna e webcam non si spengono per un attimo; lo sfondo dell'elenco non viene più cancellato a ogni ridisegno di una riga.
- **Bandiera dell'Unione europea**, a colori, vicino al numero di versione nei Settaggi e nel riquadro «Informazioni su Concilium».
- **Dimensione della home**: il minimo è ora ricordato in misure logiche e ricalcolato per ogni schermo (scala e area utile). Spostando la finestra con Win+freccia su un altro monitor non resta più troppo alto, e la posizione si ricorda anche senza «fine ridimensionamento».
- **Barra rossa della condivisione**: se Windows la sposta (cambio di monitor o di scala) torna al centro in alto, non più in alto a sinistra. (La riga di 2 pixel prevista qui è stata sostituita nella 0.33.1 da una striscia di 12 pixel con la freccia.)

## 0.32.3

- **Diari (log) disattivati**: Concilium non scrive più `log.txt`, `chiusura.txt`, `errore.txt` né il segno di sessione. Si possono riattivare con un solo interruttore (`Diag.Enabled`) se serve capire un problema. Se all'avvio c'è un errore grave, il messaggio a video resta.
- Pagina Informazioni: tolta la frase «Questo testo non è una consulenza legale» dall'esclusione di responsabilità; tolta la riga sui registri; la frase su schermo e webcam ora dice «Concilium non registra video».
- Aggiornati README e SECURITY di conseguenza.

## 0.32.2

- Gli avvisi di terze parti (licenze di NAudio, Concentus, .NET) sono ora **dentro l'exe**: pulsante «Avvisi di terze parti…» nella pagina Informazioni dei Settaggi. Il file `THIRD-PARTY-NOTICES.md` viene incorporato nel programma.
- Aggiunta la dicitura «Sviluppato con l'ausilio dell'IA» nel riquadro «Informazioni su Concilium», nella pagina Informazioni dei Settaggi e nel README.

## 0.32.1

- Corretto: un messaggio privato ricevuto non faceva comparire la scheda (restava solo il suono, e i vecchi messaggi comparivano quando scrivevi tu per primo). Ora la scheda della chat privata si apre da sola in secondo piano, con il pallino sulla scheda, anche con i pop-up spenti.
- Corretto: annotando lo schermo di un altro, dopo aver caricato un'immagine non si riusciva a spostarla, ridimensionarla o ruotarla («Muovi immagine»): lo strumento non conosceva le immagini. Ora funziona.
- La licenza (AGPL-3.0-or-later) compare nella barra in basso dei Settaggi e nel riquadro «Informazioni su Concilium» (icona «i» della chat).

## 0.32.0

- **Nuova pagina «Informazioni» nei Settaggi**, in tutte le 11 lingue: sicurezza in breve (elenco semplificato dei rischi), dichiarazione volontaria di trasparenza sull'uso dell'intelligenza artificiale nello sviluppo, esclusione di responsabilità, licenza e componenti di terzi, versione.
- Nuovi documenti, in inglese (ASD-STE100) e, sotto, in italiano: `README.md` (come funziona tutto Concilium), `SECURITY.md` (elenco schematico dei rischi con impatto e rimedi) e `THIRD-PARTY-NOTICES.md` (NAudio, Concentus/Opus, .NET).
- Licenza scelta: AGPL-3.0-or-later. Il testo completo va aggiunto come file `LICENSE` (non incluso: vedi note di rilascio).

## 0.31.0

- Nuova icona «i» (Informazioni su Concilium) come ultima a destra tra le icone in alto nella chat; dadi, sondaggio e votazione si spostano un poco a sinistra. Si apre un riquadro a tema Concilium con la descrizione del programma, il ringraziamento per le donazioni e il pulsante «Dona» (il suo indirizzo è ancora da inserire: per ora non apre nulla).

## 0.30.1

- Annotazioni di chi guarda: «Puntatore» e disegno si escludono. Con il puntatore acceso gli strumenti (penne, colori, azioni) sono spenti e il mouse non disegna; spegnendolo si torna a disegnare.

## 0.30.0

- **Annotare uno schermo condiviso da spettatore, rifatto.** Niente più strato sopra lo schermo: gli strumenti stanno in una barra in alto nella scheda di visione (come nella lavagna) e si disegna direttamente sul video. Chi condivide continua a vedere tutto come prima (strato e barra sul suo schermo).
- **Puntatore** (solo per chi guarda): al posto di «Disegna» e «Usa il PC» c'è il pulsante «Puntatore». Acceso, mostra a tutti, sullo schermo condiviso, dove stai indicando col mouse, con un cerchio colorato e il tuo nome.
- Corretto: spostando la finestra di Concilium mentre si annotava, i disegni sparivano e non si poteva più annotare (o chi condivide non vedeva i nuovi segni): ora lo strato è dentro la scheda e si muove con lei. Funziona anche con l'immagine ingrandita o spostata.
- Corretto: uscendo dall'area di annotazione e rientrando non si poteva più disegnare. Per chi guarda non può più succedere; per chi condivide lo strato ora ripristina da solo i clic e chiude i tratti rimasti a metà.
- Ctrl+Z annulla il tuo ultimo tratto anche da spettatore (con la scheda in primo piano).

## 0.29.4

- Annotazioni sullo schermo condiviso: **Ctrl+Z** annulla il tuo ultimo tratto (vale mentre si disegna, come Esc; chi condivide e chi annota da spettatore).
- **Lavagna**: se l'hai avviata tu e stai per cambiare stanza, tornare all'Ingresso o alla schermata di accesso, compare un avviso a tema Concilium che dice che la lavagna andrà persa per tutti.
- **Icona accanto all'orologio**: al primo avvio Concilium la segna come visibile (Windows 11, una volta sola: se poi la nascondi tu, resta nascosta). Su Windows 10 non ha effetto.

## 0.29.3

- Corretto: dopo un avviso (icona arancione) e il ritorno in Concilium, il logo della finestra poteva restare con i colori invertiti. Ora, quando l'avviso finisce, il logo normale viene rimesso esplicitamente sia nella barra del titolo sia nella barra delle applicazioni e anteprima, e l'icona accanto all'orologio viene rifatta.

## 0.29.2

- Settaggi › Notifiche: tolta la riga «Ingresso e uscita dalla stanza». Il suono di ingresso e uscita c'è sempre (col volume unico); il pop-up per chi entra è stato eliminato.

## 0.29.1

- Settaggi › Notifiche: ogni attività ha ora il nome su una riga e sotto le spunte «Suono» e «Pop-up», che vanno a capo da sole quando la finestra è stretta; niente più colonne che si tagliano con la home ridotta al minimo.
- Suoni di muto: **un solo bip** quando riattivi, **due bip** quando silenzi. Il microfono usa le note di prima; le cuffie un tono più basso.

## 0.29.0

- **Notifiche rifatte.** Le notifiche di Windows non ci sono più: fuori dalla home compare un pop-up in basso a destra, come quello di votazioni e sondaggi, che dura 5 secondi (un clic apre la sezione, la × lo chiude, col mouse sopra si ferma). Dentro la home restano gli avvisi in alto a destra.
- **Suoni**: si aggiungono al nuovo messaggio in chat (se la scheda chat non è davanti), alla webcam accesa (se la scheda webcam non è davanti), alla proposta di file (se la scheda trasferimenti non è davanti), alla condivisione schermo e alla lavagna. Tutti usano il suono di prima e un volume unico.
- **Ingresso/uscita dalla stanza** e **muto microfono/cuffie** hanno suoni propri, brevi e discreti: ingresso = tre note che salgono, uscita = tre che scendono; microfono e cuffie hanno due note diverse (discesa = silenziato, salita = riattivato).
- **Settaggi › Notifiche** riordinati: un cursore del volume e una tabella con, per ogni attività (chat, webcam, sondaggi e votazioni, condivisione schermo, ingresso/uscita, file, lavagna), la spunta del suono e quella del pop-up (chat: solo suono; sondaggi e votazioni: solo suono, il pop-up c'è sempre). Un interruttore unico spegne tutti i pop-up lasciando suono, pallino e icona arancione. Tolta la vecchia spunta «Suono quando qualcuno entra o esce» (ora è la riga «Ingresso e uscita dalla stanza»).
- Trasferimento file: chi invia non riceve più avvisi per accettazione o rifiuto (restano le righe in chat).
- Le impostazioni degli avvisi sono ripartite dai valori predefiniti (tutto acceso).

## 0.28.2

- Corretto: a tutto schermo, trascinando la home dalla barra del titolo la finestra tornava subito a tutto schermo e non si poteva spostare su un altro monitor; con schede aperte a finestra la home non si ridimensionava. Entrambi derivavano dalla difesa aggiunta nella 0.28.1 sul mouse e sui bordi, che ora è rimossa (resta solo il ripristino dei limiti alla chiusura di una scheda).

## 0.28.1

- Corretto (probabile): dopo aver chiuso una condivisione aperta in scheda con Concilium a schermo intero, la home non si poteva più ridimensionare pur mostrando le frecce sul bordo. Ora, alla chiusura di una scheda e quando la finestra torna a dimensione normale, vengono rilasciate eventuali catture del mouse rimaste e ripristinati i limiti di dimensione; il trascinamento dei bordi riparte anche se la cattura era rimasta bloccata.

## 0.28.0
- **Notifiche riviste.** Se stai guardando Concilium (home attiva) compare l'avviso in alto a destra; se è ridotto a icona, nascosto o *coperto da altre finestre* arrivano notifica di Windows, suono, icona arancione e il pulsante nella barra delle applicazioni lampeggia finché non lo riapri. Prima, con la home visibile ma in secondo piano, non arrivava nulla o solo un avviso invisibile.
- Se la sezione dell'avviso è già davanti a te non compare nulla; se la scheda è un'altra, si accende il pallino anche per i messaggi arrivati a programma ridotto.
- **Colore dell'icona di avviso**: era marrone, ora è arancione; ha anche la dimensione giusta per barra del titolo, barra delle applicazioni e anteprima.
- Cuffie silenziate: tace solo il suono, gli avvisi visivi restano.
- Il limite di un avviso ogni 15 secondi vale per persona (schermo, webcam, lavagna): due persone diverse non si coprono più.
- Nuovi avvisi: votazioni e sondaggi (con la sua voce nei settaggi), trasferimenti rifiutati o non riusciti, selfie di gruppo salvato.
- Restano senza avviso, di proposito: uscita di persone, fine di condivisioni/webcam/lavagna, segnalazioni di password diversa (restano nella chat).

## 0.27.0
- Settaggi riorganizzati: la sezione «File» è ora una card della pagina **Generale**, dove si è spostato anche il **Tema**; «Aspetto» sparisce e la pagina «Dadi» diventa **Chat** (con l'aspetto della chat, moderna o classica, e i dadi).
- «Accesso» in Webcam e Condivisione schermo si chiama ora **Permessi** e ha una breve spiegazione; la sezione Visualizzazione della webcam spiega ogni voce.
- Testi dei settaggi più brevi e omogenei: ogni voce ha una riga di spiegazione; i testi sui dadi e sugli avvisi sono accorciati.
- Controlli: un tasto non può essere assegnato a due funzioni (push-to-talk, sussurro, muto microfono, muto cuffie); i cursori dei volumi nei settaggi seguono le modifiche fatte dalla finestra principale; la card «Permessi» di Generale si chiama «Controllo e sussurri» per non confondersi.

## 0.26.0
- Selfie di gruppo: si salvano nella cartella dei file ricevuti; la voce della cartella selfie è tolta dalle impostazioni.
- Trasferimento file: con un doppio clic (o «Mostra nella cartella») si apre la cartella anche per i file che hai inviato tu, selfie compresi.
- Chat: nell'aspetto con l'ora, copiando più messaggi si incollano tutte le righe (e la selezione non si perde quando arriva un nuovo messaggio); nei fumetti ora si selezionano i messaggi (clic, Maiusc+clic, Ctrl+clic, trascinando) e si copiano con Ctrl+C o dal menu; nuovo «Seleziona tutto».
- Microfono e cuffie: dopo una chiusura voluta di Concilium, al successivo ingresso vale l'impostazione «Entra sempre con il microfono silenziato»; se invece Concilium si è chiuso da solo (crash, spegnimento di Windows, riavvio) microfono e cuffie tornano com'erano.
- Annotazioni sullo schermo: nuova icona «Cancella i tratti di tutti» (anche quelli degli altri) accanto a Permessi.

## 0.25.0
- Annotazioni sullo schermo condiviso: nella colonna degli strumenti c'è la nuova icona **Permessi** (si apre a sinistra) con l'elenco di chi sta guardando: spuntando una persona, anche lei può scrivere sul tuo schermo.
- Chi ha il permesso vede nella finestra della condivisione l'icona **Annota**: apre i suoi strumenti (penna, colori, figure, gomma) e i suoi tratti compaiono a tutti. Togliendo la spunta, o chiudendo le annotazioni, la sua penna si ferma subito.
- Di partenza nessuno può scrivere; i permessi valgono per tutta la condivisione. La lavagna resta una cosa separata, senza alcun legame con lo schermo condiviso.
- Limiti: chi annota deve vedere il video intero (non ingrandito); condividendo una sola finestra le annotazioni non compaiono nel video.

## 0.24.1
- Corretto un errore di compilazione della 0.24.0 (una proprietà tolta per sbaglio da chi guarda lo schermo).

## 0.24.0
- Lavagna e annotazioni dello schermo ora sono due cose separate.
  - **Lavagna**: è solo la lavagna condivisa (strumenti, sfondo, permessi, apri/salva). Non ha più nulla della condivisione dello schermo: tolti lo sfondo «Schermo condiviso», «Annota il tuo schermo», «Disegna»/«Usa il PC» e «Fine annotazione».
  - **Annotazioni sullo schermo**: partono solo dall'icona della lavagna sulla barra rossa della condivisione e usano soltanto lo strato di disegno e la colonna azzurra a destra, senza aprire la lavagna. Gli strumenti sono penna, figure, gomma, «Muovi immagine», colore, spessore e trasparenza, annulla, «Cancella i miei», immagini, «Disegna»/«Usa il PC» e «Fine annotazione».
  - I tratti stanno sullo schermo, quindi chi guarda li vede direttamente nella condivisione (la colonna e la barra rossa no). Chiusa la colonna (icona spenta, «Fine annotazione» o condivisione fermata) resta la sola condivisione.
- Con la penna in mano i tasti della colonna e della barra della condivisione restano sempre utilizzabili: lo strato di disegno li lascia passare, qualunque sia l'ordine delle finestre. Esc e Ctrl+Alt+D funzionano come prima.
- Pulizia: gli strumenti di disegno (penna, colore, spessore, immagini) sono scritti una volta sola e usati sia dalla lavagna sia dalle annotazioni; tolto il codice del vecchio sfondo «schermo» (visione del flusso dentro la lavagna, salvataggio con sfondo, avvio automatico della condivisione, suoi testi e traduzioni).
- Limite: condividendo una finestra (non un monitor) le annotazioni stanno sullo schermo e non nella finestra, quindi chi guarda non le vede.

## 0.23.3
- Lavagna aperta dall'icona della barra rossa: quando l'annotazione finisce (icona spenta, «Fine annotazione» o condivisione fermata) la lavagna si chiude da sola, invece di restare attiva senza finestra.
- Tolto un avviso del compilatore.

## 0.23.2
- Annotando lo schermo la barra di Windows resta visibile e utilizzabile (lo strato di disegno non la copre più).
- Partendo dalla lavagna con lo sfondo «Schermo condiviso» non compare più, per un attimo, la finestra della lavagna staccata: la scheda resta dov'è e al termine torna com'era.

## 0.23.1
- Chat a fumetti (anche private): il testo è un po' più grande; l'ora resta com'era.
- Colonna degli strumenti della lavagna:
  - ci sono anche «Sfondo», «Apri lavagna» e «Permessi…» (il permessi si aprono in un menu a sinistra). Cambiare sfondo o aprire una lavagna da file riporta alla lavagna.
  - Ridotta, resta solo una linguetta attaccata al bordo destro: non sconfina più nel monitor accanto né cambia dimensione.
  - Aprendo i menu colore, spessore, sfondo o permessi la barra non si ridisegna più.
- Annotazione partita dall'icona della lavagna sulla barra rossa: la finestra della lavagna non compare nemmeno per un attimo, e con «Fine annotazione» non si apre.

## 0.23.0
- Condivisione dello schermo: sulla barra rossa c'è una nuova icona, la lavagna. Accesa, annoti lo schermo con tutti gli strumenti della lavagna; spenta, torni alla sola condivisione. Se non hai una lavagna aperta, la apre da sola.
- Gli strumenti della lavagna ora stanno in una barra verticale a destra, centrata, nei colori di Concilium: penna, figure, gomma, muovi immagine, colore, spessore, annulla, cancella i miei, immagine, salva, svuota lavagna, «Disegna»/«Usa il PC» e «Fine annotazione». I menu (colore, spessore) si aprono verso sinistra. La freccina a sinistra la nasconde a destra lasciando una linguetta, come per la barra rossa.
- Mentre annoti la finestra della lavagna si nasconde: resta solo lo schermo con i tuoi tratti, la barra rossa e la colonna di strumenti (che non compaiono nello streaming).
- Dalla lavagna con lo sfondo «Schermo condiviso» si arriva alla stessa modalità, con l'icona della lavagna già accesa sulla barra rossa: è identico partire da lì o dalla condivisione.
- Chat a fumetti: l'ora torna come nella 0.22.1 (piccola, accanto all'ultima riga se c'è posto), ma mezza riga più in basso del testo.

## 0.22.2
- Chat a fumetti: l'ora è più piccola e sta sempre sotto il testo, a destra.
- Quando arriva un sondaggio o una votazione, il riquadro non diventa mai la finestra attiva (nemmeno cliccandolo): chi sta scrivendo in chat continua a scrivere senza interruzioni.

## 0.22.1
- Corretti gli errori di compilazione della 0.22.0 (chat a fumetti).

## 0.22.0
- Chat a fumetti (vista «moderna», quella di partenza): i tuoi messaggi a destra, quelli degli altri a sinistra con il nome e l'ora, nei colori del tema. I messaggi di Concilium (avvisi, esiti, errori) sono fasce sobrie a tutta larghezza, con testo piccolo e centrato, che non disturbano la conversazione. Tasto destro su un messaggio: «Copia il messaggio». La rotellina scorre la chat anche mentre scrivi.
- In «Settaggi › Aspetto» puoi scegliere tra la vista moderna e quella classica (una riga per messaggio con l'ora, come prima); vale sia per la chat della stanza sia per quelle private.
- Chat privata: i messaggi privati non compaiono più nella chat della stanza (sparisce anche la casella «Privato a…» sotto la chat). Si apre una scheda col nome della persona, che contiene solo i messaggi tra voi due: con il doppio clic sul suo nome (se sta condividendo lo schermo il doppio clic continua ad aprire lo schermo), con il tasto destro sul nome › «Chat privata», oppure cliccando sull'avviso di un suo messaggio. La scheda è come le altre: si stacca in finestra e si riattacca alla home; si chiude con la ×. La cronologia resta finché sei nella stanza (anche chiudendo la scheda); se la persona esce la scheda lo dice e la scrittura si ferma, finché non torna. I messaggi privati nuovi accendono un pallino sulla scheda e un avviso. I dadi lanciati da una chat privata vanno solo a quella persona.

## 0.21.1
- Corretto l'errore di compilazione della 0.21.0 (avvisi nella home) e sistemati i tre avvisi (warning) del compilatore.

## 0.21.0
- Avvisi nella home: mentre usi Concilium compaiono avvisi a comparsa (chat, schermo, webcam, lavagna, file, ingressi, secondo le spunte dei settaggi) nello stile del tema. Restano 15 secondi (col mouse sopra il conto si ferma), un clic porta alla sezione che riguarda, la × li chiude prima.
- Si impilano in alto a destra, sotto le schede, come una coda che si riordina da sola (al massimo 5 insieme). Vale lo stesso limite di sempre: lo stesso tipo di avviso non si ripete prima di 15 secondi. Non compare l'avviso della sezione che hai già davanti, e con le cuffie silenziate non compare nulla. Se la home è chiusa o ridotta a icona resta l'avviso vicino all'orologio.

## 0.20.10
- Crash mentre si guarda una condivisione, la webcam o la lavagna di un altro: corretta una possibile sovrapposizione tra decodifica del video e chiusura del decodificatore (rilasciare il codec di Windows mentre lavora faceva chiudere il programma di colpo). Ora le due operazioni non si sovrappongono più.
- Diario dei crash (%AppData%\Concilium\log.txt): gli errori del programma ora si scrivono con la traccia completa; per i crash «di Windows» (codec, driver), che non lasciano scrivere nulla, al riavvio compare «CRASH: la sessione precedente è terminata senza chiusura regolare» con il modulo che ha fallito, letto dagli eventi di Windows. Ogni avvio scrive anche la versione.
- Lavagna con lo schermo come sfondo: accanto al tuo nome (e a quello del proprietario, per gli altri) non compare più l'icona di condivisione schermo; niente notifica né doppio clic sul nome: lo schermo si vede e si annota dalla lavagna.
- Salvataggio della lavagna come immagine con lo schermo di sfondo: ora lo sfondo c'è (durante l'annotazione, prima della finestra di salvataggio) invece del nero.

## 0.20.9
- Lavagna sullo schermo condiviso: con «Esc = torna a usare il PC» tutte le icone della lavagna diventano grigie e restano attivi solo «Disegna» (per tornare ad annotare) e «Fine annotazione».

## 0.20.8
- Condivisione schermo: parte e prosegue anche se nessuno la guarda (prima restava in attesa del primo spettatore). Il consumo resta ridotto solo in pausa.
- Audio della condivisione di un altro: il cursore torna a partire dal 100%, ma il livello complessivo è molto più basso (il 100% di prima corrisponde ora a circa il 30%).
- Lavagna sullo schermo condiviso: le immagini ora si ruotano (la zona della maniglia ora coincide con quella disegnata) e, cambiando strumento, la selezione non resta più evidenziata.
- Dopo «Esc = torna a usare il PC», tornando a «Disegna» lo strato di annotazione viene riattivato e riportato davanti a tutto.

## 0.20.7
- Home: le dimensioni non crescono più a ogni apertura. Alla prima apertura (o senza dati salvati) l'altezza è quella minima e la larghezza il doppio dell'altezza minima; poi la home si riapre com'era alla chiusura (posizione, dimensioni, scala dello schermo). Le dimensioni già salvate in modo errato vengono scartate una volta.
- Lavagna sullo schermo condiviso: le immagini si possono spostare più volte (prima, dopo il primo spostamento tornavano al posto vecchio).
- Audio della condivisione schermo di un altro: parte al 50% invece che al 100%, con lo stesso cursore (0–200%).

## 0.20.6
- Anteprima della condivisione: copia dei pixel resa più robusta e aggiornata anche quando la scheda viene mostrata dopo l'avvio.
- Condividi una finestra: l'elenco ora include anche le finestre ridotte a icona (segnate con ▁, vengono ripristinate quando le condividi), non mostra più quelle chiuse o nascoste e riconosce le app di Windows Store.
- Fine annotazione: con un solo clic si chiude l'annotazione, torna la lavagna normale senza lo sfondo dello schermo e, se la condivisione l'aveva avviata la lavagna, si ferma anche quella. Se la condivisione finisce da un'altra parte, l'annotazione si chiude da sola.
- Tolto l'avviso sulle linee doppie.
- Con lo schermo condiviso ora puoi muovere, ridimensionare e ruotare le immagini con «Muovi immagine» anche mentre annoti.
- Finita l'annotazione, la finestra della lavagna torna esattamente alle dimensioni di prima.

## 0.20.5
- Volume personalizzato per utente: ora si salva e resta anche dopo aver chiuso e riaperto Concilium.
- Lavagna sullo schermo condiviso: le immagini caricate ora si vedono subito anche mentre annoti.
- Anteprima della tua condivisione: non resta più nera quando lo schermo è fermo.
- Via diretta: l'icona «Schermo condiviso» della lavagna avvia la condivisione (con le impostazioni predefinite) e ti porta subito a disegnare, con la barra della lavagna pronta. Non serve aprire la scheda Condividi.

## 0.20.4
- Lavagna: le finestre staccate dalle schede non dipendono più dalla finestra principale (nella 0.20.0-0.20.3 sparivano, barra degli strumenti compresa, se la home veniva ridotta a icona: per questo non si vedevano più gli strumenti per annotare lo schermo). Per stare davanti alla home vengono portate in primo piano al momento dell'apertura.
- Volume personalizzato per ogni persona: resta anche cambiando stanza (prima tornava al livello predefinito).
- Banda in uscita con priorità: 1) voce del microfono, 2) video della condivisione, 3) audio della condivisione, 4) webcam. Quando la rete non regge, cede per prima la webcam (metà dei quadri, poi si ferma e riparte da un quadro chiave), poi salta l'audio della condivisione, per ultimo il video; la voce non viene mai toccata.
- La codifica con la scheda video è sempre attiva (se c'è, con ritorno automatico al software): tolta la casella dai settaggi.
- Tolti il log della codifica e il codice che serviva solo a quello; ripulito il codice non più usato.

## 0.20.3
- Meno consumi con webcam e condivisione schermo: il video viene codificato dalla scheda video quando c'è (Quick Sync, NVENC, AMD), con ritorno automatico al codificatore software se qualcosa non va; si può disattivare nei settaggi (Condivisione schermo › Qualità).
- Condivisione schermo: il timer a 1 ms (che teneva sveglia la CPU di tutto il sistema) non serve più, e il «niente risparmio energetico» resta attivo solo mentre qualcuno guarda; a riposo il sistema torna a risparmiare.
- Webcam: se nessuno guarda l'anteprima né riceve la trasmissione, i quadri della camera vengono scartati subito, senza convertirli; i quadri oltre il limite di fps non si elaborano.
- Chi guarda: con la scheda nascosta o la finestra ridotta a icona non si decodifica né si disegna (alla ripresa si chiede un quadro chiave); il disegno usa un'interpolazione più leggera salvo forti riduzioni.

## 0.20.2
- Schermo di un altro utente: si apre come scheda della home (poi staccabile come finestra, con trascinamento o doppio clic). Lo schermo intero stacca la scheda in una finestra.
- La tua condivisione: la scheda resta aperta e mostra l'anteprima di ciò che trasmetti, al posto dei settaggi. Con la scheda davanti, l'icona «Condividi schermo» ferma la condivisione; altrimenti porta davanti la scheda.
- Notifiche unificate: ogni tipo (chat, schermo, webcam e selfie, lavagna, file, ingresso in stanza) si attiva o disattiva nei settaggi, sezione Notifiche. Tutte si comportano allo stesso modo: compaiono solo se la home non è aperta, con segnale acustico (volume regolabile), icona di Concilium arancione e avviso vicino all'orologio; un clic apre la home sulla scheda giusta, o la finestra se l'avevi staccata. Con la home aperta su un'altra scheda, i nuovi messaggi accendono un pallino arancione sulla scheda Chat. Le proposte di file ora rispettano l'interruttore dei file; il lampeggio della barra delle applicazioni è sostituito dall'icona arancione.
- Chi aveva spento «Qualcuno condivide schermo, webcam o lavagna» trova spenti tutti e tre i nuovi interruttori.

## 0.20.1
- Settaggi: attivando o disattivando i dadi, l'icona in chat e la finestra dei dadi cambiano subito (prima alla chiusura dei settaggi).
- Settaggi: cambiando la webcam predefinita il formato video scelto per la webcam precedente viene azzerato, e se la webcam è accesa si riapre subito con la nuova (prima serviva spegnerla e riaccenderla).
- Settaggi: i fotogrammi al secondo predefiniti della condivisione mostrano lo stesso valore di riserva nei settaggi e nella finestra di condivisione.

## 0.20.0
- Numerazione: Concilium è ancora in sviluppo, quindi la versione riparte dalla serie 0.x secondo il versionamento semantico (0.MINORE.CORREZIONE). Tutto questo elenco è stato rinumerato a ritroso: le vecchie 1.y.z sono ora 0.(y+1).z, la vecchia 1.0 è 0.1.0.
- Schede staccate: la finestra che si stacca da una scheda resta sempre davanti alla home.
- Home: alla prima apertura (o senza dati salvati) si apre all'altezza minima e a una larghezza pari al 140% del minimo; la larghezza minima resta quella di prima. Se l'utente la ridimensiona o la sposta, alla riapertura si usano posizione, monitor e dimensioni dell'ultima volta (anche massimizzata); se quel monitor non c'è più si riparte dall'apertura iniziale.
- Dadi: dopo un lancio tornano a uno i dadi di tutti i tipi, non solo quello lanciato; tolto il pulsante «Chiudi» (basta la X della finestra, o Esc) e la finestra si adatta al nuovo layout.
- Settaggi più fluidi: le pagine sono costruite in anticipo e il cambio pagina non rifà nulla.
- Lavagna: corretta una perdita di memoria (l'ascolto del cambio tema non veniva rimosso alla chiusura).

## 0.19.103
- Finestra dei dadi: tutti i dadi sono disegnati in visuale isometrica (tetraedro, cubo, ottaedro, trapezoedro, dodecaedro, icosaedro; il d100 è una coppia di d10), con bordo esterno doppio e facce interne sottili.
- Dopo un lancio il numero di dadi di quel dado torna a uno.

## 0.19.102
- Dadi: l'icona nella chat ha lo stesso colore di sondaggio e votazione ed è cliccabile (resta nascosta se i dadi sono disattivati nei settaggi). Cliccandola si apre una finestra con i dadi da gioco di ruolo d100, d20, d12, d10, d8, d6, d4 in una riga: un clic lancia in chat, le frecce a V sopra e sotto ogni dado cambiano quanti dadi lanciare (da 1 a 100, anche tenendo premuto).
- La finestra è solo un'interfaccia: il lancio e la visualizzazione in chat sono quelli di sempre e le formule scritte a mano continuano a funzionare.

## 0.19.101
- Condivisione schermo: i menu «Chi vede…» e «Cambia sorgente…» si chiudono cliccando fuori (anche in un'altra applicazione).
- Condivisione schermo: la barra rossa compare sul monitor che stai condividendo (prima partiva sempre sul principale, quindi con «Schermo 2» sembrava partire sullo schermo 1).
- Settaggi più fluidi: pagine costruite in anticipo, cambio pagina con un solo calcolo di impaginazione, misure dei testi lunghi memorizzate, spazio della barra di scorrimento sempre riservato (niente andirivieni dei testi a capo, soprattutto nei Dadi).
- Settaggi: le impostazioni di webcam (qualità, sfocatura, accesso) e di condivisione (puntatore, accesso) si applicano subito anche a webcam e condivisione già in corso.

## 0.19.100
- In tutta l'applicazione la rotellina non cambia più il valore di menu a tendina chiusi, barre (volumi, percentuali, qualità…) e campi numerici: scorre la pagina che li contiene, se c'è.

## 0.19.99
- Settaggi: la rotellina non cambia mai più una voce dei menu a tendina (a meno che la tendina sia aperta) né le barre dei volumi o delle altre percentuali: sopra questi controlli scorre la pagina. I controlli stessi ignorano la rotellina, quindi vale anche quando la scheda non riceve il filtro generale.

## 0.19.98
- Settaggi: la rotellina scorre solo la pagina e non cambia più menu a tendina, barre del volume o altre impostazioni (era rotto da quando i settaggi sono una scheda).
- Settaggi: le voci con spunta che vanno a capo con la finestra stretta crescono in altezza e non tagliano più la seconda riga.
- Condivisione schermo con un gioco a schermo intero: Concilium non contende più l'ordine delle finestre e la cattura di riserva non usa il metodo che faceva lampeggiare lo schermo.
- Stanze: un clic su uno spazio vuoto del riquadro toglie l'evidenziazione del nome.

## 0.19.97
- Colonna delle stanze più stretta (circa il 14 %); le otto icone si dividono la sua larghezza e non escono più dal bordo.
- Webcam: cambiando scheda la trasmissione continua; si spegne solo chiudendo la scheda o la finestra, oppure cliccando l'icona accesa quando la scheda è davanti (se è una finestra, il clic la porta in primo piano).
- Lavagna: l'icona accesa chiude la scheda davanti (con la solita conferma) o porta in primo piano la finestra.
- Settaggi e Trasferimento file: se sono finestre, il clic sull'icona le porta in primo piano invece di chiuderle.
- Chat: tolta la scritta «CHAT» ridondante; nella barra del titolo della home non compare più il nome della stanza.
- Trascinando una finestra sulla barra delle schede compare l'anteprima dell'area che occuperà, prima di rilasciare il mouse.

## 0.19.96
- Home ridisegnata: a sinistra una colonna di larghezza fissa con le stanze (che scorrono se sono tante) e sotto le otto icone in fila, tutte uguali, in basso a sinistra; a destra la chat, mai più stretta delle stanze.
- La zona della chat è ora a schede, come un browser: «Chat» è sempre presente; Webcam, Lavagna, Trasferimento file, Condivisione e Settaggi si aprono come schede premendo la loro icona (non più come finestre separate).
- Ogni scheda si chiude con la x al passaggio del mouse (o clic centrale), si riordina trascinandola, e con doppio clic o trascinandola fuori dalla barra diventa finestra; una finestra trascinata sulla barra delle schede torna scheda. Aperture e chiusure sono animate.
- Annotare lo schermo dalla lavagna porta la lavagna in una finestra propria.

## 0.19.95
- Trasferimento file: chi riceve non deve più scegliere la cartella a ogni invio. Ogni proposta compare nell'elenco dei trasferimenti con i tasti Accetta e Rifiuta; durante lo scarico c'è il tasto Pausa / Riprendi.
- Settaggi: nuova sezione File con la cartella di salvataggio.
- Notifiche di richiesta e di fine scarico solo se la finestra dei trasferimenti non è quella attiva.
- Settaggi: webcam primaria (sezione Webcam) e monitor primario (sezione Condivisione schermo); il selfie di gruppo passa nella sezione Webcam.

## 0.19.94
- Home: il numero di versione non è più nella barra del titolo (resta nei settaggi).
- Lavagna: tolta la vecchia estensione .concilium-lavagna, resta solo .ccum.
- Chat: la dimensione del carattere (timestamp compreso) resta quella di partenza anche cambiando monitor.
- Chat: il tasto invio ha l'altezza della casella di testo.
- Home: le icone laterali si dividono l'altezza e finiscono in linea con il fondo del riquadro stanze.

## 0.19.93
- Condivisione schermo: cambiando sorgente, l'overlay si ricalcola sul nuovo monitor (DPI e geometria come all'avvio).
- Lavagna: unica riga di icone, «Muovi immagine», file .ccum (il vecchio .concilium-lavagna si apre ancora) e trascinamento del file sulla lavagna per aprirlo.
- Home: le icone Trasferimento file e Impostazioni si accendono e, cliccate da accese, chiudono la finestra; le Impostazioni non bloccano più le altre finestre.
- Impostazioni: nuove pagine Webcam e Condivisione schermo, condivise con le rispettive finestre.
- Conferma ricezione file col tema Concilium, con cartella di destinazione nella stessa finestra.
- Scelta destinatari file: finestra ad altezza automatica, i tasti Invia/Annulla ci sono sempre (corretto il caso senza pulsanti).
- Stanze: icona con numero di persone al posto di «N persone»; «Crea stanza» è un'icona nell'intestazione.
- Chat: tasto invio a icona.
- Controllo remoto: chi controlla non vede più il banner «sta controllando il tuo PC».

## 0.19.92
- **Chat con carattere fisso**: data/ora, nomi e testo usano sempre la stessa dimensione, anche cambiando monitor (con scala diversa).
- **Elenco persone**: il nome è un poco più grande; «versione vecchia» e il numero di versione sono in corsivo.
- **Cambio sorgente nella condivisione**: l'overlay (e la barra del controllo remoto) si sposta sul monitor della nuova sorgente.
- Corretto un avviso del compilatore (campo di testo).

## 0.19.91
- **Tutte le finestre secondarie nello stile di Concilium** (la home resta com'è):
  - **Sondaggio e votazione**: finestra di creazione con campi, casella e pulsanti nuovi; il riquadro che arriva a chi vota ha icona, barra del tempo che si accorcia e pulsanti Concilium.
  - **Stanze**: «Nuova stanza» e «Password della stanza» con campi arrotondati e pulsanti Concilium.
  - **Webcam**: barra a icone con suggerimenti (anteprima, in onda, aggiungi, selfie, specchio, primo piano, impostazioni); «in onda» si accende di rosso.
  - **Impostazioni webcam e Impostazioni**: caselle di spunta, cursori, elenchi con caselle e pulsanti nel nuovo stile; Invio e Esc chiudono.
  - **Visione dello schermo condiviso**: barra in basso a icone (muta, volume, adatta, schermo intero) e pulsanti del controllo remoto sopra il video nello stile Concilium.
  - **Finestre di messaggio**: ora con pulsanti Concilium, Invio/Esc come prima.
- Nuovi componenti nel kit: campo di testo, casella di spunta, elenco con caselle, base comune per le finestre di dialogo, pulsanti di solo testo.
- Nuove icone: più, specchio, puntina, schermo intero.

## 0.19.90
- **Trasferimento file nello stile di Concilium**: una scheda per ogni trasferimento (freccia giù/su, barra di avanzamento, velocità, stato) al posto dell'elenco di Windows; comandi a icone in alto con suggerimento; doppio clic apre la cartella. Scelta dei destinatari con caselle nello stile dell'app.
- **Elenco persone**: in grassetto solo il nome; «(tu)», versione, sussurri restano normali.
- **File ricevuto**: oltre alla notifica ora lampeggia anche il pulsante nella barra delle applicazioni.
- Corretto un avviso del compilatore (menu).

## 0.19.89
- **Nuovo kit grafico di Concilium** (UiKit.cs): pulsanti a icona, cursori, pannellini a comparsa, separatori; servono a convertire una finestra alla volta.
- **Lavagna rifatta**: una barra in alto di sole icone (con suggerimento al passaggio del mouse). Colore, spessore/trasparenza e sfondo si aprono in un pannellino sotto l'icona; cursori e interruttori nello stile di Concilium.
- **Finestre di messaggio di Concilium** al posto di quelle di Windows (conferme, avvisi, errori): stessi colori, stessa lingua dell'app, Esc e Invio come prima.
- **Menu (tasto destro, icona accanto all'orologio)** nei colori di Concilium, chiari o scuri come il resto.
- Nuove icone: penna, gomma, linea, freccia, rettangolo, ellisse, sposta, immagine, cestino, annulla, salva, spessore, trasparenza, sfondo, apri, goccia, svuota, persone.

## 0.19.88
- Banner del controllo: la larghezza è fissa (calcolata sul più lungo dei due testi, normale e in pausa), quindi il tasto «Revoca» non si sposta più quando il testo cambia muovendo il mouse.

## 0.19.87
- Banner «sta controllando il tuo PC»: ora si affianca alla barra rossa (subito a destra, dopo le icone), a misura del testo, con poco spazio prima del tasto di revoca; non finisce più dietro all'overlay.
- Chi ha il controllo ora può anche terminarlo da solo: nuovo tasto «Termina il controllo» accanto a quello di pausa nella finestra di visione.
- Nuova notifica «{nome} è entrato in stanza» quando Concilium è ridotto a icona o nascosto (disattivabile in Impostazioni › Notifiche; per i già presenti appena entrati non scatta).
- Invio file: la scelta dei destinatari è ora esplicita. Una finestra a tema Concilium elenca le persone in stanza con una spunta ciascuna (più «Tutti» e «Nessuno»); la persona selezionata nell'elenco è solo il suggerimento iniziale, altrimenti sono tutte spuntate. Con una sola altra persona in stanza non viene chiesto nulla.

## 0.19.86
- Controllo remoto: nella barra rossa è ora un'unica icona (schermo con cursore; accesa mentre qualcuno ha il controllo, un clic la riprende). Cliccandola si apre una finestra a tema Concilium dove si sceglie a chi darlo (tra chi sta guardando), se consentire il copia e incolla di testo e si leggono tutte le avvertenze di sicurezza (prima in un avviso di Windows). La finestra non finisce nello streaming.
- Barra rossa: si riporta da sola sopra le altre finestre ogni secondo (dopo molto tempo Windows poteva metterla dietro al browser).
- Elenco della home: i nomi delle persone sono in grassetto.
- Icona accanto all'orologio: barra «/» = microfono muto, barra «\» = cuffie silenziate, X (entrambe) = tutti e due. Il puntino verde/rosso funziona come prima.

## 0.19.85
- Persone non raggiungibili: il suggerimento non compare più sulla riga; c'è una piccola icona «i» a destra, e solo passandoci sopra si leggono i dettagli.
- Barra rossa della condivisione riscritta a icone, nello stesso stile del resto: in alto a sinistra il numero di spettatori con un occhio (occhio barrato e senza numero se nessuno guarda; un clic apre il menu «Chi vede»); a destra pausa/play (cambia da sola), stop, cambia sorgente, webcam, cursore del mouse e statistiche (queste ultime tre sono interruttori: chiari = attivi). Ogni icona ha il suo suggerimento.
- Nel menu dell'occhio, in fondo sotto «Nessuno», c'è «Chi entra dopo in stanza, può vedere» (non più una spunta nella barra).
- Controllo remoto: un'unica sezione con menu a tendina, tasto «Dai il controllo» e spunta del copia e incolla.
- Menu a tendina, menu contestuali e suggerimenti della barra non finiscono più nello streaming (esclusi dalla cattura).

## 0.19.84
- Impostazioni, sezione audio: nuova spunta «Silenziando le cuffie, silenzia anche il microfono» (disattivata di default). Riattivando le cuffie il microfono resta com'è.
- Persone su un'altra rete: la dicitura diventa «(non raggiungibile)» e passando il mouse sulla riga compare un suggerimento con i dettagli (non può sentirti né parlarti, niente chat, niente webcam, lavagna, condivisione schermo o file).

## 0.19.83
- Nome: massimo 13 caratteri (anche per i nomi già salvati più lunghi).
- Elenco persone: il ping sta subito prima delle icone (microfono, cuffie, webcam, lavagna, schermo), che ora occupano l'estremo bordo destro.
- Cambio sorgente durante la condivisione: la risoluzione si adatta da sola alla nuova sorgente (stessa regola del limite scelto all'avvio); chi guarda riceve il nuovo formato e si adatta, e il titolo del flusso viene aggiornato. Se il nuovo codificatore non parte, resta la sorgente precedente.

## 0.19.82
- Overlay di condivisione: nuovo tasto «Cambia sorgente…» (schermi e finestre aperte) per cambiare ciò che si condivide senza interrompere la condivisione. La risoluzione trasmessa resta la stessa (le finestre vengono adattate con bordi neri); il controllo remoto segue la nuova sorgente.
- Suono discreto anche alla riattivazione di microfono e cuffie (una nota più alta di quella del silenziamento).
- Elenco della home: se cambia solo un dettaglio (parla, icone, ping) si ridisegnano soltanto le righe interessate invece di ricostruire tutto l'elenco; il ping è arrotondato e cambia al massimo ogni 2 secondi. Meno refresh con PC sotto carico.
- Lavagna: immagini anche con trascinamento sulla finestra (file o immagini) e con Ctrl+V (immagine copiata o file immagine copiato in Esplora risorse).

## 0.19.81
- Stanze vuote: chi esce da una stanza (o chiude Concilium) manda un annuncio di «uscita» e gli altri tolgono subito la sua voce dall'elenco; la stanza sparisce appena resta vuota, senza aspettare i ~7 secondi di scadenza. Se qualcuno cade senza salutare (rete, arresto del PC) vale ancora la scadenza di prima.

## 0.19.80
- Elenco della home: ridimensionando la finestra (soprattutto in fretta) le icone a destra del nome (microfono, cuffie, schermo, lavagna, webcam) restavano duplicate o sparivano: ora l'elenco si ridisegna per intero a ogni cambio di dimensione.

## 0.19.79
- Tolto il disegno composto della home introdotto in 1.18.78: faceva sfarfallare di continuo la finestra.
- Con le cuffie silenziate non arriva più nessuna notifica (messaggi, condivisioni, file, selfie, suono di votazioni e sondaggi, lampeggio nella barra).

## 0.19.78
- Elenco stanze: «Ingresso» è sempre la prima in alto, le altre in ordine alfabetico.
- Notifiche della chat (anche dadi): una per persona ogni 15 secondi, anche se arrivano altri messaggi; nessuna notifica (né suono né lampeggio) se la home è visibile e in primo piano.
- Finestre «Condividi schermo» e «Trasferimenti» non sono più legate alla home: non restano sempre sopra, hanno il loro pulsante nella barra delle applicazioni e si riaprono correttamente.
- Chiudendo Concilium da sloggato, alla riapertura resta la schermata di accesso; da loggato si rientra come prima (nell'ultima stanza).
- Con la condivisione schermo attiva, il pulsante nella home la ferma (come la scorciatoia) invece di aprire la finestra.

## 0.19.77
- L'icona del dado accanto alla chat non è più cliccabile: resta evidenziata in blu e il suggerimento dice «Dadi in chat: attivi».
- Freno anti-spam spostato su chi scrive: dopo 8 messaggi ravvicinati (meno di 2 s l'uno dall'altro) per 10 secondi si può inviare un messaggio ogni 2 secondi, poi si riparte da zero. Vale per Invio da tastiera e per il bottone; il testo resta nella casella e compare un avviso in chat.
- Il filtro in ricezione resta solo come rete di sicurezza contro versioni modificate (raffica di 12, poi uno al secondo): chi usa Concilium normale non lo raggiunge mai.

## 0.19.76
- Anti-spam in chat: da ogni persona si accetta una raffica di 8 messaggi (chat o dadi), poi circa uno ogni 1,5 secondi; il resto viene scartato. L'uso normale non se ne accorge.

## 0.19.75
Revisione del codice (pulizia, sicurezza, leggerezza).
- Rimossi metodi e proprietà mai usati (`ApplyScale` ~50 righe, `KeysOf`, `TcpKey`, campo `Counter`) e il flag `--no-entra`, ormai privo di significato.
- Eliminate 19 stringhe di traduzione orfane in tutte le lingue (restano solo quelle usate dall'interfaccia attuale).
- Elenco stanze: le voci scadute vengono ora davvero eliminate dalla memoria (prima restavano per sempre) e c'è un tetto di 200 stanze / 200 persone per stanza contro annunci falsi a raffica.
- Chat, dadi e votazioni ricevuti: lunghezza del testo limitata (un pacchetto enorme non può più riempire la chat).
- Verificati senza trovare problemi: percorsi e limiti del trasferimento file, controllo remoto, parser dei pacchetti di rete (già protetti da controlli di lunghezza e da try/catch).

## 0.19.74
- Settaggi › Generale › Avvio riorganizzato: una spunta «Avvia con Windows» (chi aveva «senza entrare nella stanza» passa a «sì») e una spunta «Al login entra nell'ultima stanza in cui eri», attiva di default; tolto il riquadro «Stanze».
- Ora si rientra nell'ultima stanza in cui eri (non solo in quella creata), con la sua password cifrata; se nel frattempo non c'è più viene ricreata, se esiste con un'altra password si va in «Ingresso» e un messaggio lo spiega.

## 0.19.73
- Ultima stanza creata: al login si aspetta un attimo di scoprire le stanze della rete; se quel nome esiste già con un'altra password non lo si ricrea, si entra in «Ingresso» e un messaggio in chat lo spiega.
- Nuova spunta in Settaggi › Generale › Stanze, attiva di default: «Entra nell'ultima stanza creata al login».

## 0.19.72
- Stanza principale «Ingresso» (prima «Concilium»): è sempre nell'elenco, anche vuota, e non ha l'icona di uscita. Uscendo da un'altra stanza si torna automaticamente in «Ingresso».
- Ultima stanza creata: viene ricordata (la password è cifrata con Windows, solo per il tuo utente); al login successivo viene ricreata e vi si entra in automatico. Se non ne hai mai creata una, si entra in «Ingresso».

## 0.19.71
- Corretto il secondo errore di compilazione (mancava la dichiarazione di una variabile dell'elenco delle stanze).

## 0.19.70
- Corretto l'errore di compilazione della 1.18.69 (una sostituzione di troppo aveva rovinato la dichiarazione dell'elenco).
- Dopo l'accesso si entra di nuovo in automatico nella stanza iniziale «Concilium», aperta a tutta la rete; da lì si cambia stanza o se ne crea un'altra. Il nome «Concilium» è riservato e non si può usare per una stanza nuova.

## 0.19.69
- Corretto: uscendo da una stanza l'elenco non veniva svuotato e la stanza restava visibile finché qualcosa non cambiava; ora si aggiorna subito.
- Il tasto di connessione resta acceso dopo il login anche fuori da ogni stanza.
- Persone di altre reti: accanto al nome compare «(Non connesso - non può sentirti)».

## 0.19.68
- Uscita dalla stanza: piccola icona accanto al nome della tua stanza nell'elenco (con conferma); si torna alla home come dopo il primo login. Il tasto di connessione ora riporta solo alla schermata di accesso.
- Persone non raggiungibili (altra sottorete): non c'è più l'avviso in basso; compaiono nella lista della stanza con una X sul pallino e «(non raggiungibile)» accanto al nome. Resta soltanto l'avviso «Tu fai da ponte…» per chi vede entrambe le reti.

## 0.19.67
- Tolto il passaggio tra login e home: dopo nome e IP si entra subito nella home. Il riquadro «Stanze» (ex «Nella stanza») mostra l'elenco a due livelli come TeamSpeak: le stanze della rete e, sotto, le persone presenti. Nella tua stanza le righe restano complete (icone, ping); nelle altre compaiono i nomi.
- Doppio clic su una stanza per entrare o passarci (password controllata prima); «Crea stanza…» sotto l'elenco. Il pulsante di connessione esce dalla stanza; da fuori stanza torna all'accesso.
- Tolto il box «Altre stanze» della 1.18.66 e l'atrio.

## 0.19.66
- Stanze: al login si inseriscono solo nome e IP (tolta la password). Si arriva in un atrio con l'elenco delle stanze della rete (nome, persone, se hanno la password): doppio clic per entrare, oppure «Crea stanza…» con un nome e una password facoltativa. Una stanza esiste finché c'è qualcuno dentro.
- Dentro una stanza, sotto i presenti, compare l'elenco delle altre stanze: doppio clic per passare dall'una all'altra (suona il segnale di ingresso). Per le stanze con password la si controlla prima di entrare («Password errata.»). Il pulsante di connessione porta all'atrio; «Esci» dall'atrio torna all'accesso.
- Sottoreti: ognuno comunica ora chi vede (nome compreso). Sotto i presenti compare l'avviso «Non raggiungibili da te (forse un'altra sottorete): …» e chi vede entrambe le reti vede «Tu fai da ponte: A e B non si vedono tra loro», anche in chat. Nessun traffico viene inoltrato.

## 0.19.65
- Settaggi: la pagina «Dadi» è l'ultima della lista.
- Dadi autentici: i lanci viaggiano come tipo di messaggio a parte (non come testo di chat) e solo quelli sono mostrati con il segno 🎲 e il grassetto; il segno 🎲 scritto o incollato in un messaggio normale viene tolto. Le versioni più vecchie non vedono i lanci.
- Chat: freccia su richiama l'ultimo messaggio scritto e, premendola ancora, quelli precedenti (fino a 50); freccia giù torna avanti fino a ciò che stavi scrivendo. Per i lanci di dadi si richiama la formula scritta, non il risultato.

## 0.19.64
- Dadi nella chat (con l'icona dei dadi attiva): /xdy (es. /2d6, d maiuscola o minuscola, x e y da 1 a 100); somme e sottrazioni di dadi e interi (/1d4 + 1d6, /1d8+1); «max z» e «min z» (qualsiasi combinazione di maiuscole) tengono i z dadi più alti o più bassi.
- Il lancio lo fa chi scrive (generatore casuale sicuro) e il risultato va in chat a tutta la stanza o in privato: la somma è sempre il primo valore, in grassetto; sotto gli 11 dadi compaiono anche i singoli valori tra parentesi (con max/min i dadi tenuti vengono per primi, in grassetto). Formula non valida: non si invia nulla e il testo resta nella casella.
- Nuova pagina «Dadi» nei Settaggi con le regole e il funzionamento; la spunta «Abilita dadi nella chat» è passata lì (prima era in Generale › Chat).

## 0.19.63
- Niente più seconda icona: l'icona di Concilium accanto all'orologio mostra la webcam accesa con un pallino rosso (il pallino verde resta per quando parli; con la webcam accesa vince il rosso). Il muto è ora una barra rossa in diagonale sul logo, che può comparire insieme al pallino.

## 0.19.62
- Audio della condivisione: tolta la riga di log «cattura avviata» (restano solo gli errori).
- Webcam accesa: accanto all'orologio compare un pallino rosso finché la webcam è accesa (come il pallino verde del microfono in Windows).
- Chat: nuova icona del dado, prima di sondaggio e votazione, visibile solo se in Settaggi › Generale › Chat si spunta «Abilita dadi nella chat» (spenta di default). Per ora non fa nulla.

## 0.19.61
- Audio di sistema: l'errore compariva dalla seconda condivisione in poi (la prima dopo l'avvio andava). La causa probabile è che la cattura precedente non veniva rilasciata del tutto; ora i riferimenti a Windows vengono liberati per intero.

## 0.19.60
- Condivisione schermo: «Inizia a condividere» diventa due tasti. «Condividi a tutti»: vede chiunque sia in stanza e chi entra dopo. «Condividi con invito»: non vede nessuno finché non lo spunti in «Chi vede…» sulla barra rossa.
- Audio di sistema: se Windows rifiuta l'avvio della cattura, ora provo fino a 5 varianti (anche senza eventi, a intervalli) con pausa di mezzo secondo; nel log compare l'esito di ogni tentativo e la versione di Windows.

## 0.19.59
- «Chi vede…» ora si gestisce dalla barra rossa con un menu a spunte (Tutti/Nessuno); tolto dalla finestra di condivisione. Chi è già in stanza all'avvio vede; chi entra dopo segue la spunta.
- Finestra di condivisione più bassa: occupa solo lo spazio che serve.
- Chiudendo la finestra con la X si riporta in primo piano la home, che non resta più ridotta a icona.
- Barra rossa: corretti l'area bianca a L in alto a sinistra e il tasto webcam che compariva solo dopo aver nascosto e riaperto la barra; tolto l'avviso del compilatore.

## 0.19.58
- Condivisione schermo rielaborata: la finestra di impostazione ora contiene solo cosa condividere, qualità, audio e chi può vedere; all'avvio si chiude e resta solo la barra rossa (HUD).
- Nella barra rossa: Pausa/Riprendi, aggiungi/togli la mia webcam, controllo remoto (menu a tendina degli spettatori + Dai/Riprendi il controllo, copia e incolla), mostra il cursore, chi entra dopo può vedere, statistiche (solo per chi condivide, al centro in basso, solo se spuntate) e «Chi vede…» per riaprire l'elenco.
- La barra si nasconde verso l'alto con la freccina in basso; resta una linguetta ▼ per farla ricomparire.

## 0.19.57
- Sondaggio: nel risultato in chat le scelte sono ordinate dalla più votata alla meno votata; i non votanti restano per ultimi.
- Trasferimento file: si possono trascinare file e cartelle sulla finestra (equivale a «Invia file…»).
- Chat ed elenco persone senza sfarfallio quando si avvia o si ferma una condivisione (disegno sospeso durante la scrittura del messaggio, elenco con doppio buffer).
- Notifiche di condivisione schermo, webcam e lavagna: una per tipo ogni 15 secondi (suono compreso); i messaggi in chat restano.
- Audio di tutto il sistema nella condivisione: se Windows risponde «errore imprevisto» (0x8000FFFF) all'avvio della cattura, il programma riprova fino a 4 volte con parametri leggermente diversi prima di rinunciare.

## 0.19.56
- Votazione: niente più notifica di Windows (copriva il riquadro): resta il suono e il messaggio in chat.
- Votazione: il risultato lo comunica chi ha indetto, quindi è identico e visibile a tutti (chi non lo riceve entro 5 secondi usa i voti che ha visto).
- Votazione: nel riquadro di creazione c'è la spunta «Partecipo anch'io al voto»; nel risultato è scritto se l'organizzatore era tra i votanti.
- Sondaggio: stesso funzionamento della votazione (1 minuto, risultato in chat a tutti, spunta dell'organizzatore). Il riquadro di creazione ha la domanda e le scelte: 2 visibili, e se ne aggiunge una vuota ogni volta che le riempi tutte (massimo 8). Chi vota vede un pulsante per scelta.

## 0.19.55
- Finestra webcam: la finestra non è più «posseduta» dalla home (restava sempre davanti a lei); ora con «sempre in primo piano» disattivato si può mettere la home davanti.
- Chat: due piccole icone discrete a fine riga del titolo, sondaggio (per ora vuoto, previsto in futuro) e votazione.
- Votazione sì/no: chi la indice scrive il tema (Invio per iniziare); gli altri ricevono notifica, messaggio in chat e un riquadro con Sì/No e il tempo rimasto. Dura 1 minuto o finisce quando hanno votato tutti; la chat mostra sì, no e non votanti. Una votazione alla volta; chi indice non vota.

## 0.19.54
- Settaggi: tolti il log dei tempi e il «riscaldamento» (non servivano a nulla e consumavano risorse). Restano le pagine costruite al primo uso.
- Finestra webcam: nuovo tasto «Aggiungi webcam» (menu con le webcam non ancora usate, fino a 4; sotto, «Togli: …» per rimuoverne una).
- Finestra webcam: in onda il tasto Anteprima è spento e non cliccabile (non più rosso); il tasto «Trasmetti» diventa «Spegni webcam» e spegne tutto.

## 0.19.53
- Webcam multiple: quando una webcam aggiuntiva si scollega (o ne cambia il numero) l'encoder riparte con un quadro intero e il video torna automaticamente alla sola prima webcam, come quando la si disabilita dai settaggi.
- Settaggi: 2,5 secondi dopo l'avvio il programma «scalda» la finestra in silenzio (compilazione del codice, caratteri, tema), così la prima apertura vera è più rapida. Nel log: righe «Settaggi: riscaldamento …» e, a ogni apertura, anche il momento in cui la finestra viene creata.

## 0.19.52
- Settaggi: le pagine si costruiscono solo quando le apri (all'apertura serve solo «Generale»); la riga di log «Settaggi: costruzione …» resta per misurare.
- Webcam multiple: chi era già in stanza quando aggiungevi la seconda webcam non riceveva il cambio di dimensione (succedeva dopo il riavvio della webcam) e vedeva l'immagine deformata; ora riceve sempre il cambio.
- Webcam multiple: se una webcam aggiuntiva si chiude, si scollega o smette di mandare quadri, esce dal video composto che si riadatta a quelle rimaste (anche tornando a una sola) invece di lasciare l'ultimo quadro.
- Riquadro webcam nella condivisione: il ridimensionamento mantiene le proporzioni della webcam e resta dentro l'area condivisa.

## 0.19.51
- Settaggi: apertura più leggera (impaginazione fatta una volta sola, adattamento dei testi solo sulla pagina visibile). Nel file log.txt (cartella %AppData%\Concilium) compare ora una riga «Settaggi: costruzione … ms» con i tempi, per capire dove si perde tempo se resta lenta.
- Condivisione in pausa: chi guarda vede «… condivisione in pausa» sopra l'ultimo quadro.
- Condivisione schermo: nuovo tasto «Aggiungi la mia webcam» — un riquadro con la tua webcam, spostabile e ridimensionabile, che resta sempre dentro l'area condivisa (sia schermo intero sia singola finestra). Il riquadro che vedi serve solo a posizionarlo: la webcam è composta nel video condiviso.
- Webcam: fino a 4 webcam contemporanee, nell'ordine che scegli, composte in un unico video nel tuo riquadro; la qualità scelta è il totale per tutte (Impostazioni webcam → «Più webcam insieme»).

## 0.19.50
- Lavagna: cambiando colore lo strumento scelto (linea, freccia, rettangolo, ellisse, penna) resta lo stesso; solo da gomma o «Muovi» si torna alla penna.

## 0.19.49
- Annotazione: il passaggio del mouse attraverso lo strato di disegno vale solo per la barra della lavagna; le altre finestre (home comprese) tornano sotto lo strato come prima.

## 0.19.48
- Condivisione schermo: nuovo tasto «Metti in pausa» (anche sulla barra rossa) — la condivisione resta attiva, ma non esce né video né audio; chi guarda resta sull'ultimo quadro. «Riprendi» la riavvia.
- Lavagna: nuovi strumenti Linea, Freccia, Rettangolo, Ellisse (trascini e al rilascio la figura viene inviata; la gomma le cancella come gli altri tratti). Funzionano anche sull'annotazione dello schermo.
- Lavagna: lo sfondo «Schermo condiviso» è ora un tasto a parte, non più nel menu a tendina.
- «Annota il tuo schermo»: se non stai condividendo apre la finestra di condivisione.
- Annotazione: in modalità «Disegna» lo strato lascia passare il mouse sulle altre finestre di Concilium (barra della lavagna, home…): colori, gomma, spostamento finestra restano utilizzabili senza uscire da «Disegna». Questo dovrebbe eliminare anche la crocetta sui tasti della home.

## 0.19.47
- Nuovo settaggio nella sezione Audio, attivo di default: si entra sempre nella stanza con il microfono silenziato.

## 0.19.46
- Tasti di muto (microfono e cuffie): ora accettano anche un solo tasto come Alt Gr, Ctrl destro/sinistro, Alt, Maiusc, oltre alle combinazioni. Rimossi i due pulsanti «Nessuno»: per cancellare il tasto, Backspace durante la cattura.
- Tema: corretta la freccia fantasma a metà della casella (restava il disegno alla larghezza precedente).
- "VPN" sostituito con "LAN/VPN" in tutti i testi e le traduzioni.

## 0.19.45
- Tasto connessione: il suggerimento al passaggio del mouse ora dice "Connesso".
- Da connesso, il clic sul tasto chiede conferma prima di uscire dalla stanza.
- Nuovo suono molto discreto (una nota bassa e breve) quando si silenzia il microfono o si muta l'audio; udibile anche con l'audio muto, rispetta le impostazioni di notifiche sonore e volume.

## 0.19.44
- Tolto l'avviso del compilatore (CS0649) sul campo non più usato delle icone.

## 0.19.43
- Schermata di accesso: quando non sei connesso la finestra mostra solo Nome, IP VPN, Password e Entra (al centro); una volta entrato compare la home. Premendo l'icona di connessione (la prima della colonna, accesa quando sei connesso) esci dalla stanza e torni ai dati di connessione. Gli errori di connessione compaiono sotto il pulsante Entra. Tolta la finestra di connessione separata.
- Icona di connessione: punto e tre archi concentrici, come il segnale di una rete (non più la spina).
- Icona dei Settaggi disegnata come ingranaggio pieno con otto denti e il foro al centro, centrata.
- Le altre icone scorrono di un posto in basso.

## 0.19.42
- La connessione è una finestra a parte, aperta da una nuova ottava icona (una spina; si accende quando sei connesso): contiene solo Nome, IP VPN e Password e il pulsante Entra/Esci, e si chiude da sola quando sei entrato. Si apre da sola al primo avvio (se mancano nome o IP) e se l'entrata fallisce per un dato sbagliato, mostrando l'errore.
- Tolti dalla home il riquadro «Connessione» e le scritte di stato (come «Stanza creata · in attesa…»): restano visibili solo gli errori, per qualche secondo, sotto l'elenco dei presenti.
- Ingranaggio dei Settaggi più grande, come le altre icone.
- Finestra principale più piccola: parte a circa 580 × 540 px (prima 860 × 740), minimo circa 400 × 500 px (poi scorre).

## 0.19.41
- Home riorganizzata: in alto, da sinistra, la colonna delle sette icone (microfono, cuffie, schermo, webcam, lavagna, trasferimenti, settaggi), i presenti nella stanza e la scheda Connessione (con lo stato in cima, i tre campi e Entra/Esci); sotto, a tutta larghezza, la chat. La colonna di sinistra non esiste più, quindi la finestra può essere molto più piccola (minimo circa 560 × 560 px, poi scorre).

## 0.19.40
- Home: microfono e cuffie non hanno più la scheda «Audio»: sono le prime due icone, insieme a schermo, webcam, lavagna e trasferimenti (tre per riga).
- Le icone sono larghe come quella dei Settaggi (44 × 36 px) e hanno gli angoli arrotondati senza i riquadri neri negli angoli.
- Webcam e lavagna si accendono, come lo schermo, quando sono attive.
- L'ingranaggio dei Settaggi è tornato quello di prima.
- Il pulsante Settaggi non si restringe più passando su un altro monitor: ha una riga tutta sua con altezza minima.

## 0.19.39
- Elenco «Nella stanza»: quando silenzi il microfono o muti l'audio compare accanto al tuo nome un microfono barrato o delle cuffie barrate, in rosso scuro, visibili a tutti (lo stato viaggia nei saluti, quindi arriva entro un secondo; le versioni precedenti lo ignorano).
- Un clic sull'icona dello schermo accanto al tuo nome apre le tue impostazioni di condivisione (per gli altri apre la loro condivisione, come prima).
- Pulsanti della home a sola icona, con le stesse icone e lo stesso colore dell'elenco (schermo, webcam, lavagna, trasferimenti, microfono, cuffie, ingranaggio) e il nome al passaggio del mouse; durante una condivisione l'icona dello schermo resta evidenziata; microfono e cuffie diventano rossi e barrati quando sono muti. Resta con il testo il pulsante Entra/Esci.
- Colonna di sinistra più stretta: da 250 a 140 pixel.

## 0.19.38
- Home più stretta, tutta in verticale: Connessione con Nome, IP VPN e Password uno sotto l'altro e sotto il pulsante Entra/Esci; Audio con «Silenzia microfono» e «Muta audio» uno sotto l'altro; i pulsanti Condividi schermo, Webcam, Lavagna, Trasferimenti in colonna. La colonna di sinistra passa da 420 a 250 pixel.
- Settaggi: pulsante con la sola icona dell'ingranaggio, in basso a sinistra.
- Lo stato in alto non indica più il numero di persone (solo «Connesso»).
- Le icone accanto ai nomi hanno tutte lo stesso colore (quello dell'icona dello schermo).

## 0.19.37
- Elenco «Nella stanza»: un clic sull'icona della webcam apre la finestra delle webcam; un clic sull'icona della lavagna apre (o raggiunge) la lavagna di quella persona.
- Lavagna: se ridotta a icona resta attiva. Chi l'ha avviata, con la X (dopo la conferma «Chiudere la lavagna per tutti?») la chiude e la cancella per tutti; un partecipante con la X semplicemente esce. Tolto il pulsante «Chiudi lavagna».

## 0.19.36
- Elenco «Nella stanza» rinnovato: tasto destro su un nome = menu con volume (solo per te) e «Silenzia». Sotto l'elenco non ci sono più la barra del volume e il pulsante muta.
- Accanto a ogni nome compaiono le icone di webcam accesa, lavagna aperta e schermo condiviso (con un suggerimento al passaggio del mouse); non c'è più il testo che descrive l'attività. L'icona del monitor di chi condivide è cliccabile e apre la visualizzazione: il pulsante «Guarda lo schermo» è stato tolto dalla home.
- Tolta la dicitura «host» dall'elenco e dalla descrizione della stanza (nella barra di stato: «Nella stanza: N persone»).
- Home: i quattro pulsanti rimasti (Condividi, Webcam, Lavagna, Trasferimenti) sono in una griglia 2×2.

## 0.19.35
- Icona dell'eseguibile: il file .ico è stato rigenerato nel formato più compatibile (bitmap classico per le misure fino a 128 pixel, PNG solo per 256), per essere letto da Esplora risorse. Se vedi ancora la vecchia icona, è la cache di Windows: copia l'exe in un'altra cartella o riavvia Esplora risorse.

## 0.19.34
- Nuova icona (logo Concilium): per l'eseguibile, per tutte le finestre (barra del titolo e barra delle applicazioni) e accanto all'orologio, dove resta grigia se non sei connesso e mostra un puntino verde (parli) o rosso (muto).
- Selfie di gruppo: quando qualcuno lo propone e la tua webcam è accesa arriva un avviso accanto all'orologio (rispetta «Qualcuno condivide schermo, webcam o lavagna»), la finestra webcam lampeggia e un clic sull'avviso la apre.
- Selfie di gruppo: la cartella di salvataggio si sceglie in Settaggi › Generale (card «Selfie di gruppo», insieme alla voce per rifiutarli). Se la cartella non è utilizzabile, il selfie va nella cartella temporanea.

## 0.19.33
- Condivisione schermo: tolta l'opzione dell'audio di una sola applicazione (o finestra), che faceva chiudere il programma. Restano «Nessuno» e «Tutto il sistema, senza le voci di Concilium». Tolto anche il log periodico dell'audio.
- Schermi piccoli o con scala alta: i testi di pulsanti e caselle si riducono per restare dentro (e tornano della misura normale se la finestra si allarga), anche se i pulsanti riempiono lo spazio; si riadattano al ridimensionamento e al cambio di monitor. La finestra principale non supera più lo schermo e, se è più piccola del disegno, scorre.
- Cambiando monitor (altra scala) la chat non perde più colori e grassetto: viene riscritta.
- «Invia file…» è passato dalla home alla finestra Trasferimenti (accanto ad Annulla e Svuota elenco).

## 0.19.32
- Con la tastiera giapponese (o altre lingue di input) non compare più l'errore «CultureNotFoundException»: era innocuo ma veniva segnalato.
- Volume del parlato più alto: ora 100 % corrisponde a un guadagno di base di 1,6× (i segnali di entrata/uscita e degli avvisi restano al livello di prima).
- Condivisione schermo, audio: la cattura (sia «tutto il PC» sia «una sola applicazione») ora avviene tutta su un thread dedicato con lettura a eventi, come nell'esempio di Microsoft, e il rilascio è sicuro. Nel log (%AppData%\Concilium\log.txt) ogni 10 secondi compare quanti KB di audio sono stati catturati e quanti con suono, per capire se Windows consegna l'audio.

## 0.19.31
- Corretto l'errore «Parameter is not valid» nella lavagna (ScaleTransform) quando la finestra è ridotta a icona e arrivano tratti: ora il disegno si ripristina al ritorno.
- Tutte le finestre si possono ridurre a icona (Settaggi, Condivisione, Trasferimenti, Impostazioni webcam avevano il pulsante disattivato) e hanno il loro pulsante nella barra delle applicazioni.
- Home più semplice: microfono, riproduzione, volumi e cancellazione del rumore sono passati in Settaggi › Audio («Dispositivi e volume»). In home restano solo «Silenzia microfono» e «Muta audio».

## 0.19.30
- Corretto l'errore «Parameter is not valid» nel disegno dei riquadri webcam: se un'immagine veniva liberata mentre si disegnava (cambio di risoluzione, persona uscita) il fotogramma viene saltato invece di generare l'errore.
- Nuovo: volume del segnale degli avvisi sullo schermo (messaggi, condivisioni, file) in Impostazioni › Notifiche, con prova al rilascio del cursore. Windows può aggiungere il proprio suono, che si regola nelle sue impostazioni.

## 0.19.29
- Corretto l'avviso del compilatore (CS0108) in WebcamForm.
- Selfie di gruppo: nuova voce nelle impostazioni (Permessi) «Rifiuta i selfie di gruppo delle webcam», spenta di default. Se accesa non arriva nessuna richiesta e la tua webcam non compare nell'immagine (chi rifiuta non blocca gli altri).
- Selfie di gruppo: massimo una richiesta ogni 5 minuti per persona (anche dagli altri, che vengono ignorati se insistono).

## 0.19.28
- Nuovo: **Selfie di gruppo** nella finestra Webcam. Chi preme per primo apre una finestra di 10 secondi: se tutti quelli con la webcam accesa premono «Partecipa», parte un conto alla rovescia di 3 secondi (numero sovrapposto a ogni riquadro) e poi viene scattata un'unica immagine con tutte le webcam (solo l'area dei riquadri, senza pulsanti né menu).
- L'immagine è salvata in Immagini\Concilium da chi ha premuto per primo e inviata a tutti i partecipanti come file (gli altri la accettano come ogni altro file). Se qualcuno non preme in tempo, il selfie è annullato.
- Rete: nuovo messaggio (tipo 9) per il selfie; le versioni precedenti lo ignorano.

## 0.19.27
- Lavagna: il pulsante «Pulisci tutto» (solo per chi ha avviato la lavagna, cancella il lavoro di tutti) ora si chiama «Svuota lavagna», per distinguerlo da «Cancella i miei» (cancella solo i tuoi tratti e le tue immagini)

## 0.19.26
- Chiusura con la X: dopo la decisione di chiudere, un eventuale annullamento arrivato da altre parti (finestre nascoste, eventi) viene ignorato, e il limite dei 5 secondi parte prima di tutto il resto

## 0.19.25
- Chiusura con la X: la domanda «Vuoi chiudere Concilium?» ora compare fuori dalla gestione della chiusura e il controllo delle persone in stanza ha un tempo massimo di mezzo secondo (due possibili cause di blocco dopo aver aperto e chiuso la finestra di condivisione); più voci nel diario `chiusura.txt`

## 0.19.24
- Settaggi: la pagina «Generale» (lingua, avvio, chiusura, permessi) ora è la prima e si apre per prima; nella pagina «Tasti» il muto con tasto globale (il più usato) sta in cima, poi push-to-talk e sussurro

## 0.19.23
- Corretto l'errore di compilazione della 1.18.22 (`AutoSizeMode` non esiste sulle caselle di spunta)

## 0.19.22
- Finestra dello spettatore: barra in basso a colonne che si adattano (testo di stato tagliato con «…» invece di sovrapporsi, pulsanti larghi quanto serve alla traduzione)
- Trasferimenti: elenco a tutta finestra con margini come le Impostazioni e barra dei pulsanti in basso a misura di traduzione
- Finestra webcam: pulsanti della barra a misura di traduzione, stessi margini delle altre finestre

## 0.19.21
- Lavagna: quando la barra degli strumenti va a capo (finestra stretta) etichetta, cursore e valore («Trasparenza penna», «0 %») restano insieme; lo stesso per strumenti, colori e sfondo

## 0.19.20
- Chiusura con la X resa a prova di blocco: se lo spegnimento (rete, audio, finestre) si blocca, dopo 5 secondi il programma termina comunque
- Cambio lingua: il riavvio non chiede più la conferma di chiusura
- Diario della chiusura in `%AppData%\Concilium\chiusura.txt` (motivo, passaggi lenti o in errore): se la X non risponde, questo file dice dove si ferma
- Bordo delle tendine: tolto il rilascio manuale della finestra, che poteva dare problemi alla chiusura

## 0.19.19
- «Condividi schermo» e «Impostazioni webcam» rifatte con lo stesso stile delle Impostazioni: riquadri con titolo, stessi spazi e caratteri, testi che vanno a capo da soli (le traduzioni lunghe non vengono più tagliate), finestra ridimensionabile con barra di scorrimento se è troppo bassa, rotella del mouse che scorre la pagina invece di cambiare le tendine

## 0.19.18
- Impostazioni: alcune righe avevano il carattere più piccolo delle altre. Causa: il controllo «adatta il testo alla larghezza» misurava le caselle prima che la finestra fosse impaginata (larghezze finte) e rimpiccioliva il carattere senza motivo, soprattutto nelle pagine non ancora aperte. Ora parte a finestra visibile e ignora le righe che si adattano da sole alla larghezza

## 0.19.17
- Lavagna: nuovo pulsante «Cancella i miei» per tutti (tratti e immagini aggiunti da te, con conferma). «Pulisci tutto» resta solo per chi ha avviato la lavagna
- Lavagna: il programma di chi ha avviato la lavagna ora rifiuta anche a livello di rete la cancellazione di tratti o immagini altrui da parte degli altri partecipanti

## 0.19.16
- Settaggi › Generale › Chiusura della finestra: «Riduci a icona invece di chiudere» (spento di default) e «Chiedi conferma prima di chiudere il programma» (acceso di default; la conferma non compare se non sei in stanza o sei da solo)
- Con «Riduci a icona» attivo si esce dal programma con il menu dell'icona vicino all'orologio («Chiudi Concilium»)
- La chiusura con la X ora completa sempre tutti i passaggi: un errore in uno (condivisione, file, spettatori…) non può più lasciare la finestra aperta

## 0.19.15
- Caselle a tendina: il bordo ora è sempre visibile (prima compariva solo passandoci sopra o aprendo la freccia); l'elenco di trasferimenti ha lo stesso bordo sottile delle altre liste
- Un clic su una zona vuota di una finestra toglie l'evidenziazione alla casella a tendina (o al pulsante di scelta tasto) rimasta selezionata

## 0.19.14
- Impostazioni › Lingua: le lingue tradotte hanno un asterisco e una nota che spiega che la traduzione è fatta da un'IA e può contenere errori in buona fede
- Build senza avvisi (precedenza di `switch`, membri nascosti in `TilePanel`, controlli di null, `stackalloc` fuori dal ciclo)

## 0.19.13
- Nuova lingua: **arabo** (standard moderno; interfaccia specchiata da destra a sinistra; cifre occidentali; plurali a 6 forme; «السبورة», «مشاركة الشاشة», «كاميرا الويب», «همس»)
- La scrittura cinese tradizionale non è inclusa: chi la usa vede l'inglese

## 0.19.12
- Nuova lingua: **cinese semplificato** (Cina continentale; carattere «Microsoft YaHei UI»; «共享屏幕», «白板», «摄像头», «房间», «悄悄话»; punteggiatura a larghezza piena)

## 0.19.11
- Nuova lingua: **hindi** (devanagari, carattere «Nirmala UI»; termini tecnici come in Windows e Teams: «वेबकैम», «व्हाइटबोर्ड», «स्क्रीन साझा करें», «रूम»)

## 0.19.10
- Nuova lingua: **giapponese** (stile di Windows/Teams, katakana con la lunga «ー» come Microsoft; carattere «Yu Gothic UI»)

## 0.19.9
- Nuova lingua: **indonesiano** («ruang», «papan tulis», «bagikan layar», «berkas», «kamera web», «bisikan»)

## 0.19.8
- Nuova lingua: **russo** («комната», «доска», «показ экрана», «шёпот»), con i plurali a quattro forme (1 файл, 2 файла, 5 файлов) e frasi costruite in modo che i nomi delle persone non vadano declinati

## 0.19.7
- Nuova lingua: **portoghese del Portogallo** («ecrã», «ficheiro», «partilhar», «rato», «definições», «a enviar»), distinta da versione brasiliana; Windows la sceglie da solo se la lingua è portoghese (Portogallo)

## 0.19.6
- Nuova lingua: **portoghese del Brasile** («tela», «arquivo», «quadro branco», «sala», «você»)

## 0.19.5
- Elenco «Nella stanza»: cliccando su una zona neutra della finestra (sfondo, riquadri, etichette) la persona selezionata si deseleziona. I clic su pulsanti, cursori, caselle di testo, chat ed elenco non la toccano, perché quei comandi lavorano proprio sulla persona selezionata

## 0.19.4
- Corretto: la finestra dei Settaggi diventava più grande a ogni apertura (la dimensione salvata veniva riscalata due volte con la scala di Windows superiore al 100 %). Ora si salva a 96 dpi; la dimensione salvata finora viene ignorata e si riparte da quella standard

## 0.19.3
- Corretto l'errore di compilazione delle versioni 1.18.0–1.18.2 («UiFont» e «TitleFont» non esistono): ora usano `Loc.UiFont` e `Loc.TitleFont`

## 0.19.2
- Nuova lingua: **francese** (forma di cortesia «vous», come Windows e Teams; «salle» per la stanza, «tableau blanc» per la lavagna)

## 0.19.1
- Nuova lingua: **spagnolo** (neutro internazionale, valido per Spagna e America Latina), selezionabile nei Settaggi → Generale → Lingua e usata in automatico se Windows è in spagnolo

## 0.19.0
- **Scelta della lingua** nei Settaggi → Generale → «Lingua»: «Automatica (come Windows)» (predefinita; se la lingua di Windows non è disponibile si usa l'inglese) oppure una lingua a scelta. Il cambio si applica riavviando Concilium (si riapre da solo). In questa versione: italiano e inglese; le altre lingue arrivano una per volta nelle versioni successive
- Tutti i testi del programma (finestre, pulsanti, messaggi, notifiche, errori) passano da un sistema di traduzione: ogni lingua è un file `Lang/<codice>.json` incorporato nel programma, quindi per aggiungere una lingua basta aggiungere il file (vedi `Lang/LEGGIMI.md`). Se in una lingua manca una frase si usa l'inglese
- Predisposti: plurali secondo le regole di ogni lingua (russo, arabo…), caratteri e font adatti (cinese, giapponese, hindi…), scrittura da destra a sinistra con finestre specchiate (arabo), titoli e pulsanti che si rimpiccioliscono di mezzo punto invece di tagliare il testo se una traduzione è lunga
- Riavvio per cambio lingua: la nuova copia aspetta che la precedente abbia liberato le porte di rete
- Messaggi tecnici di diagnostica (codec H.264, DXGI, audio per applicazione) ora in inglese nel file di log

## 0.18.0
- «Avanzate…» ora si chiama «Settaggi…» (pulsante in alto a destra nella finestra principale) ed è riorganizzata: elenco delle sezioni a sinistra (Audio, Tasti, Notifiche, Generale, Aspetto) e, a destra, riquadri con bordo e titolo che separano nettamente le cose diverse; ogni sezione ha una breve spiegazione
- Corretto il pulsante «Suono di prova» che compariva tagliato: ora i comandi si dispongono da soli in base al testo e al carattere di Windows
- Schermata principale ridisegnata: a sinistra stato, connessione (nome, IP, password in due righe), audio (microfono e riproduzione con volume e muto) e i sei comandi (schermo, webcam, lavagna, file…) in una griglia ordinata; a destra «Nella stanza» (elenco più grande, con volume della persona selezionata) e sotto la chat. Riquadri con titolo per separare le aree; la finestra si adatta quando la ridimensioni
- Invia in evidenza nella chat; righe dell'elenco più alte e centrate

## 0.17.0
- Impostazioni «Avanzate»: nuovo gruppo «Generale» con «Avvio con Windows» (non avviare / avvia senza entrare nella stanza / avvia ed entra nella stanza), «Consenti di dare il controllo remoto ad altri» (spento di default: finché è spento il pulsante in «Condividi schermo» è disattivato e un controllo in corso viene tolto) e «Ricevi i sussurri degli altri» (acceso di default)
- Nuovo gruppo «Notifiche»: suono di ingresso/uscita, avviso per i nuovi messaggi (con lampeggio nella barra delle applicazioni, solo se Concilium non è in primo piano), avviso quando qualcuno condivide schermo, webcam o lavagna, avviso quando ricevi un file
- La finestra «Avanzate» si può ridimensionare (ricorda la dimensione) e scorre con la rotellina quando il mouse è sopra la finestra
- Rimosso lo script di firma digitale

## 0.16.0
- Controllo remoto: Maiusc, Ctrl e Alt sinistri e destri sono distinti (Ctrl destro, Maiusc destro, Alt Gr…) e arrivano al PC condiviso come tasti separati; le scorciatoie vietate restano vietate con entrambi i lati

## 0.15.0
- Controllo remoto con appunti: chi controlla può copiare e incollare TESTO tra i due PC. Ctrl+C / Ctrl+X sul PC condiviso mandano il testo copiato a chi controlla (finisce nei suoi appunti); Ctrl+V da chi controlla manda prima il suo testo e poi incolla sul PC condiviso
- Funziona solo mentre c'è il controllo, solo per la persona scelta, solo testo fino a 64 kB; chi condivide può spegnerlo con la casella «Copia e incolla di testo tra i due PC» (compare anche nella conferma)

## 0.14.0
- Lavagna: pulsante «Salva…» (per tutti) con due scelte: «Come immagine (PNG)» a 1600 × 900 con sfondo, immagini e tratti (gli sfondi trasparenti diventano su bianco; con lo sfondo «Schermo condiviso» salva l'ultimo quadro visto) e «Come lavagna da riaprire», un file compresso con tutto il contenuto
- Chi ha avviato la lavagna ha «Apri lavagna…»: sostituisce il contenuto per tutti con quello del file (chiede conferma); file non validi o danneggiati vengono rifiutati senza toccare la lavagna

## 0.13.0
- Tasti globali di muto: in «Avanzate» → «Muto con tasto globale» scegli un tasto o una combinazione (es. Ctrl+Alt+M) per il muto del microfono e uno per il muto delle cuffie; funzionano anche quando Concilium è in background o ridotto nell'area di notifica
- Premono gli stessi pulsanti «muto» della finestra principale (l'icona e lo stato si aggiornano); se il tasto scelto è già usato da un altro programma lo segnala in chat

## 0.12.0
- Password di stanza: nuovo campo «Password» sotto l'IP (puntini al posto dei caratteri, facoltativa). Si salva da sola come nome e IP, ma protetta da Windows (DPAPI): nel file delle impostazioni non c'è in chiaro
- Con la password voce, chat, schermo, webcam, file e lavagna viaggiano cifrati e autenticati (AES-GCM, chiave ricavata dalla password, non viaggia mai in rete); chi ha una password diversa o nessuna non entra e non legge nulla, e viene segnalato in chat
- Tutti devono usare la stessa password; senza password tutto funziona come prima (e non parla con chi ce l'ha)

## 0.11.0
- Controllo remoto: nella finestra «Condividi schermo» c'è «Controllo remoto»: scegli UNA persona tra chi ti sta guardando, confermi (la risposta predefinita è No) e potrà usare mouse e tastiera del tuo PC
- Sicurezza: solo la persona scelta (se un altro prova, viene ignorato); solo dentro l'area condivisa (con una finestra condivisa, clic su altre finestre ignorati); tasto Windows, Alt+Tab, Alt+F4, Ctrl+Esc, tasti multimediali e simili bloccati; limite di frequenza degli eventi
- Chi condivide vede sempre una barra rossa in primo piano con «Revoca»; Ctrl+Alt+R toglie subito il controllo da qualsiasi programma; se muovi tu il mouse il controllo va in pausa per qualche secondo
- Il controllo termina da solo se chi controlla si scollega, la condivisione finisce o lui si ricollega; non si conserva mai tra una condivisione e l'altra; alla revoca tasti e pulsanti rimasti premuti vengono rilasciati
- Chi riceve il controllo vede un pulsante «Controllo attivo» (clic per mettere in pausa); mouse, rotella e tastiera vanno al PC di chi condivide
- Windows non permette di comandare finestre di programmi avviati come amministratore né la schermata di blocco/UAC

## 0.10.0
- Lavagna: immagini dal tuo PC. «Immagine…» (png, jpg, bmp, gif) la mette al centro e la condivide con tutti; viene ridotta (max 1600 px, circa 4 MB)
- Con lo strumento «Muovi» selezioni un'immagine e la sposti (trascinandola), ridimensioni (angoli, mantiene le proporzioni) e ruoti (pallino sopra, con scatti ogni 15°). Le modifiche si vedono in tempo reale agli altri
- «Elimina immagine» o tasto Canc la rimuovono; chi può scrivere può modificare qualsiasi immagine. Le immagini stanno sotto i tratti, così ci si scrive sopra. Chi entra dopo le trova già. Limite: 30 immagini
- «Pulisci tutto» toglie anche le immagini

## 0.9.2
- Annotazione: con Esc (valido da qualsiasi programma) esci subito dalla modalità «Disegna» e torni a usare il PC; per tornare a disegnare Ctrl+Alt+D o il pulsante «Disegna». Cambio di modalità reso più affidabile (la barra resta sempre sopra lo strato)

## 0.9.1
- Lavagna con sfondo «Schermo condiviso»: chi condivide ora ha «Annota il tuo schermo». Sul suo schermo compare uno strato trasparente su cui disegna con penna, colori, spessori, trasparenze e gomma, quindi può evidenziare quello che sta mostrando
- «Disegna» / «Usa il PC» (o Ctrl+Alt+D) alternano disegno e uso normale del PC (i clic attraversano lo strato); «Fine annotazione» torna alla lavagna
- Strato e barra degli strumenti non compaiono nella condivisione (Windows 10 2004 o successivo): gli altri vedono i tratti dalla propria lavagna, senza doppioni
- Funziona con la condivisione di un monitor e di una finestra (lo strato segue la finestra)

## 0.9.0
- Lavagna: avviso chiaro quando non puoi scrivere (striscia rossa «Sola lettura…» sempre visibile, messaggio se provi a disegnare, avviso quando ti tolgono o ti danno il permesso)
- Lavagna: nuovo sfondo «Schermo condiviso»: chi la ha avviata sceglie questo sfondo e condivide lo schermo, gli altri vedono lo schermo dentro la lavagna e ci disegnano sopra (con i permessi di lettura/scrittura della lavagna e quelli della condivisione). La trasparenza regola l'opacità dello schermo

## 0.8.0
- Lavagna condivisa (primo step): «Lavagna…» la avvia, oppure ti collega a quella già aperta; una sola per la stanza, in una finestra a parte
- Penna con colori (palette + «Altro…»), spessore e trasparenza; gomma (toglie il tratto toccato); «Annulla» (Ctrl+Z) per il tuo ultimo tratto
- Sfondo modificabile in corso d'uso da chi l'ha avviata: tinta unita, righe, quadretti, esagoni, con colore e trasparenza
- Chi ha avviato la lavagna decide con «Permessi…» chi può vederla e chi può scriverci (modificabile in qualsiasi momento); «Pulisci tutto» e «Chiudi lavagna» sono suoi
- Chi entra dopo trova già tutto disegnato. Chiudendo la finestra il proprietario la nasconde (la lavagna resta aperta), un partecipante esce
- Accanto al nome compare «· lavagna aperta» / «· lavagna tua»; arriva un avviso quando qualcuno la apre

## 0.7.2
- Rimossa la scelta della dimensione dell'interfaccia (su Windows 10 sballava il disposizione dei pulsanti): restano le dimensioni standard

## 0.7.1
- Corretto un errore sul PC di chi guarda la webcam (argomento fuori intervallo) quando cambia la risoluzione dell'immagine

## 0.7.0
- Impostazioni webcam: si aprono sempre sopra la finestra delle webcam anche con «Sempre in primo piano»
- Webcam: chiudendo la finestra delle webcam la camera si spegne e smette di trasmettere (così non resta accesa a tua insaputa)
- Sussurro: seleziona una persona nell'elenco e tieni premuto il tasto scelto (Avanzate → Tasti): la tua voce arriva solo a lei; nell'elenco compare «sussurri a…» / «ti sussurra»
- Push-to-talk: in Avanzate scegli un tasto (anche solo Ctrl, Alt, ecc.) e una coda dopo il rilascio; funziona anche con Concilium in background. Con il push-to-talk attivo la soglia voce non conta
- Aspetto: tema Automatico (come Windows) / Chiaro / Scuro (Avanzate → Aspetto); nuovi colori, pulsanti piatti e barra del titolo scura
- Compatibilità: il sussurro usa un nuovo tipo di pacchetto, chi ha versioni precedenti non lo sente

## 0.6.0
- Webcam: una finestra unica con i riquadri di tutte le persone nella stanza (anche il tuo), ridimensionabile e con «Sempre in primo piano»
- Quando qualcuno accende la webcam compare «· webcam accesa» accanto al suo nome, una riga in chat e un avviso vicino all'orologio
- «Anteprima» per vederti prima di trasmettere, «Trasmetti» per andare in onda; specchio solo per te; doppio clic su un riquadro per ingrandirlo
- Impostazioni webcam: scelta del dispositivo e del formato, qualità Leggera/Media/Alta/Automatica (modificabile in corso d'uso;
  l'automatica parte dal massimo e scende da sola se chi guarda non regge), sfondo sfocato semplice, scelta di chi può vederti
- Video H.264 inviato solo a chi guarda: senza spettatori non si codifica e non si invia nulla
- Trasferimento file più sicuro: avviso e conferma predefinita su «No» per programmi e script, file marcati come «scaricati» (Windows SmartScreen),
  rifiutati nomi riservati di Windows e trucchi con caratteri di inversione del testo

## 0.5.0
- Trasferimento di file e cartelle tra PC: «Invia file…» oppure trascina file/cartelle sul nome di una persona;
  senza persona selezionata, «Invia file…» può inviare a tutta la stanza
- Chi riceve vede la richiesta, accetta o rifiuta e sceglie la cartella dove salvare (la ricorda)
- Finestra «Trasferimenti…» con avanzamento, velocità, tempo residuo e Annulla; nessun limite di dimensione
- Ogni file è verificato (SHA-256): se arriva danneggiato viene scartato; i file con lo stesso nome non vengono sovrascritti
- Usa la porta TCP 47803 (come per lo schermo, il firewall deve consentire Concilium)

## 0.4.1
- Frame rate più stabile quando la finestra di Concilium è coperta da altre (es. guardi un video): attesa precisa a più alta risoluzione e Windows non rallenta più il programma
- La finestra principale si può ridimensionare e ingrandire (chat ed elenco si allargano)

## 0.4.0
- Cattura dello schermo molto più veloce con Desktop Duplication (usa la scheda video): fino a 60 fps reali e meno CPU;
  se non è disponibile si torna in automatico alla cattura precedente
- Condivisione di una singola finestra o applicazione (anche se coperta da altre finestre; non se ridotta a icona),
  con audio della sola finestra; se la finestra cambia dimensione l'immagine resta proporzionata con bordi neri
- Il cursore del mouse compare nella finestra condivisa solo quando è sopra di essa

## 0.3.3
- Quando la condivisione finisce, la finestra di chi guarda mostra «condivisione terminata» e si chiude da sola dopo 5 secondi (prima restava ferma sull'ultimo quadro)
- Statistiche più chiare per chi condivide: tempi di cattura, conversione e codifica (e ogni 5 s nel diario)
- Temporizzazione più precisa del ciclo di cattura; scalatura dell'immagine solo quando serve

## 0.3.2
- Corretto: la condivisione si interrompeva subito e chi guardava vedeva nero (il codificatore veniva usato da un thread diverso da quello che lo aveva creato)

## 0.3.1
- Corretto: la condivisione non partiva (errore all'avvio del codificatore H.264)

## 0.3.0
- Condivisione dello schermo (video H.264 di Windows, nessun componente da installare):
  scelta del monitor, della risoluzione, dei fotogrammi/s e della qualità; audio opzionale
  (tutto il sistema senza le voci di Concilium, oppure una sola applicazione); cursore attivabile o meno
- Chi condivide sceglie chi può vedere (anche cambiando durante la condivisione); chi non è autorizzato non vede nemmeno l'annuncio
- Barra rossa «stai condividendo» con pulsante Ferma, scorciatoia Ctrl+Alt+S per fermare/aprire
- Una finestra di visione per ogni condivisione: volume e muto propri, zoom con rotella, schermo intero (F11 / doppio clic), statistiche
- Se nessuno guarda, non si cattura e non si invia nulla
- Diario in %AppData%\Concilium\log.txt (utile per capire eventuali problemi)
- In arrivo: condivisione di una singola finestra/applicazione

## 0.2.1
- Corretto: su reti VPN grandi (es. Radmin VPN, indirizzi 26.x.x.x) due PC non si trovavano e ognuno restava nella propria stanza.
  La ricerca ora usa anche il broadcast sulla rete della VPN. Serve la stessa versione su tutti i PC.

## 0.2.0
- Nome utente scelto e salvato dall'utente (non più il nome del PC)
- Impostazioni avanzate: soglia voce, intensità cancellazione rumore, qualità audio inviato, indicatore livello microfono,
  volume dei segnali acustici, suono di prova
- Volume e muto per singola persona
- Numero di versione nell'applicazione

## 0.1.0 (versioni precedenti, non numerate)
- Stanza vocale senza server con host automatico, cancellazione rumore, chat di stanza e privata,
  elenco partecipanti con indicatore di chi parla, suoni di ingresso/uscita, ping, icona vicino all'orologio
