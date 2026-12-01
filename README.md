# Forum Wrap-Up

Applicazione web ASP.NET Core per la generazione del wrap-up annuale dei post ForumCommunity.

## Progetti

- `src/ForumWrapUp.Web`: applicazione MVC.
- `src/ForumWrapUp.Data`: entità EF Core, `DbContext` e configurazione PostgreSQL.
- `src/ForumWrapUp.Importing`: integrazione ForumFree.NET e logiche di importazione dei dati raw.

### Contratti applicativi

I controller non interpretano eccezioni HTTP, JSON, EF o di validazione provenienti dai servizi. I fallimenti attesi delle operazioni applicative usano FluentResults e `ApplicationError`, con codici indipendenti da HTTP; i controller li traducono in messaggi, viste e risposte API. Le letture opzionali possono restituire un valore assente.

Anche `ForumWrapUp.Importing` usa FluentResults: il confine di integrazione traduce errori HTTP, timeout e JSON in `ImportError`, senza modificare il wrapper ForumFree.NET. Profili inesistenti, risposte non valide, indisponibilità e validazione degli import hanno codici distinti. `ForumProfileApplicationService` e `ForumImportApplicationService` traducono questi risultati in `ApplicationError`, senza conoscere le eccezioni del trasporto. Il worker persiste come `Failed` gli import che restituiscono un fallimento atteso, registrando solo i codici di errore.

Gli errori di persistenza recuperabili sono tradotti al confine applicativo; il progetto Data non converte indiscriminatamente tutte le eccezioni EF in risultati. La cancellazione della richiesta e gli errori di programmazione non vengono trasformati in fallimenti attesi. Le eccezioni inattese restano alla gestione globale già configurata.

`ForumFreeClient` è registrato come typed HTTP client e iniettato direttamente in `ForumFreeApiClient`. Poiché il wrapper non accetta un `CancellationToken`, la cancellazione interrompe l'attesa della chiamata, ma la richiesta HTTP sottostante può continuare fino al completamento o al timeout. Anche `ForumGuidVerificationService` è un typed client con `HttpClient` iniettato direttamente e la stessa configurazione HTTP; usando le API native di `HttpClient`, mantiene la cancellazione della richiesta sottostante.

Il modello EF è la fonte del modello relazionale. Durante la validazione si modificano solo le entità e la configurazione: non sono presenti migrazioni o snapshot. La prima migrazione sarà generata dopo l'approvazione del modello.

## Database

Il provider scelto è PostgreSQL con EF Core 10. Per avviare l'app con il database configurare la variabile d'ambiente `ConnectionStrings__ForumWrapUp` con la connection string PostgreSQL. Non inserire credenziali reali nei file versionati.

Ripristinare il tool EF locale al primo utilizzo:

```powershell
dotnet tool restore
```

Solo dopo la validazione del modello, creare la migrazione iniziale dalla root del repository:

```powershell
dotnet ef migrations add InitialCreate --project src\ForumWrapUp.Data --startup-project src\ForumWrapUp.Data --output-dir Migrations
```

Applicare le migrazioni al database configurato:

```powershell
dotnet ef database update --project src\ForumWrapUp.Data --startup-project src\ForumWrapUp.Data
```

Per EF, `ForumWrapUpDbContextFactory` legge prima `FORUM_WRAPUP_CONNECTION_STRING`, poi `ConnectionStrings__ForumWrapUp` e infine la chiave `ConnectionStrings:ForumWrapUp` negli User Secrets. I progetti Data e Web condividono lo stesso `UserSecretsId`, quindi la connection string salvata per Web è disponibile anche alle migrazioni con Data come startup project. In assenza di configurazione, la factory usa una stringa locale senza password. La generazione della migrazione non richiede che PostgreSQL sia avviato. L'app web carica gli User Secrets in ambiente `Development` e registra il contesto solo quando la connection string è configurata.

## Modello iniziale

Le tabelle `forum_profiles`, `forum_instances`, `forum_sections`, `forum_topics` e `forum_posts` appartengono allo schema PostgreSQL `raw`. Le altre tabelle rimangono nello schema predefinito (`public` con la configurazione PostgreSQL standard). Database e `DbContext` restano unici; le relazioni possono attraversare gli schemi.

- profili ForumFree, che possono essere sincronizzati anche prima della creazione dell'account locale;
- account e tentativi di registrazione con MID, con credenziali e stato di accesso separati dai dati ForumFree;
- istanze forum, sezioni, topic e post, conservando gli identificativi remoti e il contenuto HTML;
- punti originali e punti numerici nullable, perché l'API può restituire una stringa vuota;
- operazioni d'importazione persistite, con intervallo, stato e progressi;
- anni abilitati, riepiloghi annuali e statistiche giornaliere.

Le date dei post sono archiviate in UTC. La conversione al giorno locale `Europe/Rome` per le statistiche appartiene alla logica applicativa.

## Importazione dei dati raw

L'API amministrativa `POST /api/admin/imports` accoda l'importazione raw per MID e intervallo (`fromDate`/`toDate`, formato `YYYY-MM-DD`) e restituisce `202 Accepted` con l'ID e l'URL per consultare lo stato. `GET /api/admin/imports/{operationId}` restituisce stato e progresso. Le date sono inclusive nel fuso `Europe/Rome`; il worker è eseguito nella stessa applicazione e processa una sola operazione alla volta. Questa fase non genera le aggregazioni annuali. Il profilo ForumFree viene acquisito durante l'importazione dei post solo se il profilo locale non è ancora stato sincronizzato.

`POST /api/admin/wrap-ups/{mid}/{year}/generate` genera e persiste sincronicamente le aggregazioni annuali per un MID; non richiede un body. Il `200 OK` viene restituito dopo il salvataggio e include conteggi, topic più frequente, post con più points e data di calcolo, ad esempio:

```json
{
  "mid": 123,
  "year": 2026,
  "totalPosts": 120,
  "totalPoints": 88,
  "topTopicExternalId": 42,
  "topTopicPostCount": 17,
  "mostSuccessfulPostExternalId": 1337,
  "mostSuccessfulPostPoints": 12,
  "calculatedAtUtc": "2026-11-06T15:00:00Z"
}
```

L'anno deve essere configurato, ma può essere disabilitato. Per impostazione predefinita la generazione richiede importazioni riuscite che coprano l'intero anno; intervalli adiacenti o sovrapposti sono cumulabili. Importazioni in coda o in esecuzione per lo stesso MID e anno producono sempre `409 Conflict`; con il controllo di copertura attivo, anche una copertura incompleta produce `409 Conflict`. MID o anno non configurati producono `404 Not Found`; MID non positivo o anno non compreso tra 1 e 9998 producono `400 Bad Request`.

Il controllo è regolato da `AnnualWrapUpGeneration:RequireFullYearImportCoverage`: è `true` per impostazione predefinita in `appsettings.json` e `false` in `appsettings.Development.json`. Può essere sovrascritto, ad esempio con la variabile d'ambiente `AnnualWrapUpGeneration__RequireFullYearImportCoverage`. Se disattivato, il riepilogo è calcolato sui post attualmente importati e i giorni senza post presenti nel database risultano a zero, anche se parte dell'anno non è stata importata. Il controllo degli import in coda o in esecuzione rimane attivo.

Configurare `ForumApi:ForumUri` con l'URI assoluto HTTPS della root del forum e, facoltativamente, `ForumApi:MaximumPageDelay` con un intervallo massimo non negativo (formato `TimeSpan`, ad esempio `00:05:00`). `ForumImport:QueueCheckInterval` deve essere positivo. Il cookie è letto dal provider `IForumApiCookieProvider` tramite la chiave di configurazione `ForumApi:Cookie` e deve essere non vuoto e privo di ritorni a capo.

Le opzioni usano la validazione standard .NET (`OptionsValidationException`), non eccezioni di configurazione personalizzate. Con il database configurato, l'integrazione è necessaria e le opzioni sono validate all'avvio: una configurazione incompleta impedisce di avviare app e worker. Senza database le pagine pubbliche possono avviarsi senza configurazione del forum; la risoluzione DI del typed client richiede comunque opzioni API valide e può sollevare `OptionsValidationException`. Gli errori di validazione del cookie durante una chiamata sono invece tradotti in `Unavailable` dal confine di integrazione.

In sviluppo, WebApplication carica .NET User Secrets quando l'ambiente è `Development`; impostare il valore senza inserirlo nei file versionati:

```powershell
dotnet user-secrets set "ForumApi:Cookie" "<cookie value>" --project src\ForumWrapUp.Web\ForumWrapUp.Web.csproj
```

In produzione configurare la stessa chiave tramite il secret storage scelto per l'hosting, ad esempio la variabile d'ambiente `ForumApi__Cookie`.

Le API amministrative richiedono un token nell'header HTTP `Authorization`, usando lo schema Bearer esclusivamente su HTTPS. Configurare il token fuori dal repository, ad esempio tramite la variabile d'ambiente `AdminApi__Token`; il token è distinto dal login degli utenti e non va inserito in query string o log.

### Gestione degli anni del wrap-up

- `GET /api/admin/wrap-up-years` restituisce tutti gli anni configurati, inclusi quelli disabilitati, ad esempio `[{"year":2026,"isEnabled":true}]`.
- `PUT /api/admin/wrap-up-years/{year}` crea o aggiorna la configurazione; il body JSON richiede `isEnabled`, ad esempio `{"isEnabled":true}`. Risponde con `200 OK` e l'anno aggiornato, ad esempio `{"year":2026,"isEnabled":true}`.

Entrambi gli endpoint richiedono il token amministrativo Bearer e rispondono `401 Unauthorized` senza un token valido. Un anno fuori dall'intervallo 1–9999 o l'assenza del campo `isEnabled` produce `400 Bad Request`. La tabella globale `wrap_up_years` contiene una riga per anno; i riepiloghi di tutti gli anni condividono `annual_wrap_ups` e sono identificati da MID e anno. Disabilitare un anno lo nasconde agli utenti, senza cancellare riepiloghi o statistiche.

## Gestione amministrativa degli utenti

Tutti gli endpoint seguenti richiedono l'autenticazione amministrativa:

- `GET /api/admin/users` elenca gli account; `GET /api/admin/users/{mid}` legge un account. Le risposte non includono mai l'hash della password.
- `POST /api/admin/users` crea un account per MID e attesta la verifica del profilo da parte dell'amministratore; il body contiene `mid` e `password`. La password (almeno 12 caratteri) viene hashata lato server.
- `PUT /api/admin/users/{mid}/password` reimposta la password, sempre hashata lato server.
- `DELETE /api/admin/users/{mid}` disattiva l'account senza eliminare dati associati; `POST /api/admin/users/{mid}/restore` lo riattiva.
- `POST /api/admin/forum-profiles/{mid}/refresh` rilegge e salva il profilo ForumFree anche se non esiste ancora un account locale. Restituisce i dati del profilo, incluso `isBanned`; `502` indica che il profilo remoto non è raggiungibile o non è valido.

Gli account disattivati non sono ammessi a nuove importazioni. `ForumProfile.IsBanned` rappresenta lo stato di ban restituito da ForumFree e non modifica automaticamente `UserAccount.IsActive`, che rappresenta lo stato locale dell'account. Il modello EF include entrambi gli stati; la migrazione iniziale deve includere la tabella `forum_profiles` e la relazione uno-a-uno tra profilo e account locale.

## Accesso degli utenti

Il link **Registrati** avvia la registrazione su `/Account/Register`: l'utente inserisce il MID, il sistema controlla che il profilo esista tramite l'API ForumFree, e l'utente copia il GUID nei contatti del profilo forum. Un 404 segnala un MID non trovato; altri errori del forum non vengono interpretati come profilo inesistente. Solo dopo la verifica del GUID si può scegliere una password locale e creare l'account. Il tentativo si riprende dalla stessa pagina e dallo stesso browser grazie a un cookie HttpOnly, SameSite=Strict e Secure in produzione; cancellando i cookie o cambiando browser occorre iniziare un nuovo tentativo. Avviare un nuovo tentativo per lo stesso MID invalida quello precedente. La password non viene conservata nei tentativi incompleti.

La durata dei tentativi è configurabile tramite `Registration:Retention` (default `7.00:00:00`, massimo 365 giorni), ad esempio con la variabile `Registration__Retention`. Un tentativo scaduto non è utilizzabile; il servizio di pulizia rimuove periodicamente quelli scaduti, al massimo circa un'ora dopo la scadenza mentre l'app è in esecuzione. La verifica richiede `ForumApi:ForumUri` e `ForumApi:Cookie` configurati come indicato sopra. Il limite di avvio, verifica e completamento è di 10 richieste al minuto per IP, in memoria nella singola istanza.

Le date e gli orari mostrati nelle pagine, inclusa la scadenza della registrazione, sono convertiti nel fuso locale del browser tramite il formatter condiviso `local-time.js`. I timestamp restano UTC nei dati e negli attributi HTML `datetime`, senza essere mostrati come testo UTC. Senza JavaScript la registrazione resta utilizzabile; un avviso spiega come visualizzare la scadenza esatta nel proprio orario locale.

Il link **Accedi** apre un dialog nativo con MID e password locale del wrap-up. Senza JavaScript, o accedendo direttamente a una pagina protetta, viene usata `/Account/Login`.

La sessione usa un cookie HttpOnly, SameSite=Lax e Secure in produzione, con scadenza assoluta di 15 giorni e senza rinnovo automatico. Gli account disattivati vengono rifiutati anche quando presentano una sessione esistente. Le credenziali errate, i MID sconosciuti e gli account disattivati producono lo stesso errore. Login e logout richiedono un token antiforgery; il logout è solo POST. Il limite è di 10 richieste di login al minuto per indirizzo IP, in memoria nella singola istanza. Dietro un reverse proxy, configurare gli indirizzi inoltrati soltanto per proxy fidati prima di usare l'IP client per il limite.

Dopo l'accesso, la testata mostra nickname (oppure MID), **Il mio wrap-up** ed **Esci**. `/WrapUp` è protetta da autenticazione utente, elenca solo gli anni abilitati dall'amministratore e indica per ciascuno se il riepilogo dell'utente autenticato è pronto. Un riepilogo è disponibile solo quando esiste una riga `annual_wrap_ups` per il MID e l'anno con `IsReady` impostato a `true`. Il cookie utente non autorizza le API amministrative.

### Test del login

```powershell
dotnet test tests\ForumWrapUp.Web.Tests\ForumWrapUp.Web.Tests.csproj
node --test tests\local-time.test.cjs
```

I test HTTP usano un database EF in memoria e account sintetici, senza accedere a PostgreSQL o avviare il worker di importazione.

## Notifiche temporanee

Le conferme non critiche, come l'uscita dall'account, usano il partial `_Notification` e `NotificationViewModel`. Con JavaScript appaiono in basso a destra, senza spostare il contenuto, e si chiudono dopo 6 secondi. Il timer si ferma su hover, focus e quando la scheda non è visibile; riprende dal tempo rimanente. La X usa l'icona SVG esterna e permette la chiusura manuale.

La durata è impostabile per ogni notifica, in millisecondi; `0` disattiva la chiusura automatica:

```cshtml
<partial name="_Notification" model='new NotificationViewModel("Operazione completata.", 8000)' />
<partial name="_Notification" model='new NotificationViewModel("Informazione da conservare a video.", 0)' />
```

Il modulo `notifications.js` inizializza tutti i partial e li dispone in una pila. Per contenuti aggiunti dinamicamente espone `initializeNotifications(root)`. Senza JavaScript, il messaggio resta leggibile nel flusso della pagina e la X viene nascosta. Gli errori dei form non usano questa notifica temporanea.

## Mappatura delle risposte ForumFree.NET

I payload di riferimento sono in `C:\Repos\Other\Personal\ForumFree.NET\payload`; i DTO consumati dal package sono nel repository ForumFree.NET, non duplicati nel progetto Data.

| API / campo JSON | Destinazione nel modello |
|---|---|
| `GetPostsByUserIdAsync.idForum` | `ForumInstance.ApiForumId` |
| `pages`, `total`, `currentPage` | progressi dell'`ImportOperation` (pagine/record attesi e acquisiti) |
| `member.id`, `member.name`, `member.joined` | MID e dati profilo dell'account; il MID è la chiave dell'account |
| `posts[].id`, `date`, `points`, `content` | `ForumPost.ExternalId`, `PublishedAtUtc`, `Points`/`RawPoints`, `ContentHtml` |
| `posts[].topic.id/title/posts` | `ForumTopic.ExternalId`, `TitleHtml`, `PostCount` |
| `posts[].forum.id/name` | `ForumSection.ExternalId`, `Name` |
| `GetProfileByIdAsync` / `GetProfileByNicknameAsync` `banned` flag | `ForumProfile.IsBanned` (`UserProfile.Banned != 0`) |
| `GetProfileByIdAsync` / `GetProfileByNicknameAsync` | oggetto profilo indicizzato da una chiave JSON dinamica; nickname, avatar, data di registrazione, contatore messaggi e flag `IsBanned` sono salvati in `ForumProfile`, indipendentemente dalla presenza di un account locale |

`points` è serializzato come stringa e nei payload può essere vuoto: il valore originale viene mantenuto in `RawPoints`, mentre `Points` contiene il valore numerico quando è interpretabile, altrimenti `null`. Il modello non persiste attributi del profilo non usati dal prodotto (ad esempio permessi amministrativi o preferenze UI).
