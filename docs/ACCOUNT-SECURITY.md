# Schimbarea emailului și limitarea codurilor

Continuare 15.11.2026. Adresa curentă rămâne verificată și utilizabilă până la
confirmarea celei noi. O cerere greșită poate fi anulată fără pierderea accesului.

## Contract

- `POST /api/account/change-email`: `{ email, currentPassword }`. Creează o cerere
  și trimite un cod la noua adresă. Nu modifică emailul curent, sesiunile sau Finance.
- `POST /api/account/confirm-email-change`: `{ code }`, zece litere și cifre (spațiile și cratimele sunt ignorate). Necesită sesiune
  și CSRF. Confirmă adresa, invalidează codurile vechi, revocă sesiunile și tokenurile
  Finance și creează o sesiune nouă pentru dispozitivul curent.
- `DELETE /api/account/pending-email`: anulează cererea și invalidează codul ei.
- `GET /api/account` include `pendingEmail`, `pendingEmailExpiresAt` și
  `emailRetryAfterSeconds`. Nu expune coduri, MAC-uri sau alte credențiale.

Codul pentru schimbare are scop separat de înregistrare și resetare parolă. MAC-ul
îl leagă de cont, adresa curentă și noua adresă. Este valabil 60 de minute.
Confirmarea folosește o tranzacție: un email ocupat între timp produce 409, dar numai
după un cod corect, și păstrează adresa inițială.

Codurile au 50 de biți aleatori (10 caractere Crockford base32). Nu există un număr
maxim de încercări pe cont: oricine poate trimite coduri greșite pentru contul altcuiva,
deci o astfel de limită ar permite anularea recuperării de către străini. Încercările
sunt limitate pe client (10/minut, IPv6 pe /64). Un cod nou nu le anulează pe cele
anterioare, iar folosirea unuia le încheie pe toate.

## Cooldown persistent

Un cont provoacă cel mult un email la 60 de secunde, indiferent de scop, IP sau
instanța API. Pentru cererile anonime (verificare, resetare, avertizare la înregistrare)
pauza crește după numărul de emailuri din ultimele 24 de ore: 60 s după primele trei,
apoi 5, 15 și 30 de minute. Emiterea unui cod nou nu resetează contorul, care se
citește din `VerificationCodes`. Pauza maximă este sub durata unui cod, deci
proprietarul are mereu un cod valabil în inbox. Schimbarea adresei are buget separat,
ca un străin să nu îl poată consuma.

Un lock pe rândul utilizatorului și o tranzacție serializează rezervarea intervalului;
trimiterea SMTP are loc după commit. Erorile SMTP păstrează intervalul rezervat.

## Răspunsuri care nu dezvăluie conturi

`register`, `resend-code` și `forgot-password` pun cererea într-o coadă în memorie
(`AccountEmailQueue`) și răspund imediat și identic. La înregistrarea cu o adresă deja
folosită, răspunsul este cel obișnuit, contul nou rămâne fără adresă și nu poate fi
verificat, iar proprietarul adresei primește o avertizare. `change-email` procedează la
fel. Un username ocupat rămâne vizibil (409), pentru că trebuie ales altul. O repornire
pierde cererile aflate în coadă; utilizatorul poate cere din nou.

## Sesiuni și concurență

Operațiile relevante obțin mai întâi lock-ul utilizatorului, apoi lock-urile pe
coduri/tokenuri. Emiterea unei sesiuni revalidează starea credentialelor după lock,
pentru a respinge o parolă devenită veche în timpul cererii. Cookie-urile noi sunt
scrise după commit.

`WasRotated` separă rotația de revocarea intenționată. Refolosirea unui token revocat
prin logout, schimbare/resetare parolă sau confirmare email nu mai revocă sesiunile
nou-create. Refolosirea unei rotații active continuă să invalideze sesiunile. Rotațiile
anterioare migrației nu sunt reconstruite retrospectiv; tokenurile lor deja revocate
rămân inutilizabile.

Contractul exportului F# rămâne `schemaVersion: 1`. Tokenurile Finance sunt revocate
la confirmarea emailului, schimbarea/resetarea parolei și logout global.

## Migrație și verificare

Migrația adaugă numai `Users.PendingEmail`, `Users.VerificationEmailSentAt` și
`RefreshTokens.WasRotated`. Coloanele sunt nullable sau au default false, iar
versiunea veche a API-ului poate citi schema extinsă. Nu se șterg sau rescriu date.
DDL are lock_timeout 5s și statement_timeout 30s în tranzacția migrației.

115 teste backend au trecut pe PostgreSQL temporar, inclusiv concurență între
contexte, cooldown comun și confirmări concurente ale aceleiași adrese. 259
verificări browser au trecut la 1440/390/320 px în light/dark, inclusiv persistența
cererii după redeschiderea setărilor, countdown, anulare, eroare și confirmare.
Datele din probe sunt sintetice; nicio verificare nu trimite emailuri de test către
utilizatori reali.

Procedura de lansare acceptă explicit `--migrate`. Verifică migrațiile pe backupul
restaurat, repetă bundle-ul, exercită citirea utilizatorilor cu API-ul vechi și cel
nou și verifică păstrarea numărului de utilizatori/abonamente. Un eșec în această
probă oprește lucrul înainte de schimbarea bazei active. Testele PostgreSQL pornesc
schema prin migrațiile reale, nu prin EnsureCreated.

Lansat în producție pe 15.11.2026, revizia `270ec04`. Backupul privat și probele
de restaurare sunt în `/var/backups/expense-tracker/deploy-20261115T174304Z`.
Istoricul a trecut de la 6 la 8 migrații, cu idempotentă și compatibilitate vechi/nou
verificate pe restaurare. PostgreSQL nu a fost restartat. Verificarea publică este
anonimă; scenariile autentificate au folosit conturi sintetice în mediile de test,
fără crearea unor conturi sau trimiterea unor emailuri de test în producție.
