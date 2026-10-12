# Web gateway and server architecture

## Request route

```text
Client PC: browser JavaScript / browser extension / optional TrackingAgent
    HTTPS → public web server (AdminWeb or ParticipantWeb)
        /api/* gateway or Razor Pages server-side HttpClient
            HTTPS → internal application server (CognitiveLoad.Api)
                PostgreSQL/TCP → database server
```

AdminWeb, ParticipantWeb, and API remain independent processes and can run on separate machines. A public web server can host both web applications. `/api/hosted/*` endpoints implemented by ParticipantWeb continue to run locally; the catch-all gateway only handles routes not implemented locally.

The gateway uses a fixed upstream HttpClient from server configuration. It forwards request method, query, JSON body, experiment access header and scoped bearer token. Authentication cookies are forwarded by AccountApiHandler. Responses preserve status, JSON/CSV content, download filename and Retry-After. Absolute API Location headers are rewritten to public relative paths. Client-supplied gateway and forwarding headers are not trusted. The internal origin is never embedded in page models or browser bundles.

## Configuration

| Setting | Where | Purpose |
|---|---|---|
| `Api__InternalBaseUrl` | AdminWeb and ParticipantWeb | Internal API HTTPS origin, e.g. `https://application.internal:7234` |
| `Api__GatewayKey` | Both web applications, secret store/environment | Server-to-server gateway credential |
| `Gateway__Key` | API, secret store/environment | Same credential; required in Production; when set, direct `/api/*` calls without it return 403 |
| `ConnectionStrings__CognitiveLoadDatabase` | API only | PostgreSQL connection; keep production password outside source control |
| `Accounts__KeyDirectory` | API and both web applications | Shared persisted Data Protection key ring, securely mounted on all hosts |
| `Accounts__CookieDomain` | API and both web applications | Shared public cookie domain when public web hosts differ, e.g. `.study.example.org` |
| `Accounts__AdministratorUrl`, `Accounts__ParticipantUrl`, `Accounts__PublicUrl` | API; relevant web settings | Public web addresses for navigation and email links |
| `ParticipantWeb__BaseUrl` | AdminWeb | Public ParticipantWeb address |
| `AdminWeb__BaseUrl` | ParticipantWeb | Public AdminWeb address |
| `HostedInterfaces__Origin` | API | Public ParticipantWeb origin used for telemetry origin validation |
| `ForwardedHeaders__KnownProxies__0` (and subsequent indices) | API | Trusted web proxy IPs for forwarded client IP and HTTPS scheme |
| `PARTICIPANT_WEB_ORIGIN` | Extension build environment | Public HTTPS ParticipantWeb origin compiled into the extension; default `https://localhost:7016` |
| `TrackingAgent__TelemetryApiOrigin`, `TrackingAgent__ApiBaseUrl` | TrackingAgent | Public ParticipantWeb gateway origin; default `https://localhost:7016` |

Build the extension with `PARTICIPANT_WEB_ORIGIN` set, and update its manifest `host_permissions`, `externally_connectable.matches`, and discovery `content_scripts.matches` to the public ParticipantWeb hostname. Those permissions concern the web gateway, not the internal application server. The existing optional HTTPS target-site permissions remain necessary for External experiments.

Keep the API on a private network/listen address and allow ingress only from the web server. The gateway key adds an application-level check; it does not replace network isolation. Development accepts missing keys for local API integration tests, but the product client still routes through the web applications. Local verification can enable matching ephemeral keys to prove direct calls are rejected. Use real certificates in deployment; no TLS verification bypass was added to product code.

## Authentication and data integrity

Browser requests that change account/admin/invitation data require the web application's antiforgery token (`/account-api/csrf`, header `X-CSRF-TOKEN`). The server-side handler obtains the API's antiforgery token separately and forwards authentication and Set-Cookie headers. Razor Pages keep their existing antiforgery protection. Scoped session and producer bearer credentials are preserved for public lifecycle and telemetry operations. Identity security-stamp validation, invitation transaction retries, ownership checks and participant profile requirements remain enforced on the API side through Application interfaces.

Telemetry body limits are enforced at both hops: 512 KiB for batches and 1 MiB for calibration artifacts. Client aborts cancel upstream operations. Upstream failures return 502/504; producer outboxes retain their existing retry and idempotency behavior.

## Direct project dependencies

```text
Domain        → none
Contracts     → none
Application   → Domain
Infrastructure→ Application, Domain
Bootstrapper  → Application, Infrastructure
API           → Application, Contracts, Bootstrapper
AdminWeb      → Contracts
ParticipantWeb→ Application, Contracts, Domain
TrackingAgent → Contracts
```

Application owns service request/result models in `Models` and `Accounts`. It has no Contracts reference. Transport DTOs remain in Contracts; API mapping converts them explicitly at the boundary. API endpoints and access middleware depend on Application interfaces, not DbContext or infrastructure account types. Bootstrapper wires Identity, Infrastructure implementations, health checks and legacy ownership startup; Infrastructure contains their implementations. Persistence exceptions are translated to an Application exception before API error rendering. There are no dependency cycles.

## Verification

- Architecture tests enforce no Application→Contracts, no direct API→Infrastructure, no API DbContext access, and an acyclic project graph.
- Gateway tests cover fixed upstream selection, payload/credential forwarding, response/Location preservation, antiforgery rejection and telemetry size limits.
- API integration tests use isolated PostgreSQL schemas and cover existing experiment, account, invitation, metric and telemetry behavior.
- Browser accounts E2E performs setup through the public gateway and records browser network events to reject any direct request to the local internal API port.

The initial source checkpoint is commit `8a9f566`. Compiled bundles, model binaries, local key rings, mail output and local credentials are not part of the checkpoint. EF migration source and migration metadata are retained because they are required to recreate the working database schema.
