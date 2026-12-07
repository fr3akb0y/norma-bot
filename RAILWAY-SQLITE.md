# Railway SQLite setup for Norma

Norma now stores its persistent state in a single SQLite file instead of PostgreSQL.

## Local development

No database configuration is required. By default Norma creates:

`data/norma.db`

next to the built application.

You can optionally override the file location with the .NET configuration key:

`Database:Path`

or the environment variable:

`Database__Path`

## Railway

1. Keep `norma-bot` as the application service.
2. Add a Railway Volume and attach it to `norma-bot`.
3. Set its mount path to `/data`.
4. No database variable is required. Railway automatically provides `RAILWAY_VOLUME_MOUNT_PATH`, and Norma creates `norma.db` inside that directory.
5. Deploy `norma-bot`.
6. Check the deployment log. It should contain a line similar to:

   `SQLite database: /data/norma.db`

7. Run the normal setup commands again (`!setuproles`, `!setuphoyo`, `!setupgame`, etc.) because this is a fresh database unless old data is migrated manually.
8. Restart/redeploy the service once and confirm the configuration is still present. This verifies the volume is persistent.
9. Only after that, delete the old PostgreSQL service and its Postgres volume.

## Notes

- Do not mount the volume over `/app`; mount it at `/data`.
- The SQLite database and its `-wal`/`-shm` sidecar files are ignored by Git.
- `DATABASE_URL` is no longer read by Norma.
