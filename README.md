<img src="docs/icona.png" width="96" alt="Icona di SkyTech">

# SkyTech

Un assistente per Windows che vede lo schermo, ti ascolta e usa mouse e tastiera al posto tuo.

Creato da **Mohamed Elkhouly** ([@MrTech14](https://github.com/MrTech14)).

## Scarica e avvia

1. Scarica **SkyTech.zip** dalla pagina [Releases](https://github.com/MrTech14/SkyTech/releases) ed estrailo. Non serve installare nulla.
2. Apri `SkyTech.exe`. L'app non è firmata, quindi Windows può mostrare "PC protetto da Windows": scegli **Ulteriori informazioni**, poi **Esegui comunque**.
3. Alla prima apertura si aprono le impostazioni. Crea una chiave su https://aistudio.google.com/apikey, incollala in **Chiave API** e premi **Salva**.

La chiave resta sul tuo PC, cifrata con il tuo account Windows. Non scriverla nelle issue o in altri file.

## Come si usa

| Cosa vuoi fare | Come |
| --- | --- |
| Iniziare a parlare, o chiudere la sessione | **Ctrl+Alt+Spazio** |
| Scrivere invece di parlare | passa sopra la pillola in alto, o cliccala, poi Invio |
| Fermare tutto | pulsante bianco con il quadrato, oppure **Esc** due volte di seguito |
| Riprendere tu il controllo | fai clic dove vuoi mentre lavora: SkyTech va in pausa, il triangolo azzurro lo fa continuare |
| Rispondere a una conferma | con i pulsanti, scrivendo, oppure a voce se il microfono è acceso |
| Spostare la pillola | trascinala |

Esempi:

- "Apri il Blocco note e scrivi la lista della spesa"
- "Cerca su YouTube come si annoda una cravatta e fai partire il primo video"
- "Fammi vedere dove si cambia lo sfondo", e lui indica il punto sullo schermo
- "Ricordati che per le mail uso Outlook"

I comandi più semplici scritti nella pillola ("apri Chrome", "scorri giù", "nuova scheda", "abbassa il volume") partono subito, senza passare da internet.

## Il puntatore di SkyTech

SkyTech preme i pulsanti dall'interno delle app e mostra una freccia azzurra sua: il tuo mouse resta fermo dov'è e puoi muoverlo. Alcune app non lo permettono: in quel caso prende il mouse per un attimo e lo rimette al suo posto. Scorrere, trascinare e il clic destro usano sempre il mouse vero.

La tastiera invece è una sola: mentre scrive, non scrivere anche tu. Puoi tornare al vecchio modo togliendo la spunta **Usa un puntatore suo**: allora basta muovere il mouse per metterlo in pausa.

## Velocità

I comandi semplici partono appena finisci di dirli, senza passare dal modello: aprire un'app o un sito, scorrere, tornare indietro, cambiare scheda, volume, desktop. Per il resto decide il modello.

Chiede conferma solo per ciò che può fare danni: pagare, eliminare, spegnere o riavviare il PC, togliere protezioni, comandi che cancellano file. Tutto il resto parte subito, messaggi compresi. Pubblicare, inviare moduli e installare partono subito se glielo hai chiesto tu; se ci arriva da solo, chiede.

Nelle finestre aperte come amministratore Windows non lascia cliccare né scrivere a SkyTech: te lo dice subito. Puoi fare quel passaggio tu, oppure aprire SkyTech con il tasto destro, **Esegui come amministratore**.

## Quale intelligenza artificiale

Si sceglie nelle impostazioni, alla voce **Cervello**:

| Scelta | Voce | Costo |
|---|---|---|
| Gemini | in diretta | piano gratuito limitato, poi a consumo |
| ChatGPT (OpenAI) | in diretta | a consumo |
| Claude | ascolta con la chiave Gemini o OpenAI, risponde con la voce di Windows | a consumo, a parte rispetto all'abbonamento |
| Altro | come Claude; con Groq ascolta con la stessa chiave | dipende dal servizio |

Con **Altro** incolli la chiave e basta: SkyTech capisce di chi è da come inizia (OpenRouter, Groq, xAI, Cerebras, NVIDIA, Hugging Face, Fireworks, Together) e sceglie un modello che vede le immagini. Se la chiave non dice di chi è, te lo chiede: non la prova a caso, perché la darebbe ad altre aziende. Funziona anche con Ollama sul tuo PC.

Gemini e ChatGPT sono i più rapidi, perché sentono e vedono in diretta. Claude e gli altri lavorano a turni: ascoltano la frase intera, poi agiscono.

### Su questo PC, gratis e senza Internet

1. Installa [Ollama](https://ollama.com/download/windows), che è gratuito.
2. Nelle impostazioni scegli **Su questo PC (gratis)** e premi **Prepara**. Scarica una volta sola fino a 4 GB: `qwen3-vl:2b-instruct` per vedere e agire, `lfm3-audio` per ascoltare. Se hai già un modello `qwen3-vl` adatto usa quello.
3. Premi **Salva**.

Voce e schermo restano sul PC, anche se hai salvato altre chiavi. È un modello piccolo: va bene per aprire app e siti, cliccare, scrivere, cercare e farti indicare un pulsante. Per i lavori lunghi Gemini, ChatGPT e Claude sono molto più capaci. Va meglio con una scheda video da almeno 4 GB. Per provarne uno più grande scrivi il nome in **Modello**, per esempio `qwen3-vl:4b-instruct`, e premi di nuovo **Prepara**.

## Per andare veloce

- Parla appena premi Ctrl+Alt+Spazio: ti ascolta già mentre si collega.
- Bastano due parole: "notifiche", "nuovo progetto", "importa". Se sullo schermo c'è un solo pulsante con quel nome, lo preme subito. Le parole più comuni valgono anche se parli in arabo e il sito è in italiano. Pagare, eliminare, inviare e chiudere passano sempre dai controlli.
- Con **Velocità: Veloce** la frase finisce dopo 0,28 secondi di silenzio. Se ti taglia mentre pensi, scegli **Equilibrata**.

## Di sua iniziativa

Mentre il PC è acceso SkyTech può ricordarti le cose e lavorare a orario. Dillo a voce o scrivilo:

- "ricordami tra 20 minuti di chiamare"
- "ogni giorno alle 18 controlla la posta e dimmi se c'è qualcosa di urgente"
- "ogni lunedì alle 9 apri il foglio delle ore"

I compiti si vedono e si tolgono dal menu dell'icona vicino all'orologio, alla voce **Compiti**. Lì accendi anche il **riepilogo del mattino**, che apre Gmail e Google Calendar nel browser, li legge senza toccare niente e ti dice che cosa conta oggi, e l'avvio insieme a Windows.

Se stai usando il PC, prima di partire ti chiede. Se non lo tocchi da 45 secondi, parte da solo. Pagamenti ed eliminazioni aspettano sempre il tuo sì. A PC spento non succede niente: i promemoria persi compaiono alla riaccensione, i compiti troppo vecchi si saltano. Ogni compito usa una sessione del servizio che hai scelto.

## Lavori difficili

Per le richieste lunghe un modello più forte prepara un piano mentre SkyTech inizia, e alla fine guarda se il lavoro è finito davvero. Se due tentativi non hanno effetto, SkyTech si ferma e chiede un altro piano invece di cliccare a caso. Se metti anche una chiave Claude, piani e controlli li fa Claude, mentre Gemini o ChatGPT ascoltano e agiscono.

## Volume

"Alza il volume", "volume 30", "più piano", "togli l'audio", "علّي الصوت": cambia il volume del PC. Per quello di un video dillo: "alza il volume del video". Dopo un comando basta "ancora".

## Video e musica

"Avvia il video", "metti in pausa", "شغّله", "وقّفه": SkyTech legge da Windows se il video sta andando e lo mette nello stato che vuoi, quindi ripetere il comando non lo annulla. Se il sito o il programma non risponde a Windows, preme il pulsante una volta sola. Quando gli chiedi di aprire un video, alla fine controlla che stia andando.

Il microfono toglie l'audio che esce dalle casse, così le parole di un video non diventano comandi. Se il PC non lo permette usa il microfono normale e lo scrive nel diario: in quel caso con i video aiutano le cuffie.

## Aprire le app

Se un'app è già aperta, anche ridotta a icona, SkyTech riporta davanti la sua finestra com'era. Le pagine nuove si aprono in una scheda del browser che stavi usando, con lo stesso account.

Di' "apri" e il nome, anche abbreviato o in arabo: SkyTech cerca tra le app installate e porta la finestra davanti alle altre. Non passa dalla ricerca di Windows. Se più app hanno nomi simili sceglie quella che intendevi o te lo chiede; se l'app non è installata te lo dice. Se vuoi il sito e non l'app, di' "apri il sito". "Apri" vale anche per cartelle ("apri i download"), documenti e schede già aperte.

## Lingue

Puoi parlargli o scrivergli nella lingua che vuoi e cambiarla quando vuoi: la riconosce da solo, senza impostarla. Quali lingue capisce davvero, e quanto bene, dipende dal servizio scelto: Google ne dichiara circa 70. Se usi un dialetto o hai un accento forte, scrivi le tue lingue in **Lingue che usi di più**.

Menu, impostazioni e messaggi sono in italiano, inglese e arabo: si sceglie in cima alle impostazioni.

## Messaggi e chat

Aprire un'app di chat mostra l'ultima conversazione usata, che può essere quella sbagliata. Per questo SkyTech, prima di inviare:

1. deve dire in quale conversazione sta scrivendo;
2. rilegge sullo schermo il nome di quella aperta e, se è un'altra, non invia;
3. se la chat è quella giusta invia subito. Se è un'altra non invia e apre quella giusta. Se scrivi a una persona e non riesce a leggere il nome della chat, ti chiede di controllare.

Se dici solo "scrivi a Claude", apre una chat nuova. Per usarne sempre una precisa, dillo una volta: "Ricordati che quando dico di scrivere a Claude intendo la chat" e il suo titolo.

## Impostazioni utili

- **Ragionamento**: Veloce agisce subito e, per le richieste lunghe, prepara un piano mentre lavora. Ragionato pensa prima di ogni passo e costa alcuni secondi ogni volta. Parte su Veloce.
- **Mi guida senza toccare nulla**: disegna sullo schermo cosa premere, ma mouse e tastiera restano a te.
- **Velocità**: Calma, Equilibrata o Veloce. Parte su Veloce.
- **Rispondi anche a voce**: spento all'inizio, perché il solo testo è più rapido.
- **OpenAI Realtime**: alternativa a Gemini, a consumo, con una chiave OpenAI. Serve credito su platform.openai.com: l'abbonamento a ChatGPT non lo comprende.
- **Nome dell'assistente**, scorciatoia e istruzioni che valgono sempre.

## Sicurezza

SkyTech chiede il tuo sì prima di pagare, eliminare, spegnere il PC o togliere protezioni. A voce basta "sì" o "procedi", in qualsiasi lingua. Per soldi e cancellazioni serve "procedi" o "confermo", così un "sì" sentito per caso non basta. Se dici altro, chiede di nuovo. Non scrive nei campi password. Questi controlli riducono i rischi, ma non sono una garanzia: riconoscono i pulsanti dal nome, nelle lingue più diffuse, e un'app può chiamarli in modo insolito. Per banca e pagamenti resta davanti allo schermo.

## Privacy e costi

- Durante una conferma a voce, la tua risposta viene trascritta dallo stesso servizio con una richiesta separata.
- Durante una sessione la voce e le immagini dello schermo principale vanno al servizio scelto. Con "Su questo PC" non escono dal computer. A sessione chiusa non parte nulla. Chiudi prima le finestre che non vuoi mostrare.
- Con il piano gratuito di Gemini, Google può usare questi contenuti per migliorare i suoi prodotti. Con quello a pagamento no.
- Il piano a pagamento costa circa 1 o 2 dollari per ora di sessione attiva. È una stima sui prezzi di dicembre 2026 e non comprende i compiti difficili, che usano un secondo modello. Prezzi aggiornati: https://aistudio.google.com/docs/pricing
- Il piano gratuito di Gemini ha un numero limitato di sessioni al giorno. La sessione si chiude da sola dopo 3 minuti senza attività, e riaprirla ne usa un'altra.
- Per piani, mira e controllo finale la schermata va anche al secondo modello: quello del servizio scelto, oppure Claude se hai salvato la sua chiave. Senza una chiave Claude, a Claude non arriva niente.
- I compiti a orario stanno in `%APPDATA%\SkyTech\compiti.json`, solo sul tuo PC.
- `%APPDATA%\SkyTech` contiene le impostazioni e un diario con soli tempi ed errori. Se accendi "Scrivi nel diario anche frasi e passi", ci sono anche quelli: guardalo prima di mandarlo a qualcuno.

## Limiti

- Windows 11, o Windows 10 dalla versione 2004, a 64 bit.
- Lavora solo sullo schermo principale.
- Non può controllare le app avviate come amministratore.

## Codice

- `src/SkyTech.Core`: collegamento ai modelli, ciclo di lavoro, controlli di sicurezza, istruzioni all'assistente
- `src/SkyTech.App`: pannello, impostazioni, puntatore, tastiera, schermo, audio
- `tests`: prove automatiche con un servizio finto, senza bisogno di una chiave

Prove:

```
dotnet run --project tests
```

Per compilare serve [.NET SDK 10](https://dotnet.microsoft.com/download) su Windows a 64 bit:

```
dotnet publish src/SkyTech.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o out
```

## Licenza

[MIT](LICENSE), © 2026 Mohamed Elkhouly (MrTech14). Puoi usare, modificare e distribuire SkyTech, anche in progetti commerciali. Nelle copie devi lasciare l'avviso di copyright con il nome dell'autore e il testo della licenza.

Progetto indipendente, ispirato all'idea di OpenAI Skydive e di Freefall. Non è collegato a OpenAI, Google o Freefall.
