# Water Abstraction Licence Extractor

## Pre-reqs

- Have Brew installed
- Install npm (can do via Brew)
- Install dotnet
- Run the following to install Tesseract;

```brew install tesseract```

- Have an instance of PostgreSQL running, e.g.

```
docker run -d \
 --name postgres-dev \
 -e POSTGRES_PASSWORD=EnvironmentAgency1 \
 -e POSTGRES_USER=ea \
 -e POSTGRES_DB=wale \
 -p 5432:5432 \
 -v postgres-data:/var/lib/postgresql \
 postgres:18
```

Example 'PostgresConnectionString' app settings;
`
  "POSTGRESQL_HOST": "localhost",
  "POSTGRESQL_PORT": "5432",
  "POSTGRESQL_DBNAME": "wale",
  "POSTGRESQL_USERNAME": "ea",
  "POSTGRESQL_PASSWORD": "EnvironmentAgency1"
`

To run migrations, use the WALE.Tools.Database.PostgreSQL.MigrationRunner tool.
It now takes an optional command:

- `up` (default): apply all unapplied migrations. It warns if the database has applied migrations that aren't in the current code (usually from another branch).
- `list`: list migrations and whether each is applied.
- `down <version>`: revert every applied migration with a version above `<version>`.
- `revert-branch [base-ref] [--yes]`: revert the applied migrations that are in the current code but not on `base-ref` (default `origin/main`). It lists them and asks for confirmation unless `--yes` is passed. Local only: it reads `base-ref` with git.

e.g. `dotnet run --project Tools/WALE.Tools.Database.PostgreSQL.MigrationRunner -- down 105`

### Adding a migration

Version new migrations by timestamp, not the next number, so they don't clash with migrations on other branches. See `202612071200_TimestampedMigrationExample.cs`:

- Attribute: `[TimestampedMigration(2026, 12, 7, 15, 30, "Description")]` (UTC; version `yyyyMMddHHmm`)
- File name: `yyyyMMddHHmm_MigrationName.cs`

Migrations 1–105 keep their sequential numbers. FluentMigrator applies any unapplied migration, even one older than the latest applied, so branches can merge in any order. `MigrationVersionTests` fails if two migrations share a version or a new one isn't timestamped.

### Switching branches

Migrations from another branch stay applied after you switch, and the runner can't revert them because their code isn't on the current branch. Before switching away from a branch with new migrations, revert them while still on that branch:

```
git fetch origin main
dotnet run --project Tools/WALE.Tools.Database.PostgreSQL.MigrationRunner -- revert-branch
```

This reverts exactly the migrations that aren't on main, whatever their timestamps. If you've already switched, check the old branch out again and run it, or re-clone the database (see below).

## Cloning a database (e.g. deployed dev -> local)

Use the WALE.Tools.Database.PostgreSQL.Cloner tool. It copies the schema and data from a SOURCE database onto a TARGET database.
**The target database is dropped and recreated**, and created if it doesn't already exist.

- Requires Docker to be running. `pg_dump`/`pg_restore` run inside a throwaway `postgres:18` container, so you don't need local Postgres client tools.
- Configure it with user secrets (or env vars) using `SOURCE_POSTGRESQL_*` and `TARGET_POSTGRESQL_*` keys (`HOST`, `PORT`, `DBNAME`, `USERNAME`, `PASSWORD`). `localhost` hosts are reached from the container via `host.docker.internal`, so a tunnelled source on localhost works.
- Before it changes anything, you're asked to type the target database name. If the target host isn't local, you must also type the target host name.
- Ownership and grants aren't copied (`--no-owner --no-privileges`), so the restored objects are owned by the target user.
- `INCLUDE_NALD` (default `true`): set it to `false` to keep the target's existing `nald` schema. With `false`, every other schema is dropped and replaced, and `nald` is neither dropped nor copied. If the target DB doesn't exist yet, it's created without `nald`. The tool won't proceed if anything in `nald` depends on a schema it would drop. The migration history (`VersionInfo`) still comes from the source, so any `nald` changes made by migrations may be missing locally.
- `PARALLEL_JOBS` (default: CPU count, capped at 8) sets how many parallel jobs pg_dump and pg_restore use. The dump is staged in a temporary Docker volume, which is removed afterwards.
- `RUNS_PER_DOCUMENT_TYPE` (default `3`; `0` = a full clone of everything) limits run-scoped data to the newest N finished process runs (`end_date_time_utc` set) per `document_type`. Unfinished runs are skipped because the portal doesn't list them:
  - Tables with a `process_run_id` column, and their child tables (by FK, plus `match` and `licence_set_type`), are cut down to those runs. They're streamed straight from source to target, so they don't take space in the dump.
  - Verifications (`licence_section_verification` and its backup tables) and tables with no link to a run are copied in full.
  - The licence list read model (`licence_list_item*`) is created empty. Regenerate it locally after cloning.
  - `page_screenshot` and `page_screenshot_thumbnail` are created empty, and `image_on_page` rows are copied with empty `data`. Image bytes are served from S3, so your local API needs access to the dev assets bucket.
  - Before you confirm, the prompt lists the selected run ids and how each table will be handled.

## Generating TypeScript client
(Requires NSwag CLI to be installed on your machine - `dotnet tool install --global NSwag.ConsoleCore`)
This codegen is used to generate a TypeScript client for the API, so that we can easily consume it from the frontend.
- Run the WALE.Api project
- Open a terminal in the following directory:
  - `/WALE.Portal/src/api/generated`:
- Run this command:
  - `dotnet nswag openapi2tsclient /input:http://localhost:8080/openapi/v1.json /output:apiClient.ts`

## Running the web portal
(Requires Node.js to be installed on your machine)
- Run the WALE.Api project – this is the backend for the web portal
- Open a terminal in the WALE.Portal directory
- Run `npm install` (only needs to be done once)
- Run `npm run dev`