# Manual de utilizare — SportUniverz (Campus Sports Booking)

Documentație destinată inginerului de sistem al beneficiarului (instalare, configurare și pregătire bază de date) și utilizatorilor finali ai aplicației (**Student**, **Profesor**, **Utilizator standard**, **Administrator**).

---

## 1. Cerințe de sistem și resurse necesare

Pentru execuția aplicației la beneficiar sunt necesare următoarele resurse software și de infrastructură:

| Componentă | Cerință minimă | Rol |
| --- | --- | --- |
| **Sistem de operare** | Linux / macOS / Windows 10+ | Mediu de execuție |
| **.NET Runtime / SDK** | .NET 10.0 (`10.0.x`) | Rulare backend ASP.NET Core Web API |
| **Node.js & npm** | Node.js 20 LTS+, npm 10+ | Construire / servire frontend React + Vite |
| **Bază de date** | MySQL 8.0+ (nativ sau Docker) | Stocare persistentă (`campus_db`, charset `utf8mb4`) |
| **Rețea / Porturi** | `3306` (MySQL), `5020` (API), `5173` (UI dev) sau `80`/`443` (reverse proxy) | Comunicare între servicii |
| **Resurse hardware** | 2 vCPU, 2 GB RAM, 2 GB spațiu disc | Execuție stabilă API + MySQL + UI |

---

## 2. Ghid de instalare (pentru inginerul de sistem)

### 2.1. Pregătirea bazei de date MySQL

1. Asigurați o instanță **MySQL 8.0** activă. Dacă utilizați Docker, puteți porni containerul preconfigurat din repository-ul backend:
   ```bash
   docker compose up -d
   ```
   Acesta pornește MySQL 8.0 pe portul `3306` cu baza de date `campus_db` și setul de caractere `utf8mb4_unicode_ci`.
2. Dacă utilizați un server MySQL dedicat la beneficiar, creați un utilizator dedicat cu permisiuni complete pe schema `campus_db`:
   ```sql
   CREATE DATABASE IF NOT EXISTS campus_db CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
   CREATE USER IF NOT EXISTS 'campus_app'@'%' IDENTIFIED BY '<PAROLA_PUTERNICA>';
   GRANT ALL PRIVILEGES ON campus_db.* TO 'campus_app'@'%';
   FLUSH PRIVILEGES;
   ```

### 2.2. Configurarea și instalarea Backend-ului

1. Clonați repository-ul backend și accesați directorul proiectului:
   ```bash
   git clone https://github.com/Echipa-BCS/campus-booking-backend.git
   cd campus-booking-backend
   ```
2. Creați un fișier local de configurare `src/CampusBooking.API/appsettings.Production.json` (sau setați variabile de mediu) cu datele reale ale beneficiarului:
   ```json
   {
     "ConnectionStrings": {
       "Default": "Server=<HOST_MYSQL>;Port=3306;Database=campus_db;Uid=campus_app;Pwd=<PAROLA_PUTERNICA>;"
     },
     "Database": {
       "MySqlVersion": "8.0.36",
       "AutoMigrate": true,
       "SeedOnStartup": false,
       "RecreateOnSchemaMismatch": false
     },
     "Jwt": {
       "Key": "<CHEIE_SECRETA_MINIM_32_CARACTERE>",
       "Issuer": "CampusBooking",
       "Audience": "CampusBookingClient"
     }
   }
   ```
   > **Important pentru mediul de producție:** setați `Database:SeedOnStartup` pe `false` și `Database:RecreateOnSchemaMismatch` pe `false` pentru a nu insera conturi/date demonstrative și pentru a preveni ștergerea accidentală a datelor.
3. Compilați și publicați aplicația:
   ```bash
   dotnet publish src/CampusBooking.API/CampusBooking.API.csproj -c Release -o ./publish
   ```
4. Porniți serviciul API (la prima pornire cu `AutoMigrate: true`, schema completă este creată automat prin EF Core Migrations):
   ```bash
   ASPNETCORE_ENVIRONMENT=Production dotnet ./publish/CampusBooking.API.dll --urls http://0.0.0.0:5020
   ```
5. Verificați starea serviciului și conexiunea la baza de date:
   ```bash
   curl http://localhost:5020/health
   # Răspuns așteptat: {"status":"healthy","database":"connected"}
   ```

### 2.3. Pregătirea bazei de date fără date de test (producție)

Dacă baza de date a fost inițializată anterior cu `DbSeeder` (mediu de test/dezvoltare), **eliminați datele de test** înainte de predarea către beneficiar, păstrând doar configurația reală a complexului sportiv, terenurilor, echipamentelor și contul de administrator:

```sql
USE campus_db;

-- 1. Șterge tranzacțiile, rezervările și abonamentele de test
DELETE FROM plati;
DELETE FROM rezervare_echipamente;
DELETE FROM rezervari;
DELETE FROM abonamente;

-- 2. Șterge conturile demonstrative de test (păstrează doar contul ADMIN real)
DELETE FROM utilizatori
WHERE email IN ('alex.popescu@student.usv.ro', 'ion.ionescu@usm.ro', 'user@gmail.com');

-- 3. Opțional: actualizează parola contului de administrator sau inserează administratorul real
-- (parola trebuie stocată ca hash SHA-256 hex uppercase, conform IAuthService)
```

> **Notă:** Verificați în tabelele `complexe_sportive`, `terenuri` și `echipamente` că tarifele, orele de funcționare și stocurile corespund bazei sportive reale a beneficiarului.

### 2.4. Configurarea și instalarea Frontend-ului

1. Clonați repository-ul frontend și instalați dependențele:
   ```bash
   git clone https://github.com/Echipa-BCS/Frontend.git
   cd Frontend
   npm ci
   ```
2. Creați fișierul `.env` în rădăcina proiectului frontend cu URL-ul public al API-ului:
   ```env
   VITE_API_BASE_URL=http://localhost:5020
   ```
   *(În producție, dacă backend-ul ascultă pe alt domeniu, actualizați și politica CORS din `src/CampusBooking.API/Program.cs` / reverse proxy).*
3. Pentru rulare în producție, construiți fișierele statice și serviți directorul `dist/` prin Nginx / Caddy / IIS:
   ```bash
   npm run build
   ```
   Pentru pornire rapidă în mod dezvoltare:
   ```bash
   npm run dev
   ```
   Aplicația web va fi accesibilă la `http://localhost:5173` (dev) sau pe domeniul configurat în serverul web.

---

## 3. Ghid de utilizare a aplicației

### 3.1. Autentificare, înregistrare și aspect vizual

- Accesați pagina principală (`/` sau `/login`).
- **Autentificare:** introduceți adresa de e-mail și parola și apăsați **Autentificare**.
- **Înregistrare cont nou:** completați *Nume*, *Prenume*, *Email*, *Parolă* și *Telefon* (opțional). Sistemul atribuie automat rolul în funcție de domeniul adresei de e-mail:
  - `@student.usv.ro` → rol **STUDENT** (**40% reducere** la tariful terenului);
  - `@usm.ro` → rol **PROFESOR** (**20% reducere** la tariful terenului);
  - orice alt domeniu (ex. `@gmail.com`) → rol **USER** (tarif standard, **0% reducere**).
- **Temă vizuală:** din bara de navigare sau din pagina **Contul meu** (`/contul-meu`) puteți comuta între modul **Luminos (Light)**, **Întunecat (Dark)** sau **Sistem**.

---

### 3.2. Ghid pentru Student (`STUDENT` — 40% reducere)

1. **Căutare teren (`/cautare`):**
   - Filtrați terenurile după locație/complex sportiv și tipul sportului (*Fotbal*, *Tenis*, *Baschet*, *Volei*).
   - Selectați terenul dorit și apăsați **Rezervă**.
2. **Alegere interval orar (`/rezervare/interval`):**
   - Selectați data dorită și intervalul orar disponibil (sloturile deja ocupate sau blocate temporar sunt marcate ca indisponibile).
   - La confirmarea intervalului, sistemul blochează temporar terenul timp de **10 minute** (`TEMPORAR_BLOCATA`) și aplică automat **reducerea de 40%**.
3. **Închiriere echipament (`/rezervare/echipament`):**
   - Opțional, adăugați echipamente compatibile cu sportul terenului selectat (ex. rachete de tenis, mingi, veste).
   - Cantitatea este limitată la stocul disponibil; totalul rezervării se recalculează automat.
4. **Plată și confirmare (`/rezervare/plata` → `/rezervare/confirmare`):**
   - Alegeți **Plată o singură ședință** (card / procesare locală) **sau** **Folosește abonament activ** (consumă 1 ședință din abonament).
   - După confirmare, primiți codul unic de rezervare și puteți naviga direct la **Rezervările mele**.
5. **Rezervările mele (`/rezervarile-mele`):**
   - Vizualizați istoricul rezervărilor, echipamentele închiriate și statusul (`TEMPORAR_BLOCATA`, `CONFIRMATA`, `EXPIRATA`, `ANULATA`, `FINALIZATA`).
   - Puteți anula o rezervare activă; stocul echipamentelor și ședința de abonament (dacă s-a plătit cu abonament) sunt restituite automat.
6. **Abonamente (`/abonamente`) și Profil (`/contul-meu`):**
   - Achiziționați pachete `GENERAL_ACCESS` sau `INTERVAL_FIX` cu reducerea aferentă rolului de student și urmăriți ședințele rămase.
   - Din **Contul meu** puteți actualiza numele, prenumele, e-mailul și numărul de telefon.

---

### 3.3. Ghid pentru Profesor (`PROFESOR` — 20% reducere)

Fluxul de utilizare pentru cadrele didactice autentificate cu adresă `@usm.ro` este identic cu cel descris la secțiunea **Student**:
- Căutare și filtrare terenuri (`/cautare`);
- Blocare temporară de 10 minute a intervalului orar (`/rezervare/interval`) cu aplicarea automată a **reducerii de 20%**;
- Adăugare echipament sportiv (`/rezervare/echipament`);
- Plată per ședință sau prin abonament (`/rezervare/plata` și `/abonamente`);
- Vizualizare și anulare rezervări (`/rezervarile-mele`), respectiv editare profil (`/contul-meu`).

---

### 3.4. Ghid pentru Utilizator standard (`USER` — tarif standard)

Utilizatorii înregistrați cu adrese personale (ex. `@gmail.com`) au acces complet la platformă la **tariful orar standard** (0% reducere):
1. Autentificare / înregistrare pe `/`.
2. Căutare terenuri disponibile în `/cautare`.
3. Selectare dată și interval orar în `/rezervare/interval` (blocaj temporar 10 minute).
4. Adăugare opțională de echipament în `/rezervare/echipament`.
5. Finalizare plată (`/rezervare/plata`) prin card sau abonament activ din `/abonamente`.
6. Administrare rezervări (`/rezervarile-mele`) și date personale (`/contul-meu`).

---

### 3.5. Ghid pentru Administrator (`ADMIN`)

Conturile cu rol `ADMIN` au acces la panoul dedicat **Admin** (`/admin`), inaccesibil celorlalte roluri:

1. **Tab Rezervări:**
   - Vizualizați toate rezervările din sistem (filtrate după interval de date, status sau paginare).
   - Puteți **anula** o rezervare sau **actualiza statusul** acesteia (ex. `FINALIZATA`, `ANULATA`).
2. **Tab Terenuri & Blocaje:**
   - Editați detaliile terenurilor (nume, tip sport, acoperit/descoperit, tarif orar standard, durată minimă).
   - Creați sau ștergeți **blocaje de indisponibilitate** (`TerenIndisponibil`) pentru mentenanță, reparații sau competiții universitare; intervalele blocate nu mai pot fi rezervate de utilizatori.
3. **Tab Echipament:**
   - Adăugați echipamente noi asociate unui complex sportiv și unui tip de sport.
   - Modificați denumirea, stocul total și tariful de închiriere pe oră, sau ștergeți echipamentele retrase din uz.
