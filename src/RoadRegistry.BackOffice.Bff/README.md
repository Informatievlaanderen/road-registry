# RoadRegistry.BackOffice.Bff

The backend for frontend (BFF) of the Road Registry portal. It logs users in at ACM/IDM and keeps their tokens, so
those never reach the browser. The browser only holds a session cookie that script cannot read.

```
browser  ->  BFF  ->  public API  ->  BackOffice API
```

## What it does

| Endpoint | |
|---|---|
| `GET /api/auth/login?returnTo=/path` | A page the browser goes to. Redirects to ACM/IDM (authorization code flow with PKCE). |
| `GET /api/auth/callback` | Where ACM/IDM sends the browser back. Starts the session and redirects to `returnTo` in the portal. |
| `POST /api/auth/logout` | Ends the session. Answers with `logoutUrl`, where the portal sends the browser to log out of ACM/IDM too. |
| `GET /api/me` | The claims of the logged in user, or 401. |
| `GET /health` | For the load balancer. |
| anything in `PublicApi:AllowedPathPrefixes` | Sent on to the API with the token of the user added. Anything else is a 404. |

Every call except the login, the callback and the health check must carry an `X-Requested-With` header, and an
`Origin` - when the browser sends one - that is the portal.

## Switching it on

The portal uses the BFF when `FeatureToggles__UseBff` is `true` and `BFF_ENDPOINT` is the address of the BFF. With
the toggle off the portal works as before and the BFF is not called at all. With the toggle on, logging in with an
API key is no longer possible: ACM/IDM is the only way in.

## Configuration

Settings are read from `appsettings.json` and from environment variables (`Portal__BaseUrl` for `Portal:BaseUrl`).
The BFF refuses to start when a required setting is missing and says which one.

| Setting | Required | |
|---|---|---|
| `Bff:PublicBaseUrl` | behind a load balancer | The public address of the BFF, e.g. `https://bff.wegen.vlaanderen.be`. The callback address registered at ACM/IDM is this plus `/api/auth/callback`. |
| `Portal:BaseUrl` | yes | The portal, e.g. `https://backoffice.wegen.vlaanderen.be`. The only origin that may call the BFF. |
| `IdentityProvider:Authority` | yes | `https://authenticatie-ti.vlaanderen.be/op` (test, staging) or `https://authenticatie.vlaanderen.be/op` (production). |
| `IdentityProvider:ClientId` | yes | The client of the BFF at ACM/IDM. |
| `IdentityProvider:ClientSecret` | yes | Secret. |
| `IdentityProvider:Scopes` | | `offline_access` is what makes ACM/IDM hand out a refresh token; without it a session ends after an hour. |
| `IdentityProvider:Retry:MaxRetries` | | How many times a call to ACM/IDM is sent again when it answers 429. Default 3, waiting 0.5, 1 and 2 seconds, or what ACM/IDM asks for in `Retry-After` (at most `Retry:MaxDelayInMilliseconds`, default 5000). |
| `IdentityProvider:Retry:MaxRevocationRetries` | | How many times withdrawing a token at logout is tried again when ACM/IDM is in trouble. Default 2. |
| `IdentityProvider:PostLogoutRedirectUri` | | Defaults to `Portal:BaseUrl`. Must be registered at ACM/IDM. |
| `Session:LifetimeInMinutes` | | How long a session lasts without activity. Default 60. |
| `Session:Store` | | `DynamoDb` (default) or `InMemory` (local development only). |
| `Session:DynamoDb:TableName` | with DynamoDb | See below. |
| `ApiToken:Mode` | | `RoadRegistryJwt` (default) or `TokenExchange`. |
| `ApiToken:RoadRegistryJwt:SharedSigningKey` | with RoadRegistryJwt | Secret. The same value as `OpenIdConnectOptions:JwtSharedSigningKey` of the BackOffice API. |
| `ApiToken:RoadRegistryJwt:Issuer`, `:Audience` | with RoadRegistryJwt | The same values as `OpenIdConnectOptions:JwtIssuer` and `:JwtAudience` of the BackOffice API. |
| `ApiToken:RoadRegistryJwt:ExpiresInMinutes` | with RoadRegistryJwt | |
| `ApiToken:TokenExchange:Audience` or `:Resource` | with TokenExchange | Exactly one of both: the client id or the registered address of the API at ACM/IDM. |
| `PublicApi:BaseUrl` | yes | The public API, e.g. `https://api.basisregisters.vlaanderen.be`. |
| `PublicApi:ApiKey` | on every environment | Secret. The API key of the BFF at the public API, sent as `x-api-key` with every call. Without it all users of the portal together share the rate limit for anonymous callers (429). One key per environment. |

### The DynamoDB table

- partition key `SessionId` (string)
- TTL on the attribute `ExpiresAt`
- encryption at rest
- the task role needs `GetItem`, `PutItem`, `UpdateItem` and `DeleteItem`

Besides one item per session the table holds one item, `dataprotection-keys`, with the keys that encrypt the cookie
and the stored tokens. It is what lets two instances read each other's cookies. It has no `ExpiresAt` and must not be
removed: without it everyone is logged out.

### The two ways to get a token for the API

`RoadRegistryJwt` builds the token the BackOffice API hands out itself today after a login from the portal. It works
without anything new at ACM/IDM. `TokenExchange` has ACM/IDM exchange the access token of the user for one meant for
the API (RFC 8693), which the API then checks at ACM/IDM. It has only been run against a stand-in for ACM/IDM so far.

## Run a single instance

Run the BFF with a desired count of 1 and without autoscaling.

Sessions, cookies and the data protection keys are in DynamoDB and work across instances. Renewing the tokens of a
session does not: the lock that makes sure a session is renewed by one request at a time (`KeyedLock` in
`SessionTokenService`) lives in the memory of one instance. A refresh token of ACM/IDM works exactly once, so when two
instances renew the same session at the same moment, ACM/IDM refuses the second one and the BFF ends the session. The
user is logged out for no reason.

This can only happen at the moment a session needs new tokens, about once an hour per session. During a rolling
deployment the old and the new task run side by side for a short while, so a user can be hit by it then; they have to
log in again.

A single instance is enough for the load: the BFF only forwards calls. When the task is lost the portal cannot be used
until a new one has started; the sessions are kept, as they are in DynamoDB.

To run more than one instance, replace the lock by one that all instances share, for example an item per session in
DynamoDB, taken with a conditional write and given a short TTL.

## Running it locally

A stand-in for ACM/IDM is part of `docker-compose.yml`: an IdentityServer on `http://localhost:5050`, set up in
`docker/identity-server`.

```
docker compose up -d identity-server
dotnet run --project src/RoadRegistry.BackOffice.Bff --environment development --urls http://localhost:10012
```

Then start the BackOffice API (port 10002) and the portal (port 1234) with `VUE_APP_FEATURETOGGLES_USEBFF=true` in
`.env.development`, and log in with one of the users of `docker/identity-server/users.json`. The password is the
user name.

| User | |
|---|---|
| `admin` | role admin |
| `editeerder` | role editeerder |
| `inwinner` | role editeerder, target group EA |
| `lezer` | role lezer |

`appsettings.development.json` points at this identity provider and at the local BackOffice API, and keeps the
sessions in memory: restarting the BFF logs everyone out.

What differs from ACM/IDM:

- Logging out ends at a page of the identity server instead of back in the portal. It only sends the browser back
  when it gets the ID token of the user, which the BFF keeps to itself.
- Access tokens last 5 minutes, so renewing them can be seen without waiting an hour.
- Token exchange is not available.