# Local Testing

Norma now uses SQLite for persistent storage.

No local database server is required. If no database path is configured, the bot creates:

`data/norma.db`

next to the built application.

To override the location locally, set either:

- configuration key `Database:Path`
- environment variable `Database__Path`

The SQLite database is ignored by Git.
