# Concilium

**Serverless voice rooms for your trusted network.**

*Developed with the help of AI.*  
Copyright (C) 2026 Danilo De Simone, Dino Apicella.

Concilium is a small Windows program. It gives you voice, chat, screen sharing, webcam, remote control,
a shared whiteboard and file transfer. It works peer to peer. It has no central server and no account.

> **English first. Italian version below ("Versione italiana").**
> This text uses simple, short sentences (ASD-STE100 style).

[Features](#features) · [Requirements](#requirements) · [Install](#install-and-start) · [How it works](#how-it-works) ·
[Security](#security) · [License](#license) · [AI statement](#statement-on-artificial-intelligence) ·
[Disclaimer](#disclaimer-of-liability) · [Versione italiana](#versione-italiana)

---

## Features

- **Voice rooms.** Talk with many people in one room. Opus codec, 48 kHz, 20 ms frames.
- **Push-to-talk and whisper.** Hold a key to talk. Hold another key to talk to one person only.
- **Noise cancellation.** Remove background noise from your microphone.
- **Chat.** Room chat and private chats. Two looks: modern bubbles or classic lines with the time.
- **Dice.** Role-playing dice in the chat (for example `/2d6`, `/1d8+1`, `/4d6 max 3`). Off by default.
- **Votes and polls.** Call a yes/no vote or start a poll. Each lasts 1 minute.
- **Group selfie.** Take one picture with all the webcams. It is saved in the receive folder.
- **Screen sharing.** Share a full screen, one window or one area. Video uses H.264. You can add system sound.
- **Webcam.** Share your webcam. Choose who sees it. Simple background blur.
- **Remote control.** Let a person use your mouse and keyboard. You can stop it at any time.
- **Annotations and pointer.** Draw on the shared screen. Show the mouse pointer. Give permission to others.
- **Shared whiteboard.** Draw together. Save the board as an image or as a `.ccum` file. Open it later.
- **File transfer.** Send files and folders directly to one person. The receiver must accept.
- **Notifications.** Sounds, tab marks and pop-ups. You choose what to see.
- **Themes.** Automatic (as Windows), light or dark.
- **11 languages.** Italian, English, Spanish, French, Portuguese (Brazil and Portugal), Russian, Arabic, Hindi,
  Indonesian, Japanese, Chinese (Simplified). The translations are made by an AI and can contain errors.
- **One file.** `Concilium.exe` is self-contained. You do not need to install .NET.

https://media0.giphy.com/media/v1.Y2lkPTc5MGI3NjExcmF2dW4zMzgyeXlxcmU4OWJvaTlhaGk0MGVwbjd6emwxNDQ2em45aiZlcD12MV9pbnRlcm5hbF9naWZfYnlfaWQmY3Q9Zw/aUxL9tCArc1JAt3viz/giphy.gif

<p align="center">
  <img src="https://media0.giphy.com/media/v1.Y2lkPTc5MGI3NjExcmF2dW4zMzgyeXlxcmU4OWJvaTlhaGk0MGVwbjd6emwxNDQ2em45aiZlcD12MV9pbnRlcm5hbF9naWZfYnlfaWQmY3Q9Zw/aUxL9tCArc1JAt3viz/giphy.gif" width="800" alt="Example Demo">
</p>

## Requirements

| Item | Value |
|---|---|
| Operating system | Windows 10 or Windows 11, 64-bit |
| Network | A trusted LAN or a trusted VPN |
| Audio | A microphone and speakers or headphones |
| Video encoding | A Windows H.264 encoder (Windows includes one) |

To build Concilium you also need the **.NET 8 SDK**.

## Install and start

1. Get `Concilium.exe` from a trusted source.
2. Put it in a folder. You do not need an installer.
3. Start it. If Windows shows a firewall question, allow **private networks** only.
4. Type your name. Create a room or join one from the list.

The program has no code signature. Windows can show a SmartScreen warning.
Read [Security](#security) first.

## Build from source

1. Install the .NET 8 SDK for Windows.
2. Open a command prompt in the project folder.
3. Run `build.bat`.
4. Take the file `dist\Concilium.exe`. Do not use the files in `bin\`.

`build.bat` runs `dotnet publish` with these options: Release, `win-x64`, self-contained, single file.
To build without `build.bat`, run this command in the project folder:

```
dotnet publish Concilium.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o dist
```

The result is `dist\Concilium.exe`.

## How it works

### Rooms and discovery

- A room is a name (maximum 32 characters). A room can have a password.
- A PC that starts Concilium sends a short greeting in broadcast on the local network (UDP 47801).
- The PCs in the same room answer. Each PC then knows the other members.
- A room directory (UDP 47803) shows the rooms that are active.
- Every PC sends its audio and chat to the other members directly. There is no relay.
- A person is identified by the network address of the PC. The name is only a label.

### Voice

1. The microphone is read in blocks of 20 ms at 48 kHz, mono.
2. Optional noise cancellation cleans the signal.
3. The Opus encoder compresses the audio (default 32 kbit/s, voice mode). You can change the quality.
4. The program sends the packet by UDP (port 47800) to each member.
5. The receiver decodes each voice, mixes all voices and plays them.
6. A threshold or the push-to-talk key decides when you transmit.

### Encryption

- With a password, Concilium derives a key from the password and the room name (PBKDF2, 150,000 rounds).
- UDP packets and TCP links use AES-GCM with that key. The packet header is authenticated.
- Without a password, nothing is encrypted.
- See [Security](#security) and `SECURITY.md` for all limits.

### Chat

- Messages go to all members of the room, or to one person in a private chat.
- The chat view keeps up to 500 messages in memory. Concilium does not save them to disk.
- A rate limit stops chat floods.
- Dice, votes and polls use special chat messages. An old version of Concilium does not show them.

### Screen sharing, webcam and remote control

- When you share, your PC starts a small stream server (TCP). Viewers connect to it. The maximum is 10 viewers.
- Video is encoded in H.264 by Windows Media Foundation. Concilium has no video codec of its own.
- You choose who can see the stream.
- For remote control, the viewer sends mouse and keyboard events. Your PC applies them.
- Text copy and paste between the two PCs is a separate option.
- The option to pass remote control to a third person is off by default.

### Annotations, pointer and whiteboard

- Annotations draw on a transparent layer on your screen. The viewers see the lines in the stream.
- You decide who can annotate with the **Permissions** button.
- The whiteboard is a separate shared drawing space (TCP 47805). The person who starts it decides who can see it and who can write.
- You can save the whiteboard as a `.ccum` file or as an image.

### File transfer

- You send files or folders to one person (TCP 47803).
- The receiver sees an offer and chooses **Accept** or **Refuse**.
- Concilium warns the receiver about files that can run code, for example `.exe`, `.bat`, `.lnk` and Office files with macros.
- Concilium refuses unsafe names (for example reserved Windows names, path tricks, reversed-text characters).
- Received files go to the receive folder. You choose it in the settings.

### Settings

| Page | Content |
|---|---|
| General | Language, theme, start with Windows, close behavior, folders |
| Audio | Devices, volumes, threshold, noise cancellation, quality, test sound |
| Keys | Mute, push-to-talk, whisper (global keys work in the background) |
| Notifications | Sounds, volume, which events notify you |
| Chat | Chat look, dice |
| Webcam | Default camera, quality, mirror, blur, group selfie |
| Screen sharing | Default monitor, quality, audio, remote control options |
| Information | Short security notice, AI statement, disclaimer, license |

### Ports

| Port | Protocol | Use |
|---|---|---|
| 47800 | UDP | Room traffic |
| 47801 | UDP | Room search |
| 47803 | UDP | Room directory |
| 47803 | TCP | File transfer |
| 47802, 47804 | TCP | Screen and webcam streams (the program can choose others) |
| 47805 | TCP | Whiteboard and annotations (the program can choose others) |

### Data on your PC

| Item | Place |
|---|---|
| Settings | `%AppData%\Concilium\settings.json` |
| Room password | In the settings file, protected by Windows (DPAPI) |
| Logs | None. Concilium does not write log files. |
| Received files | The receive folder (default: your Downloads folder) |

## Security

- Use Concilium only on a **trusted LAN or VPN**. Never forward its ports to the Internet.
- Use a password for every room. Without a password, everything is in clear.
- Names are not verified. Anyone with the room password can pretend to be another member.
- Do not open received files if you do not trust the sender.
- Give remote control only to trusted people.
- Nobody has audited the code.

Read `SECURITY.md` for the complete list of risks. A short version is in the program: **Settings → Information**.

## License

Concilium is free software. Copyright (C) 2026 Danilo De Simone, Dino Apicella. License: **GNU Affero General Public License, version 3 or later**
(SPDX: `AGPL-3.0-or-later`). The full text is in the `LICENSE.txt` file. Official text: <https://www.gnu.org/licenses/agpl-3.0.html>.

- You can use, study, share and change Concilium.
- If you give a changed version to others, you must give them the source code under the same license.
- If you run a changed version that other people use through a network, you must offer them the source code of your version.
  This is the difference between AGPL and GPL.

Third-party parts keep their own licenses. See `THIRD-PARTY-NOTICES.md` and the `licenses` folder. The program shows all of them in **Settings → Information → License…**.

## Statement on artificial intelligence

This software was written with the help of artificial intelligence tools.
People directed the work and decided the features. The code and the texts can still contain errors.

Concilium is not an artificial intelligence system. It does not use one to work.
This is a voluntary transparency statement, in the spirit of Regulation (EU) 2024/1689 (AI Act).
It is not a statement of legal compliance. The translations in the program were also made by an AI.

## Disclaimer of liability

Concilium is provided "as is", without warranties of any kind, to the maximum extent permitted by law.

The developers are not responsible for misuse, for modifications made by others, or for anything said, written,
done, shown, shared or transferred in Concilium or with Concilium.
Each person is responsible for what they do and for the content they share.

This text is not legal advice.

---

# Concilium

**Stanze vocali senza server per la tua rete fidata.**

## Versione italiana

*Sviluppato con l'ausilio dell'IA.*  
Copyright (C) 2026 Danilo De Simone, Dino Apicella.

Concilium è un piccolo programma per Windows. Offre voce, chat, condivisione dello schermo, webcam,
controllo remoto, una lavagna condivisa e trasferimento di file. Funziona da pari a pari (peer to peer).
Non ha un server centrale e non ha account.

Questo testo usa frasi semplici e brevi (stile ASD-STE100).

## Funzioni

- **Stanze vocali.** Parla con più persone in una stanza. Codec Opus, 48 kHz, blocchi da 20 ms.
- **Push-to-talk e sussurro.** Tieni premuto un tasto per parlare. Tieni premuto un altro tasto per parlare a una sola persona.
- **Cancellazione del rumore.** Toglie il rumore di fondo dal microfono.
- **Chat.** Chat della stanza e chat private. Due aspetti: fumetti moderni o righe classiche con l'ora.
- **Dadi.** Dadi da gioco di ruolo nella chat (per esempio `/2d6`, `/1d8+1`, `/4d6 max 3`). Spenti di default.
- **Votazioni e sondaggi.** Indici una votazione sì/no o avvii un sondaggio. Ognuno dura 1 minuto.
- **Selfie di gruppo.** Fai una foto con tutte le webcam. Viene salvata nella cartella di ricezione.
- **Condivisione dello schermo.** Condividi uno schermo intero, una finestra o un'area. Il video usa H.264. Puoi aggiungere il suono di sistema.
- **Webcam.** Condividi la webcam. Scegli chi la vede. Sfocatura semplice dello sfondo.
- **Controllo remoto.** Lascia che una persona usi il tuo mouse e la tua tastiera. Puoi fermarla in ogni momento.
- **Annotazioni e puntatore.** Disegna sullo schermo condiviso. Mostra il puntatore del mouse. Dai il permesso ad altri.
- **Lavagna condivisa.** Disegnate insieme. Salva la lavagna come immagine o come file `.ccum`. Riaprila dopo.
- **Trasferimento di file.** Invia file e cartelle direttamente a una persona. Chi riceve deve accettare.
- **Notifiche.** Suoni, segni sulle schede e avvisi. Scegli tu che cosa vedere.
- **Temi.** Automatico (come Windows), chiaro o scuro.
- **11 lingue.** Italiano, inglese, spagnolo, francese, portoghese (Brasile e Portogallo), russo, arabo, hindi,
  indonesiano, giapponese, cinese (semplificato). Le traduzioni sono fatte da un'IA e possono contenere errori.
- **Un solo file.** `Concilium.exe` è autonomo. Non devi installare .NET.

## Requisiti

| Voce | Valore |
|---|---|
| Sistema operativo | Windows 10 o Windows 11, 64 bit |
| Rete | Una LAN fidata o una VPN fidata |
| Audio | Un microfono e altoparlanti o cuffie |
| Codifica video | Un encoder H.264 di Windows (Windows ne include uno) |

Per compilare Concilium serve anche il **.NET 8 SDK**.

## Installazione e avvio

1. Ottieni `Concilium.exe` da una fonte fidata.
2. Mettilo in una cartella. Non serve un installatore.
3. Avvialo. Se Windows mostra una domanda del firewall, consenti solo le **reti private**.
4. Scrivi il tuo nome. Crea una stanza o entra in una dall'elenco.

Il programma non ha una firma del codice. Windows può mostrare un avviso SmartScreen.
Leggi prima la sezione [Sicurezza](#sicurezza).

## Compilare dal sorgente

1. Installa il .NET 8 SDK per Windows.
2. Apri un prompt dei comandi nella cartella del progetto.
3. Esegui `build.bat`.
4. Prendi il file `dist\Concilium.exe`. Non usare i file in `bin\`.

`build.bat` esegue `dotnet publish` con queste opzioni: Release, `win-x64`, autonomo, file singolo.
Per compilare senza `build.bat`, esegui questo comando nella cartella del progetto:

```
dotnet publish Concilium.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o dist
```

Il risultato è `dist\Concilium.exe`.

## Come funziona

### Stanze e ricerca

- Una stanza è un nome (al massimo 32 caratteri). Una stanza può avere una password.
- Un PC che avvia Concilium manda un breve saluto in broadcast sulla rete locale (UDP 47801).
- I PC nella stessa stanza rispondono. Ogni PC conosce così gli altri membri.
- Un elenco delle stanze (UDP 47803) mostra le stanze attive.
- Ogni PC manda audio e chat agli altri membri direttamente. Non c'è nessun relay.
- Una persona è riconosciuta dall'indirizzo di rete del PC. Il nome è solo un'etichetta.

### Voce

1. Il microfono è letto a blocchi da 20 ms a 48 kHz, mono.
2. La cancellazione del rumore, se attiva, pulisce il segnale.
3. Il codificatore Opus comprime l'audio (32 kbit/s di partenza, modo voce). Puoi cambiare la qualità.
4. Il programma manda il pacchetto in UDP (porta 47800) a ogni membro.
5. Chi riceve decodifica ogni voce, mixa tutte le voci e le riproduce.
6. Una soglia o il tasto push-to-talk decide quando trasmetti.

### Cifratura

- Con una password, Concilium ricava una chiave dalla password e dal nome della stanza (PBKDF2, 150.000 cicli).
- I pacchetti UDP e i collegamenti TCP usano AES-GCM con quella chiave. L'intestazione del pacchetto è autenticata.
- Senza password, nulla è cifrato.
- Vedi [Sicurezza](#sicurezza) e `SECURITY.md` per tutti i limiti.

### Chat

- I messaggi vanno a tutti i membri della stanza, oppure a una persona in una chat privata.
- La vista della chat tiene fino a 500 messaggi in memoria. Concilium non li salva su disco.
- Un limite di frequenza ferma le inondazioni in chat.
- Dadi, votazioni e sondaggi usano messaggi speciali. Una versione vecchia di Concilium non li mostra.

### Condivisione dello schermo, webcam e controllo remoto

- Quando condividi, il tuo PC avvia un piccolo server di flusso (TCP). Chi guarda si collega. Il massimo è 10 spettatori.
- Il video è codificato in H.264 da Windows Media Foundation. Concilium non ha un codec video suo.
- Scegli tu chi può vedere il flusso.
- Per il controllo remoto, chi guarda manda eventi di mouse e tastiera. Il tuo PC li applica.
- Copia e incolla del testo tra i due PC è un'opzione separata.
- L'opzione per passare il controllo remoto a una terza persona è spenta di default.

### Annotazioni, puntatore e lavagna

- Le annotazioni disegnano su uno strato trasparente sul tuo schermo. Chi guarda vede i tratti nel flusso.
- Decidi chi può annotare con il pulsante **Permessi**.
- La lavagna è uno spazio di disegno condiviso separato (TCP 47805). Chi la avvia decide chi può vederla e chi può scrivere.
- Puoi salvare la lavagna come file `.ccum` o come immagine.

### Trasferimento di file

- Invii file o cartelle a una persona (TCP 47803).
- Chi riceve vede una proposta e sceglie **Accetta** o **Rifiuta**.
- Concilium avvisa chi riceve per i file che possono eseguire codice, per esempio `.exe`, `.bat`, `.lnk` e file Office con macro.
- Concilium rifiuta i nomi non sicuri (per esempio nomi riservati di Windows, trucchi sui percorsi, caratteri di testo invertito).
- I file ricevuti vanno nella cartella di ricezione. La scegli nei settaggi.

### Settaggi

| Pagina | Contenuto |
|---|---|
| Generale | Lingua, tema, avvio con Windows, comportamento alla chiusura, cartelle |
| Audio | Dispositivi, volumi, soglia, cancellazione del rumore, qualità, suono di prova |
| Tasti | Muto, push-to-talk, sussurro (i tasti globali funzionano in background) |
| Notifiche | Suoni, volume, quali eventi ti avvisano |
| Chat | Aspetto della chat, dadi |
| Webcam | Camera di partenza, qualità, specchio, sfocatura, selfie di gruppo |
| Condivisione schermo | Monitor di partenza, qualità, audio, opzioni del controllo remoto |
| Informazioni | Avviso breve sulla sicurezza, dichiarazione sull'IA, esclusione di responsabilità, licenza |

### Porte

| Porta | Protocollo | Uso |
|---|---|---|
| 47800 | UDP | Traffico della stanza |
| 47801 | UDP | Ricerca delle stanze |
| 47803 | UDP | Elenco delle stanze |
| 47803 | TCP | Trasferimento file |
| 47802, 47804 | TCP | Flussi di schermo e webcam (il programma può scegliere altre porte) |
| 47805 | TCP | Lavagna e annotazioni (il programma può scegliere altre porte) |

### Dati sul tuo PC

| Voce | Posizione |
|---|---|
| Settaggi | `%AppData%\Concilium\settings.json` |
| Password della stanza | Nel file dei settaggi, protetta da Windows (DPAPI) |
| Registri | Nessuno. Concilium non scrive file di registro. |
| File ricevuti | La cartella di ricezione (di partenza: la cartella Download) |

## Sicurezza

- Usa Concilium solo su una **LAN o VPN fidata**. Non inoltrare mai le sue porte su Internet.
- Usa una password per ogni stanza. Senza password, tutto è in chiaro.
- I nomi non sono verificati. Chi ha la password della stanza può fingersi un altro membro.
- Non aprire i file ricevuti se non ti fidi di chi li manda.
- Dai il controllo remoto solo a persone fidate.
- Nessuno ha verificato il codice con un audit.

Leggi `SECURITY.md` per l'elenco completo dei rischi. Una versione breve è nel programma: **Settaggi → Informazioni**.

## Licenza

Concilium è software libero. Copyright (C) 2026 Danilo De Simone, Dino Apicella. Licenza: **GNU Affero General Public License, versione 3 o successiva**
(SPDX: `AGPL-3.0-or-later`). Il testo completo è nel file `LICENSE.txt`. Testo ufficiale: <https://www.gnu.org/licenses/agpl-3.0.html>.

- Puoi usare, studiare, condividere e modificare Concilium.
- Se dai una versione modificata ad altri, devi dare loro il codice sorgente con la stessa licenza.
- Se esegui una versione modificata che altre persone usano tramite una rete, devi offrire loro il codice sorgente della tua versione.
  Questa è la differenza tra AGPL e GPL.

Le parti di terzi mantengono le proprie licenze. Vedi `THIRD-PARTY-NOTICES.md` e la cartella `licenses`. Il programma le mostra tutte in **Settaggi → Informazioni → Licenza…**.

## Dichiarazione sull'intelligenza artificiale

Questo software è stato scritto con l'aiuto di strumenti di intelligenza artificiale.
Persone hanno guidato il lavoro e deciso le funzioni. Il codice e i testi possono comunque contenere errori.

Concilium non è un sistema di intelligenza artificiale. Non ne usa uno per funzionare.
Questa è una dichiarazione volontaria di trasparenza, in linea con lo spirito del Regolamento (UE) 2024/1689 (AI Act).
Non è una dichiarazione di conformità legale. Anche le traduzioni nel programma sono state fatte da un'IA.

## Esclusione di responsabilità

Concilium è offerto «così com'è», senza garanzie di alcun tipo, nella misura massima consentita dalla legge.

Chi lo sviluppa non risponde dell'uso improprio, delle modifiche fatte da altri, né di ciò che viene detto, scritto,
fatto, mostrato, condiviso o trasferito in Concilium o con Concilium.
Ognuno è responsabile di ciò che fa e dei contenuti che condivide.

Questo testo non è una consulenza legale.
