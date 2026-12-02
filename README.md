#  AI-támogatott incidenskezelő rendszer

A projekt célja egy többfelhasználós incidenskezelő rendszer megtervezése és megvalósítása, amely egy szimulált informatikai környezetből érkező technikai eseményeket fogad, feldolgoz, összekapcsol és incidensekké szervez. A rendszer támogatja az incidensek életciklusát, prioritását, jogosultságkezelését, keresését és auditálható történetét. A fejlesztés során kiemelt mérnöki feladat az ismételten vagy nem megfelelő sorrendben érkező események, az egyidejű módosítások és adatkonzisztencia, valamint a részleges meghibásodások kezelése. A rendszer része egy AI-alapú incidensasszisztens, amely 3–5, a rendszer által biztosított funkció segítségével tényleges incidens- és eseményadatokat kérdez le, ezek alapján összefoglalót, lehetséges okokat és vizsgálati javaslatokat készít strukturált formában. Az AI nem autonóm döntéshozó: működésének kontrolláltnak, jogosultságérzékenynek és visszakövethetőnek kell lennie. A projekt része a szimuláció, az automatizált tesztelés, az AI működésének kiértékelése, a műszaki dokumentáció és a rendszer bemutatása. 

---

## Build via docker compose

> `.env` must contain `MSSQL_SA_PASSWORD` and `JWT_KEY`

### Development version
```
docker compose up --build

# If already built
docker compose up
```

Ports exposed:
- Frontend: http://localhost:5173
- Backend API: http://localhost:5041
- Simulation: http://localhost:5161
- MSSQL: localhost,1433

#### Live builds
Runs the backend and simulation from your working tree with `dotnet watch`; source changes rebuild automatically.
```
    docker compose -f docker-compose.live.yml up -d
```

### Production version
```
    docker compose -f docker-compose.yml up --build
```

Ports exposed:
- Frontend: http://localhost:80
- Simulation: http://localhost:5161

(backend and db are not exposed to the host in production)

## Simulation scenarios

Scenarios are JSON files in `szimulacio/backend/Scenarios`. They are loaded and checked when the simulator starts; only one scenario can run at a time.

```
# List scenarios
curl http://localhost:5161/api/Simulator/scenarios

# Start a scenario
curl -X POST http://localhost:5161/api/Simulator/scenarios/service-outage/start
```

| Id | What it shows |
|----|---------------|
| `service-outage` | 22.1 web-portal reports errors, then goes down |
| `shared-database-failure` | 22.2 postgres-main fails and every service using it reports errors |
| `gradual-performance-degradation` | 22.3 orders-api response time and error rate rise step by step |
| `transient-failure-recovery` | 22.4 payment-gw has a short problem and recovers |
| `event-processing-error` | 22.5 one valid event, then broken events that end up on the Rejected page |
| `duplicate-and-out-of-order-events` | 22.6 duplicate, late and out-of-order events |
| `payment-outage` | payment-gw slows down, goes down, then recovers |

A scenario has `id`, `name`, `description` and `steps`. The `description` is added to every event payload as `scenarioDescription` and shown in the description of the incident it creates.

Step fields:
- `delaySeconds`: wait before sending the step
- `serviceCode`, `eventType`, `severity`, `summary`, `payload`, `correlationKey`: the event to send
- `occurredAtOffsetSeconds`: event time relative to the scenario start (negative = in the past); without it the event time is the send time
- `repeatOfStep`: send the event of an earlier step again (0-based index)
- `rawBody`: send this body as it is, without checks; a JSON object for invalid events, a string for broken JSON
