# DuoVita.Migrations

EF Core migrations for the synthetic 001 slice plus the startup runner used by the API, worker and
the `MIGRATIONS_IMAGE` container.

## Regenerate the idempotent SQL bundle

```powershell
$env:DOTNET_ROOT='C:\Users\alexey\.dotnet'
$env:Path="$env:DOTNET_ROOT;$env:Path"
C:\Users\alexey\.dotnet\dotnet.exe ef migrations script --idempotent `
  --project src\DuoVita.Migrations\DuoVita.Migrations.csproj `
  --startup-project src\DuoVita.Migrations\DuoVita.Migrations.csproj `
  --output src\DuoVita.Migrations\Sql\duovita-idempotent.sql
```

The startup runner applies EF migrations through the migration history table (idempotent) and then
verifies/installs the official Orleans ADO.NET schema. Re-running the migrations image is safe.

## Container entry point

`docker run --rm --network <compose-network> -e ConnectionStrings__DuoVita='<postgres connection string>' <migrations-image>`

The process exits 0 when the database is already up to date.
