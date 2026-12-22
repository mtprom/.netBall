# Private comparison session

The production Vite build includes `/trainer.html`. The page contains only a sign-in form until the API returns a session. The existing Vite HTTP proxy cannot serve private sessions. Use a single HTTPS origin with HTTPS to the API as well. The development-only Vite mode `trainer` remains isolated practice with synthetic examples.

1. Offline, pass a bounded sequence of (ScoringTrial, sampling reason, active model version) tuples to `new TrainerStore(path).Prepare(trials)`. Use a new absolute file path in a persistent owner-only directory outside any web root or repository. Preparation refuses to overwrite a session. The source producer owns sampling, anonymity and random order.
2. Configure the API with `Trainer__File` and `Trainer__OwnerToken` via private configuration. Use a unique high-entropy random bearer credential of at least 32 characters. Never put it in Vite configuration, URLs or logs. Missing configuration disables the endpoint. Restart with a replacement token to revoke access.
3. Sign in on the private page. The token stays in memory until sign-out or reload. After an uncertain save, reload the saved session before choosing again. The previous choice accepts a reason and additive quality flags, including after the final pair.
4. Read `new TrainerStore(path).Decisions()` offline to reconstruct the private events. Keep backups private. Each write validates and atomically replaces the entire batch, so use one API process and one writer per file. Multiple replicas and large histories require a transactional store.

The API accepts GET and POST at `/api/private/trainer`. Use the returned opaque revision and a fresh request UUID per change. A choice targets the next zero-based trial index. Feedback omits choice and targets the preceding index. An exact retry of the latest command returns the current state. A stale revision returns 409. Browser requests never specify story identifiers, features or display order.

The synthetic example in `tests/NbaDashboard.Api.Tests/TrainerTests.cs` uses isolated test hosts. Normal API startup may migrate a configured database.
