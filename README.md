# Lucky Draw · container lab

A points-only demo of a small ASP.NET Core 10 game service. This is a separate project. No old game data is imported or modified.

## Run on Windows
1. Start Docker Desktop with Linux containers. Extract the whole folder, including dotfiles, to a new location.
2. Double-click Start.cmd. First run needs internet for container images and NuGet. The script creates a random database password in .env, builds the service and opens http://localhost:5051 after readiness succeeds. Keep this folder and .env for later runs. Never commit that file.
3. Draw a number. Open a private window to see another player. Verify.cmd runs a separate Python container against the API using two test profiles. This adds one round to each test profile. Stop.cmd keeps the database volume.
4. On failure use "docker compose ps" and "docker compose logs --tail 60 api postgres redis". An old volume with a different password needs its original .env. Never delete a volume to fix a password mismatch.

## How a request works
POST /api/game/profile establishes a browser cookie. POST /api/game/play accepts roundId (UUID) and number (1–10). The server derives the player key from the cookie. Each HTTP request gets its own scoped EF Core context. The stateless engine uses an injected number generator. Redis checks for a previous immutable result for the same profile and round. On a miss, PostgreSQL enforces uniqueness on (Player, RoundId) even under concurrent requests. The insert uses parameterized SQL through EF Core. The service reads back the committed winner before caching it for ten minutes. A retry with a different guess returns 409.

GET /api/game/history returns the latest 50 rows. GET /api/game/stats aggregates all player rounds using LINQ. GET /api/health is liveness. GET /api/ready checks database connectivity.

## Show a retry in DevTools
Open Network, draw, then use Replay XHR if available or Copy as fetch and rerun the exact request in your own local console. Check X-Round-Cache for MISS then HIT. A new draw always uses a fresh ID. On a small demo with few retries, the cache may cost more than it saves. Use Verify.cmd for a repeatable check.

Optional outage drill from this folder (temporarily stops this demo's Redis only):
```powershell
docker compose stop redis
try {
    docker compose run --rm --no-deps verify python /verify.py --offline
} finally {
    docker compose start redis
}
```
Expect BYPASS and unchanged correctness. Redis has no persistence. Restart Redis if replacing the underlying database.

## gRPC
The browser uses JSON. A separate read-only HTTP/2 endpoint lets another client discover the minimum, maximum and prize. With grpcurl installed:
```
grpcurl -plaintext -import-path api -proto rules.proto -d "{}" localhost:5052 lucky.Rules/GetRules
```

## Tests and delivery
The build runs eight xUnit cases. The integration script sends 12 parallel requests for the same round, checks replay and conflict handling, profile isolation, stats and Redis. GitHub Actions runs these checks on push and pull request, then saves the tested image as a seven-day artifact for pushes to main. Nothing deploys automatically. The workflow only runs after the project is pushed as a repository root.

## Optional Kubernetes example
k8s/api.yaml is an API-only template. Supply a dedicated empty PostgreSQL database and Redis reachable from the cluster. Provide a Secret named lucky-connections with ConnectionStrings__Game and Redis keys. Load the demo image into the cluster or replace the image tag with your own registry path. Start one replica for schema creation. This example uses EnsureCreated, not versioned migrations. The manifest includes a ClusterIP service and probes. No cluster is required for Compose.

## Limitations
Anonymous profiles follow cookies, not accounts. Local HTTP only, no recovery or real rewards. The two API reads for stats and history do not form a single snapshot. A public service would need authentication, TLS, rate limits, migrations and operational monitoring.

## Interview notes
- Why PostgreSQL? The unique index gives all API instances a common way to resolve a race.
- Why not a lock in C#? A process-local lock cannot protect independent replicas.
- Why return the stored outcome? Two simultaneous requests can generate different candidates. Only the committed result counts.
- What was tested? Distinguish code review, local tests you actually ran and planned checks. Explain where AI assisted you.
