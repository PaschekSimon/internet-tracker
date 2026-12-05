# Backend

A Spring Boot service that logs in to the router and will expose its data to the
[web dashboard](../web-dashboard). It is a work in progress.

## Run

You need Java 25 and Maven.

```powershell
mvn spring-boot:run
```

`src/main/resources/application.properties` is git-ignored, so create your own if you need
settings.

## API

| Method | Path | What it does |
| --- | --- | --- |
| `POST` | `/login` | Forwards a login request to the router and reads the session cookie |

CORS allows `http://localhost:5173`, the Vite dev server of the web dashboard.

## Code layout

Package `at.paschek`:

| Path | Role |
| --- | --- |
| `BackendApplication` | Spring Boot entry point |
| `config/CorsConfig` | CORS for the dashboard |
| `controller/AuthController` | `POST /login` |
| `services/AuthService` | Calls the router's `goform` API with Spring's `RestClient` |
| `dto/AuthRequest`, `dto/AuthResponse` | Login request and response |

The router API (login hashing, endpoints, fields) is described in the repository's
[`CLAUDE.md`](../CLAUDE.md#router-api-zte-mf282--dreitube).
