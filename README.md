# Campus Sports Booking — Backend (.NET 10)

API REST pentru aplicația **SportUniverz** (rezervare terenuri sportive universitare, închiriere echipamente, abonamente, plăți și panou de administrare).

## Structura soluției (`CampusBooking.slnx`)

- `src/CampusBooking.API` — ASP.NET Core Web API (Swagger la `/`, endpoint de stare `/health`, rulează implicit pe `http://localhost:5020`)
- `src/CampusBooking.Infrastructure` — `AppDbContext` (EF Core 9 + `Pomelo.EntityFrameworkCore.MySql`), entități, DTO-uri, configurări Fluent API, migrații și servicii de business
- `tests/CampusBooking.Tests` — suită de teste de integrare și concurență xUnit + `WebApplicationFactory<Program>` + `Testcontainers.MySql`

## Cerințe preliminare

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- Docker Desktop (pentru baza de date MySQL 8.0 și testele de integrare) sau o instanță locală de MySQL 8.0

## Pornire rapidă

1. Pornește containerul MySQL 8.0 (`campus-mysql` pe portul `3306`, baza de date `campus_db`):
   ```bash
   docker compose up -d
   ```
2. Restaurează tool-ul local `dotnet-ef` și compilează soluția:
   ```bash
   dotnet tool restore
   dotnet build CampusBooking.slnx
   ```
3. Pornește API-ul (aplică automat migrațiile și populează datele inițiale prin `DbSeeder`):
   ```bash
   dotnet run --project src/CampusBooking.API
   ```
   - Swagger UI: `http://localhost:5020/`
   - Health check: `http://localhost:5020/health`

## Conturi demo (seed automat)

| Rol | Email | Reducere |
| --- | --- | --- |
| `STUDENT` | `alex.popescu@student.usv.ro` | 40% |
| `PROFESOR` | `ion.ionescu@usm.ro` | 20% |
| `USER` | `user@gmail.com` | 0% |
| `ADMIN` | `admin@campusbooking.ro` | — |

## Principalele endpoint-uri API

- **Autentificare & Profil**: `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/me`, `GET/PUT /api/profile`
- **Catalog & Disponibilitate**: `GET /api/complexe-sportive`, `GET /api/terenuri`, `GET /api/echipamente`, `GET /api/rezervari/availability`
- **Rezervări & Plăți**: `POST /api/rezervari/temporary`, `POST /api/rezervari/{rezervareId}/echipamente`, `POST /api/plati/single-session`, `POST /api/plati/subscription`, `GET /api/bookings`, `PUT /api/bookings/{id}/cancel`
- **Abonamente**: `GET /api/subscriptions`, `POST /api/subscriptions/purchase`
- **Admin (`ADMIN`)**:
  - `GET /api/admin/terenuri/blocaje`, `POST /api/admin/terenuri/{terenId}/blocaj`, `DELETE /api/admin/terenuri/blocaje/{blocajId}`, `PUT /api/admin/terenuri/{terenId}`
  - `GET /api/admin/rezervari`, `PUT /api/admin/rezervari/{id}/cancel`, `PUT /api/admin/rezervari/{id}/status`
  - `GET/POST /api/admin/echipamente`, `PUT/DELETE /api/admin/echipamente/{id}`

## Rulare teste xUnit

Testele din `tests/CampusBooking.Tests` verifică endpoint-urile de admin, compatibilitatea echipamentelor per teren/sport, migrațiile și tranzacțiile `IsolationLevel.Serializable`:

- **Cu Docker pornit** (`Testcontainers.MySql` pornește automat un container MySQL 8.0 izolat):
  ```bash
  dotnet test CampusBooking.slnx --logger "console;verbosity=detailed"
  ```
- **Fără Docker**, folosind o bază de date dedicată al cărei nume se termină cu `_test`:
  ```powershell
  $env:TEST_DB_CONNECTION_STRING="Server=localhost;Port=3306;Database=campus_db_test;User=root;Password=root;"
  dotnet test CampusBooking.slnx --logger "console;verbosity=detailed"
  ```
