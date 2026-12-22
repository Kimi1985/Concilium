# Concilium — Security notice

**English first. Italian version below ("Versione italiana").**

This text uses simple, short sentences (ASD-STE100 style). It is not legal advice.

## 1. Scope

- Concilium is a peer-to-peer voice-room program for Windows.
- Concilium has no central server. Each PC talks directly to the other PCs.
- Concilium is made for a **trusted LAN or a trusted VPN**.
- Concilium is **not made for the open Internet**. Do not forward its ports on a router.
- Nobody has audited the code. Nobody has done fuzzing or penetration tests.
- Use Concilium with people you know.

## 2. What Concilium protects

| Room type | Voice | Chat | Files | Screen, webcam | Remote control, whiteboard |
|---|---|---|---|---|---|
| With password | Encrypted | Encrypted | Encrypted | Encrypted | Encrypted |
| Without password | **Clear** | **Clear** | **Clear** | **Clear** | **Clear** |

- Password rooms use a key made from the password with PBKDF2 (150,000 rounds).
- Password rooms use AES-GCM for the UDP packets and for the TCP links.
- Rooms without password send all data in clear. Anyone on the network can read it.
- Concilium does not give forward secrecy. A person who records the traffic and learns the password later can decrypt the recorded traffic.

## 3. List of known risks

Each risk has an ID, the impact, and what you can do.

### 3.1 Network and room

| ID | Risk | Impact | What you can do |
|---|---|---|---|
| N-01 | Room without password | Anyone on the network can listen, read and join. | Set a password. |
| N-02 | Weak password | A person who records the traffic can guess the password offline. A short check value in the room announcement helps the guess. | Use a long password with many words. |
| N-03 | Shared password | All members use the same key. Any member can pretend to be another member. | Share the password only with trusted people. Change it when a person leaves. |
| N-04 | No identity check | Names are free text. The name does not prove who the person is. Concilium identifies a person by the network address. | Check a person by another channel (for example, a voice call). |
| N-05 | Public announcements | Room names, member names and room lists are sent in broadcast, in clear. All PCs on the local network can see them. | Do not put secrets in room names or user names. |
| N-06 | Spoofed network address | On a bad network, an attacker can fake an address. | Use a trusted network. Use a VPN that checks its clients. |
| N-07 | Traffic analysis | An observer can see who talks to whom, when and how much, also in encrypted rooms. | Use a trusted network. |
| N-08 | No forward secrecy | See section 2. | Change the password often. |
| N-09 | Port exposure | Open ports let remote attackers try to connect. | Do not forward the ports. Keep the firewall rule for private networks only. |

Ports used by Concilium (default values):

| Port | Protocol | Use |
|---|---|---|
| 47800 | UDP | Room traffic (voice, chat, control). |
| 47801 | UDP | Room search (broadcast). |
| 47803 | UDP | Room directory. |
| 47803 | TCP | File transfer. |
| 47802, 47804 | TCP | Screen and webcam streams. The program can choose other ports. |
| 47805 | TCP | Shared whiteboard and annotations. The program can choose other ports. |

### 3.2 Availability

| ID | Risk | Impact | What you can do |
|---|---|---|---|
| A-01 | Packet flood | A member or an attacker can send many packets. Your session slows down or stops. | Remove the sender from the network. Use a trusted network. |
| A-02 | Chat flood | A member can send many messages. Concilium limits the rate, but the limit is not a full protection. | Leave the room if the flood continues. |
| A-03 | Stream limit | One stream accepts a maximum of 10 viewers. | Share with fewer people. |
| A-04 | Crash on bad data | A bad packet can cause an error or a crash in a program that has a bug. | Keep Concilium up to date. Use the latest version. |

### 3.3 Screen, webcam and sound

| ID | Risk | Impact | What you can do |
|---|---|---|---|
| S-01 | Screen share shows secrets | Viewers see passwords, messages and private files on your screen. | Share one window or one area. Close private programs first. |
| S-02 | Recording by a viewer | A viewer can record your screen, your webcam or your voice with another program. Concilium cannot stop this. | Share only with trusted people. |
| S-03 | Webcam | Viewers see your room and your face. | Choose the viewers. Cover the camera when it is not in use. |
| S-04 | System sound | The "whole system" sound mode sends all PC sounds, not only one program. | Use it only when necessary. |
| S-05 | Annotations | A viewer with permission can draw on your screen. | Give the permission only to trusted people. Remove it when it is not needed. |

### 3.4 Remote control

| ID | Risk | Impact | What you can do |
|---|---|---|---|
| R-01 | Mouse and keyboard control | The controlling person can do what you can do on your PC. This includes deleting files, sending messages and starting programs. | Grant control only to trusted people. Watch the screen. Stop the control at any time. |
| R-02 | Clipboard exchange | If you allow copy and paste of text, the other PC can read or write your clipboard text. | Keep this option off unless it is necessary. |
| R-03 | Control grant to others | The option "Allow giving remote control to others" lets a controlling person pass the control on. This option is off by default. | Keep the option off. |
| R-04 | Forgotten control | A control session left open can be used later. | End the control when the work is done. |

### 3.5 File transfer

| ID | Risk | Impact | What you can do |
|---|---|---|---|
| F-01 | Malware | A sent file can contain a virus or a script. Concilium does not scan files. | Accept files only from trusted people. Scan files with your security program. |
| F-02 | Dangerous file types | Programs, scripts, shortcuts, disk images and Office files with macros can run code. Concilium shows a warning before it accepts them. The warning list is not complete. | Read the warning. Do not open files you do not expect. |
| F-03 | Misleading file names | A name can hide the real file type. Concilium refuses names with control characters, reversed-text characters, reserved Windows names and path tricks. Other tricks can exist. | Check the real file type before you open a file. |
| F-04 | Disk space | A sender can offer a large number of files or a large size. The receiver must accept first. Concilium limits the file count to 20,000. | Refuse offers that you do not expect. Keep free disk space. |
| F-05 | Files stay on disk | Received files stay in the receive folder. Other users of the PC can read them. | Delete files that you do not need. Choose a private folder. |
| F-06 | Group selfie and images | Group selfies are saved in the receive folder. | Delete them when you do not need them. |

### 3.6 Data on your PC

| ID | Risk | Impact | What you can do |
|---|---|---|---|
| D-01 | Settings file | The file `%AppData%\Concilium\settings.json` keeps your settings. | Protect your Windows account. |
| D-02 | Log files | In this version Concilium does not write log files. Log files from older versions can stay in `%AppData%\Concilium`. They can contain names, network addresses and error text. | Delete old log files. Do not share them without a check. |
| D-03 | Remembered passwords | Concilium keeps the room password in the settings file, protected by Windows (DPAPI) for your Windows account. A person who uses your Windows account can read it. | Lock your PC. Use a Windows account with a password. |
| D-04 | Chat history | Chat messages are kept in memory only while the program runs (maximum 500 messages in a view). | Close Concilium to clear them. |

### 3.7 Software supply chain

| ID | Risk | Impact | What you can do |
|---|---|---|---|
| P-01 | No code signing | Windows can show a warning. A fake copy of Concilium can look like the real one. | Download Concilium only from the official release channel. |
| P-02 | No automatic update | You do not get security fixes by default. | Check each new release. Install it. |
| P-03 | Third-party libraries | NAudio, Concentus (Opus) and .NET can have their own bugs. | Keep the .NET runtime and Concilium up to date. See `THIRD-PARTY-NOTICES.md`. |
| P-04 | AI-assisted code | The code was written with AI tools. It can contain errors that a human review did not find. | Treat the program as not audited. |

## 4. Good practice

1. Use a long password for each room.
2. Use Concilium only on a trusted LAN or VPN.
3. Do not forward ports on the router.
4. Keep Windows, .NET and Concilium up to date.
5. Share one window, not the full screen, when you can.
6. Give remote control and annotation permission only to trusted people.
7. Accept files only from people you know. Scan them.
8. Do not put secrets in room names, user names or chat in a room without a password.

## 5. Limits of this notice

- This list is not complete. New risks can exist.
- Screen, webcam, sound, file, whiteboard and remote-control links of a password room use the room key.
- Concilium has no warranty. See the disclaimer in `README.md` and in the program ("Informazioni" page in the settings).

## 6. How to report a problem

- Do not publish details of a security problem before the authors (Danilo De Simone, Dino Apicella) can fix it.
- Use the contact channel published with each release.
- Say: the version, the steps to repeat the problem, and the effect.

---

# Concilium — Informativa sulla sicurezza

## Versione italiana

Questo testo usa frasi semplici e brevi (stile ASD-STE100). Non è una consulenza legale.

## 1. Ambito

- Concilium è un programma per Windows per stanze vocali tra pari (peer-to-peer).
- Concilium non ha un server centrale. Ogni PC parla direttamente con gli altri PC.
- Concilium è fatto per una **LAN fidata o una VPN fidata**.
- Concilium **non è fatto per Internet aperta**. Non inoltrare le sue porte sul router.
- Nessuno ha verificato il codice con un audit. Nessuno ha fatto fuzzing o penetration test.
- Usa Concilium con persone che conosci.

## 2. Che cosa protegge Concilium

| Tipo di stanza | Voce | Chat | File | Schermo, webcam | Controllo remoto, lavagna |
|---|---|---|---|---|---|
| Con password | Cifrata | Cifrata | Cifrati | Cifrati | Cifrati |
| Senza password | **In chiaro** | **In chiaro** | **In chiaro** | **In chiaro** | **In chiaro** |

- Le stanze con password usano una chiave ricavata dalla password con PBKDF2 (150.000 cicli).
- Le stanze con password usano AES-GCM per i pacchetti UDP e per i collegamenti TCP.
- Le stanze senza password mandano tutti i dati in chiaro. Chiunque nella rete li può leggere.
- Concilium non offre forward secrecy. Chi registra il traffico e scopre la password dopo può decifrare il traffico registrato.

## 3. Elenco dei rischi noti

Ogni rischio ha un ID, l'impatto e che cosa puoi fare.

### 3.1 Rete e stanza

| ID | Rischio | Impatto | Che cosa puoi fare |
|---|---|---|---|
| N-01 | Stanza senza password | Chiunque nella rete può ascoltare, leggere ed entrare. | Imposta una password. |
| N-02 | Password debole | Chi registra il traffico può indovinare la password offline. Un breve valore di controllo nell'annuncio della stanza aiuta il tentativo. | Usa una password lunga, con più parole. |
| N-03 | Password condivisa | Tutti i membri usano la stessa chiave. Ogni membro può fingersi un altro membro. | Dai la password solo a persone fidate. Cambiala quando una persona esce. |
| N-04 | Nessun controllo dell'identità | I nomi sono testo libero. Il nome non prova chi è la persona. Concilium riconosce una persona dall'indirizzo di rete. | Verifica la persona con un altro canale (per esempio una telefonata). |
| N-05 | Annunci pubblici | Nomi di stanze, nomi dei membri ed elenchi delle stanze viaggiano in broadcast, in chiaro. Tutti i PC della rete locale li vedono. | Non scrivere segreti nei nomi delle stanze o degli utenti. |
| N-06 | Indirizzo di rete falsificato | In una rete ostile, un attaccante può falsificare un indirizzo. | Usa una rete fidata. Usa una VPN che controlla i suoi client. |
| N-07 | Analisi del traffico | Un osservatore vede chi parla con chi, quando e quanto, anche nelle stanze cifrate. | Usa una rete fidata. |
| N-08 | Niente forward secrecy | Vedi sezione 2. | Cambia spesso la password. |
| N-09 | Porte esposte | Le porte aperte permettono a un attaccante remoto di provare a collegarsi. | Non inoltrare le porte. Tieni la regola del firewall solo per le reti private. |

Porte usate da Concilium (valori di partenza):

| Porta | Protocollo | Uso |
|---|---|---|
| 47800 | UDP | Traffico della stanza (voce, chat, controlli). |
| 47801 | UDP | Ricerca delle stanze (broadcast). |
| 47803 | UDP | Elenco delle stanze. |
| 47803 | TCP | Trasferimento file. |
| 47802, 47804 | TCP | Flussi di schermo e webcam. Il programma può scegliere altre porte. |
| 47805 | TCP | Lavagna condivisa e annotazioni. Il programma può scegliere altre porte. |

### 3.2 Disponibilità

| ID | Rischio | Impatto | Che cosa puoi fare |
|---|---|---|---|
| A-01 | Inondazione di pacchetti | Un membro o un attaccante può mandare molti pacchetti. La tua sessione rallenta o si ferma. | Isola chi invia dalla rete. Usa una rete fidata. |
| A-02 | Inondazione in chat | Un membro può mandare molti messaggi. Concilium limita la frequenza, ma il limite non è una protezione completa. | Esci dalla stanza se l'inondazione continua. |
| A-03 | Limite dei flussi | Un flusso accetta al massimo 10 spettatori. | Condividi con meno persone. |
| A-04 | Crash con dati errati | Un pacchetto errato può causare un errore o un crash in un programma che ha un bug. | Tieni Concilium aggiornato. Usa l'ultima versione. |

### 3.3 Schermo, webcam e suono

| ID | Rischio | Impatto | Che cosa puoi fare |
|---|---|---|---|
| S-01 | La condivisione mostra segreti | Chi guarda vede password, messaggi e file privati sul tuo schermo. | Condividi una finestra o un'area. Chiudi prima i programmi privati. |
| S-02 | Registrazione da parte di chi guarda | Chi guarda può registrare schermo, webcam o voce con un altro programma. Concilium non lo può impedire. | Condividi solo con persone fidate. |
| S-03 | Webcam | Chi guarda vede la tua stanza e il tuo viso. | Scegli chi può guardare. Copri la camera quando non serve. |
| S-04 | Suono di sistema | La modalità «Tutto il sistema» manda tutti i suoni del PC, non solo di un programma. | Usala solo se serve. |
| S-05 | Annotazioni | Chi guarda e ha il permesso può disegnare sul tuo schermo. | Dai il permesso solo a persone fidate. Toglilo quando non serve. |

### 3.4 Controllo remoto

| ID | Rischio | Impatto | Che cosa puoi fare |
|---|---|---|---|
| R-01 | Controllo di mouse e tastiera | Chi controlla può fare ciò che fai tu sul tuo PC. Può cancellare file, inviare messaggi e avviare programmi. | Concedi il controllo solo a persone fidate. Guarda lo schermo. Ferma il controllo in ogni momento. |
| R-02 | Scambio degli appunti | Se permetti copia e incolla di testo, l'altro PC può leggere o scrivere il testo dei tuoi appunti. | Tieni spenta l'opzione se non serve. |
| R-03 | Controllo passato ad altri | L'opzione «Consenti di dare il controllo remoto ad altri» permette a chi controlla di passare il controllo. L'opzione è spenta di default. | Tieni l'opzione spenta. |
| R-04 | Controllo dimenticato | Una sessione di controllo lasciata aperta può essere usata dopo. | Chiudi il controllo quando il lavoro è finito. |

### 3.5 Trasferimento di file

| ID | Rischio | Impatto | Che cosa puoi fare |
|---|---|---|---|
| F-01 | Malware | Un file inviato può contenere un virus o uno script. Concilium non analizza i file. | Accetta file solo da persone fidate. Analizzali con il tuo antivirus. |
| F-02 | Tipi di file pericolosi | Programmi, script, collegamenti, immagini disco e file Office con macro possono eseguire codice. Concilium mostra un avviso prima di accettarli. L'elenco degli avvisi non è completo. | Leggi l'avviso. Non aprire file che non aspetti. |
| F-03 | Nomi di file ingannevoli | Un nome può nascondere il vero tipo di file. Concilium rifiuta nomi con caratteri di controllo, caratteri di testo invertito, nomi riservati di Windows e trucchi sui percorsi. Possono esistere altri trucchi. | Controlla il vero tipo di file prima di aprirlo. |
| F-04 | Spazio su disco | Chi invia può proporre molti file o una grande dimensione. Chi riceve deve prima accettare. Concilium limita i file a 20.000. | Rifiuta le proposte che non aspetti. Tieni spazio libero sul disco. |
| F-05 | I file restano sul disco | I file ricevuti restano nella cartella di ricezione. Altri utenti del PC li possono leggere. | Cancella i file che non servono. Scegli una cartella privata. |
| F-06 | Selfie di gruppo e immagini | I selfie di gruppo sono salvati nella cartella di ricezione. | Cancellali quando non servono. |

### 3.6 Dati sul tuo PC

| ID | Rischio | Impatto | Che cosa puoi fare |
|---|---|---|---|
| D-01 | File dei settaggi | Il file `%AppData%\Concilium\settings.json` contiene i tuoi settaggi. | Proteggi il tuo account Windows. |
| D-02 | File di registro | In questa versione Concilium non scrive file di registro. I registri di versioni più vecchie possono restare in `%AppData%\Concilium`. Possono contenere nomi, indirizzi di rete e testo di errore. | Cancella i vecchi registri. Non condividerli senza controllarli. |
| D-03 | Password ricordate | Concilium tiene la password della stanza nel file dei settaggi, protetta da Windows (DPAPI) per il tuo account Windows. Chi usa il tuo account Windows la può leggere. | Blocca il PC. Usa un account Windows con password. |
| D-04 | Cronologia della chat | I messaggi restano in memoria solo mentre il programma è in esecuzione (al massimo 500 messaggi per vista). | Chiudi Concilium per cancellarli. |

### 3.7 Filiera del software

| ID | Rischio | Impatto | Che cosa puoi fare |
|---|---|---|---|
| P-01 | Codice non firmato | Windows può mostrare un avviso. Una copia falsa di Concilium può sembrare quella vera. | Scarica Concilium solo dal canale ufficiale delle versioni. |
| P-02 | Nessun aggiornamento automatico | Non ricevi le correzioni di sicurezza in automatico. | Controlla ogni nuova versione. Installala. |
| P-03 | Librerie di terzi | NAudio, Concentus (Opus) e .NET possono avere propri bug. | Tieni aggiornati il runtime .NET e Concilium. Vedi `THIRD-PARTY-NOTICES.md`. |
| P-04 | Codice scritto con l'IA | Il codice è stato scritto con strumenti di IA. Può contenere errori che una revisione umana non ha trovato. | Considera il programma non verificato. |

## 4. Buone pratiche

1. Usa una password lunga per ogni stanza.
2. Usa Concilium solo su una LAN o una VPN fidata.
3. Non inoltrare le porte sul router.
4. Tieni aggiornati Windows, .NET e Concilium.
5. Condividi una finestra, non lo schermo intero, quando puoi.
6. Dai il controllo remoto e il permesso di annotare solo a persone fidate.
7. Accetta file solo da persone che conosci. Analizzali.
8. Non scrivere segreti in nomi di stanze, nomi utente o chat di una stanza senza password.

## 5. Limiti di questa informativa

- Questo elenco non è completo. Possono esistere nuovi rischi.
- I collegamenti di schermo, webcam, suono, file, lavagna e controllo remoto di una stanza con password usano la chiave della stanza.
- Concilium non ha alcuna garanzia. Vedi l'esclusione di responsabilità in `README.md` e nel programma (pagina «Informazioni» nei settaggi).

## 6. Come segnalare un problema

- Non pubblicare i dettagli di un problema di sicurezza prima che gli autori (Danilo De Simone, Dino Apicella) lo correggano.
- Usa il canale di contatto pubblicato con ogni versione.
- Indica: la versione, i passi per ripetere il problema e l'effetto.
