# Simple Review App: design

Status: draft for review, revision 2, 2026-12-28. Nothing in this document is built yet.

## 1. Summary

Signed-in users rate things from 1 to 5 stars, write a review, and attach photos or videos. Anyone can read reviews. Version 1 covers products and restaurants.

The app is expected to grow to more categories (universities, movies), "best near me" suggestions and AI answers based on reviews. The main goal is to learn how a complete system is built, so the design leaves room for these without building them early. Section 3 shows how.

The design is a **modular monolith plus background workers**: one ASP.NET Core app that serves the API and the Angular app, and one Azure Functions app for slow work. Everything the web app does is stateless, so it scales by adding instances.

| Decision | Choice | Why |
|---|---|---|
| Architecture | Modular monolith + Functions worker | One deployable to learn and debug. Microservices would add network failure modes without a team or load that needs them. |
| Frontend | Angular 22, standalone, signals | Matches the project already created |
| Backend | ASP.NET Core on .NET 11, EF Core | Matches the project already created |
| Sign-in | Microsoft Entra External ID, cookie session held by the API | No passwords to store, and no tokens in browser JavaScript |
| Database | Azure SQL Database | Relational data, JSON attributes, map distance and AI vectors in one database |
| Categories | Rows in a table, not classes in code | A new category needs configuration, not a schema change |
| AI | Microsoft Foundry, behind our own interfaces | Models can be swapped; the app still works with AI turned off |
| Environments | Dev, QA, Stage, Prod | One build is promoted through all four |
| Files | Azure Blob Storage, uploaded directly from the browser | Large videos never pass through the API |
| Messaging | Azure Service Bus with a transactional outbox | A saved review can't lose its follow-up work |
| Cache | `HybridCache`: in-memory first, Azure Managed Redis later | Same code in both cases |
| Infrastructure | Bicep + GitHub Actions | Repeatable, and can be torn down to save money |

## 2. Requirements

**Functional**

- Sign up, sign in, sign out.
- Add a product (name + URL) or a restaurant (name + location). The app reuses an existing entry instead of creating a duplicate.
- Rate 1–5 stars, with optional review text. One review per user per item; the author can edit or delete it.
- Attach up to 5 photos or 1 video per review.
- Browse, search and sort items. See the average rating and star breakdown.

**Planned growth** (designed for now, built in later phases)

- New categories such as universities and movies.
- "Best in my locality", by category.
- Review summaries, and questions answered from reviews with links to the sources.
- Personal recommendations, once there is enough activity to learn from.

**Quality targets** (assumptions to size the design; change them if you disagree)

| Area | Target |
|---|---|
| Read latency | p95 under 300 ms at the API |
| Traffic mix | About 95% reads, 5% writes |
| Freshness | Your own review shows immediately; the average may lag by a few seconds |
| Media limits | Image 10 MB; video 100 MB, MP4 |
| Accessibility | WCAG 2.2 AA; the star control works by keyboard |

**Out of scope for v1:** a report-abuse queue, comments on reviews, following users, personal recommendations, video transcoding, multi-region.

## 3. Designing for growth

The rule: **build now only what is expensive to change later**. Everything else can be added when its phase arrives.

| Future need | In place from phase 1 | Added later |
|---|---|---|
| New categories | `Categories` table, JSON attributes, forms built from the category definition | A category row and its attribute schema |
| "Best near me" | Map point and locality on each item; optional locality on each review | Ranking score, distance search, map |
| AI summaries and questions | `ReviewChanged` events; review text kept separate from ratings | New event subscribers, vector table, assistant API |
| Moderation | `Status` on every review | Automatic checks |
| Several environments | All settings from configuration, none in code | Bicep parameter file per environment |
| Personal recommendations | Nothing | Consent-based activity log, then a recommendation model |

Events make this work. Each new feature subscribes to something that already happens, so the code that saves a review doesn't change:

```mermaid
flowchart LR
    save[Review saved,<br/>edited or deleted] --> topic[[Service Bus topic<br/>ReviewChanged]]
    topic --> rating[Rating summary<br/>phase 2]
    topic --> moderation[Moderation<br/>phase 8]
    topic --> embed[Embeddings<br/>phase 8]
    topic --> summary[AI summary<br/>phase 8]
```

## 4. System context

```mermaid
flowchart LR
    visitor([Visitor<br/>reads reviews])
    member([Member<br/>rates and reviews])
    moderator([Moderator<br/>removes bad reviews])
    app[Simple Review App]
    idp[Microsoft Entra<br/>External ID]
    visitor --> app
    member --> app
    moderator --> app
    app -->|OpenID Connect| idp
```

## 5. Azure architecture

This is the scaled-out target. Section 15 gives the cheap version to start with.

```mermaid
flowchart TB
    browser[Browser<br/>Angular app]

    subgraph edge[Edge]
        fd[Azure Front Door<br/>CDN + WAF]
    end

    subgraph compute[Compute]
        web[App Service<br/>ASP.NET Core API + Angular files<br/>autoscaled]
        fn[Azure Functions<br/>Flex Consumption worker]
    end

    subgraph data[Data]
        sql[(Azure SQL<br/>Database)]
        redis[(Azure Managed<br/>Redis)]
        blob[(Blob Storage<br/>quarantine + media)]
    end

    subgraph messaging[Messaging]
        sb[[Service Bus]]
        eg[Event Grid]
    end

    idp[Entra External ID]
    ai[Microsoft Foundry<br/>chat + embedding models<br/>phase 8]

    browser -->|HTTPS| fd
    fd --> web
    browser -->|sign-in| idp
    browser -->|direct upload,<br/>short-lived SAS| blob
    web --> sql
    web --> redis
    web -->|outbox publisher| sb
    blob -->|blob created| eg
    eg --> sb
    sb --> fn
    fn --> sql
    fn --> blob
    fn -->|embeddings,<br/>summaries| ai
    web -->|assistant| ai
```

Supporting services, left out of the diagram for clarity:

- **Managed identity**: every service-to-service call uses it, so there are no connection-string passwords.
- **Key Vault**: only for what can't use a managed identity, such as the sign-in client credential.
- **Application Insights**: traces, metrics and logs through OpenTelemetry.

### Why these services

| Need | Chosen | Considered | Reason |
|---|---|---|---|
| Web hosting | App Service | Container Apps, AKS | Simplest for one web app, with deployment slots and autoscale. Docker isn't needed. |
| Background work | Functions, Flex Consumption | Worker inside App Service | Scales with queue length, and to zero when idle |
| Messaging | Service Bus | Storage Queues | Dead-letter queue, topics, and sessions for ordering |
| File events | Event Grid → Service Bus | Blob polling | Push-based; the queue adds retries |
| Identity | Entra External ID | Azure AD B2C, ASP.NET Core Identity | B2C closed to new customers on 1 May 2025. Identity would mean owning passwords and resets. |
| AI models | Microsoft Foundry | Calling model vendors directly | Managed identity, Azure billing and a choice of models |
| Vector search | Azure SQL vectors | Azure AI Search | No second data store to keep in sync. Move to AI Search if relevance or load needs it. |
| Cache | Azure Managed Redis | Azure Cache for Redis | The older service is being retired and no longer accepts new instances |

## 6. Backend structure

Dependencies point inwards: the domain knows nothing about EF Core or Azure.

```mermaid
flowchart TB
    server[SimpleReviewApp.Server<br/>endpoints, auth, middleware]
    worker[SimpleReviewApp.Worker<br/>Functions triggers]
    infra[Infrastructure<br/>EF Core, Blob, Service Bus, AI]
    application[Application<br/>use cases, validation, interfaces]
    domain[Domain<br/>entities and rules]

    server --> application
    worker --> application
    server -.->|DI registration only| infra
    worker -.->|DI registration only| infra
    infra --> application
    application --> domain
```

Inside Application, code is grouped by feature (`Catalog`, `Reviews`, `Media`, `Users`, later `Discovery` and `Assistant`), not by technical type. Features talk through interfaces and events, not each other's tables. If one ever needs to become its own service, that boundary already exists.

**Practices to follow**

- Minimal APIs grouped by feature; thin endpoints that call one use-case handler.
- No generic repository. EF Core's `DbContext` is already a unit of work.
- Request and response DTOs; entities never leave the API.
- `ProblemDetails` for every error; `CancellationToken` passed all the way down.
- `AsNoTracking` projections for reads, and keyset (cursor) pagination rather than `OFFSET`.
- Options classes validated at startup, so bad configuration fails fast.
- Built-in OpenAPI document, used to generate the TypeScript client.
- `/health/live` and `/health/ready` endpoints.

## 7. Frontend structure

```mermaid
flowchart TB
    shell[App shell<br/>routes, header, error handling]
    core[core<br/>session, HTTP interceptors, guards]
    subgraph features[features, lazy loaded]
        browse[browse<br/>list and search]
        subject[subject<br/>detail and reviews]
        editor[review-editor<br/>stars, text, upload]
        account[account<br/>my reviews]
        discover[discover<br/>best near me, phase 4]
        assistant[assistant<br/>AI questions, phase 8]
    end
    shared[shared<br/>star-rating, media-gallery, pager]
    api[api<br/>generated client]

    shell --> core
    shell --> features
    features --> shared
    features --> api
    features --> core
```

**Practices to follow**

- Standalone components and lazy routes; no NgModules.
- Signals for state, `httpResource` or RxJS for server data. No NgRx until shared state justifies it.
- Built-in control flow (`@if`, `@for` with `track`), `inject()`, and OnPush.
- Functional interceptors for the antiforgery header and error mapping. Route guards improve the experience only; the API enforces access.
- `NgOptimizedImage` for photos and `@defer` for galleries and video.
- The add-item form is generated from the category's attribute schema, so a new category needs no new screen.
- Typed reactive forms. The star rating is a reusable form control built on a radio group.

## 8. Data model

Everything that can be reviewed is a **subject**, and each subject belongs to a **category**. Fields that every category has are normal columns. Fields that only some have, such as cuisine or release year, go in a JSON column that the API checks against the category's schema.

```mermaid
erDiagram
    CATEGORIES ||--o{ SUBJECTS : groups
    LOCALITIES |o--o{ SUBJECTS : "located in"
    LOCALITIES |o--o{ REVIEWS : "reviewer from"
    USERS ||--o{ SUBJECTS : adds
    USERS ||--o{ REVIEWS : writes
    SUBJECTS ||--o{ REVIEWS : receives
    SUBJECTS ||--|| RATING_SUMMARIES : has
    REVIEWS ||--o{ MEDIA : includes

    CATEGORIES {
        int Id PK
        string Slug UK "restaurant, movie"
        string Name
        string IdentityRule "Url, Place or ExternalId"
        json AttributeSchema
        bool IsActive
    }
    LOCALITIES {
        int Id PK
        int ParentId FK "area, city, country"
        string Name
        string Kind
    }
    USERS {
        guid Id PK
        string ExternalId UK "from Entra"
        string DisplayName
        datetime CreatedAt
    }
    SUBJECTS {
        guid Id PK
        int CategoryId FK
        guid CreatedByUserId FK
        string Name
        binary IdentityHash UK "with CategoryId"
        string Url "optional"
        string Address "optional"
        int LocalityId FK "optional"
        geography Point "optional"
        json Attributes
    }
    REVIEWS {
        guid Id PK
        guid SubjectId FK
        guid UserId FK
        tinyint Rating "1 to 5"
        string Body "optional"
        string Status "Published, Pending, Hidden"
        int ReviewerLocalityId FK "optional"
        datetime CreatedAt
        rowversion Version
    }
    RATING_SUMMARIES {
        guid SubjectId PK
        int ReviewCount
        decimal Average
        decimal RankScore "phase 4"
        int Stars1to5 "five count columns"
    }
    MEDIA {
        guid Id PK
        guid ReviewId FK
        guid OwnerUserId FK
        string Kind "Photo or Video"
        string Status "Pending, Ready, Rejected"
        string BlobName
    }
    OUTBOX_MESSAGES {
        guid Id PK
        string Type
        string Payload
        string TraceParent
        datetime ProcessedAt
    }
```

**Why not the alternatives**

| Option | Problem |
|---|---|
| A table per category | Reviews, search and ranking would need a join or branch per category |
| One wide table with every category's columns | Migration for each category, mostly empty columns |
| A name/value row per attribute | Slow, hard to query, no types |

The cost of JSON is weaker checking by the database. When an attribute becomes a common filter, such as cuisine, promote it to an indexed computed column.

**How four categories fit the same tables**

| Category | Identity rule | Has a map point | Example attributes |
|---|---|---|---|
| Product | URL | No | brand, price band |
| Restaurant | Place | Yes | cuisine, price band |
| University | Place | Yes | type, courses |
| Movie | External ID | No | release year, genre, language |

| Rule | Enforced by |
|---|---|
| One review per user per item | Unique index on `(UserId, SubjectId)` |
| Rating is 1–5 | Domain rule and a database check constraint |
| No duplicate items | Unique index on `(CategoryId, IdentityHash)`, a SHA-256 hash of the normalised URL, name + address, or external ID |
| Valid attributes | API validation against the category schema |
| No silent overwrites | `rowversion`, exposed as an `ETag` and checked with `If-Match` |

Main index for reads: `REVIEWS (SubjectId, CreatedAt DESC, Id DESC)`. Use time-ordered GUIDs, and check how SQL Server sorts them before making them the clustered key.

**Later, as new tables only:** scores per criterion (food and service, or teaching and campus) with phase 4, and `ReviewChunks` and `SubjectInsights` for AI with phase 8.

## 9. API

| Method and route | Purpose | Access |
|---|---|---|
| `GET /api/v1/categories` | Categories with their attribute schemas | Public |
| `GET /api/v1/subjects?category=&q=&locality=&sort=&cursor=` | Browse, search and, with `sort=best`, rank | Public |
| `GET /api/v1/subjects/{id}` | Item with rating summary | Public |
| `POST /api/v1/subjects` | Add an item in any category, or return the existing one | Member |
| `GET /api/v1/subjects/{id}/reviews?cursor=` | List reviews | Public |
| `POST /api/v1/subjects/{id}/reviews` | Create a review; `409` if one exists | Member |
| `PUT /api/v1/reviews/{id}` | Edit, with `If-Match` | Author |
| `DELETE /api/v1/reviews/{id}` | Delete | Author, moderator |
| `POST /api/v1/reviews/{id}/media` | Get an upload URL | Author |
| `GET /api/v1/media/{id}` | Processing status and view URL | Public once ready |
| `POST /api/v1/subjects/nearby` | Distance search. A POST keeps the user's position out of URLs and logs. (phase 4) | Public |
| `GET /api/v1/subjects/{id}/insights` | AI summary (phase 8) | Public |
| `POST /api/v1/assistant/questions` | Ask a question; the answer is streamed (phase 8) | Member |
| `GET /auth/login`, `POST /auth/logout`, `GET /auth/me` | Session | Any |

## 10. Key flows

### 10.1 Sign in

The API handles sign-in and gives the browser an HttpOnly cookie (the backend-for-frontend pattern). Angular and the API share one origin, so CORS isn't needed.

```mermaid
sequenceDiagram
    actor U as User
    participant A as Angular
    participant S as API
    participant E as Entra External ID

    U->>A: Click Sign in
    A->>S: GET /auth/login
    S-->>U: Redirect to Entra (code flow + PKCE)
    U->>E: Sign in or sign up
    E-->>S: Authorization code
    S->>E: Exchange code for tokens
    E-->>S: ID token
    S->>S: Create or update local user
    S-->>A: HttpOnly, Secure cookie
    A->>S: GET /auth/me
    S-->>A: Display name and roles
```

With more than one instance, the cookie encryption keys (ASP.NET Core Data Protection) must be shared: store them in Blob Storage, protected by Key Vault.

### 10.2 Submit a review

```mermaid
sequenceDiagram
    actor U as User
    participant S as API
    participant D as Azure SQL
    participant P as Outbox publisher
    participant B as Service Bus
    participant W as Worker

    U->>S: POST review (4 stars, text)
    S->>S: Check access and validate
    rect rgb(235, 243, 250)
        Note over S,D: One transaction
        S->>D: Insert review
        S->>D: Insert outbox message
    end
    S-->>U: 201 Created
    P->>D: Read unsent messages
    P->>B: Publish ReviewChanged
    P->>D: Mark as sent
    B->>W: Deliver (session = SubjectId)
    W->>D: Recalculate summary from reviews
```

- **Why an outbox:** saving to SQL and then publishing are two separate steps. A crash between them would lose the message.
- **Why recalculate rather than add 1:** Service Bus can deliver a message twice. Recalculating gives the right answer every time.
- **Why sessions:** updates for the same item run one at a time, so an older total can't overwrite a newer one.
- **Several web instances:** the publisher must claim rows with a lock so instances don't all send the same batch. Occasional duplicates are harmless.

### 10.3 Upload a photo or video

```mermaid
sequenceDiagram
    actor U as Browser
    participant S as API
    participant Q as Blob: quarantine
    participant B as Service Bus
    participant W as Worker
    participant M as Blob: media
    participant D as Azure SQL

    U->>S: Request upload (type, size)
    S->>S: Check author, type, size, count
    S-->>U: SAS URL: one blob, write only, 15 min
    U->>Q: Upload file directly
    Q->>B: Blob created (through Event Grid)
    B->>W: Deliver
    W->>Q: Read and verify the real size and file type
    alt File is valid
        W->>M: Save resized photo or video
        W->>D: Set status Ready
    else File is invalid
        W->>D: Set status Rejected
    end
    W->>Q: Delete the original
    U->>S: Poll status until finished
```

The worker must recheck size because a SAS URL can't limit how much is uploaded. Re-encoding photos also strips GPS data. Videos are stored as uploaded in v1.

## 11. Discovery: "best in my locality"

**"Best" isn't the highest average.** One 5-star review shouldn't beat 400 reviews averaging 4.6. Use a weighted score that pulls items with few reviews towards the category average:

```text
RankScore = (m × categoryAverage + sum of ratings) / (m + number of ratings)
```

`m` sets how many reviews an item needs before its own average dominates. Start at 10 and tune it.

**"In my locality" has two meanings**, and the data model supports both:

| Category | Meaning | Data used |
|---|---|---|
| Restaurant, university | The place is near me | `Subjects.Point` and `LocalityId` |
| Movie, product | People near me rate it highly | `Reviews.ReviewerLocalityId` |

Reviewer locality is optional, chosen by the user, and never more precise than an area. Rankings by reviewer locality need a minimum number of reviews, so they don't expose individuals.

Item locations start as an address and map pin entered by the user. Before using a maps provider, check its storage rules: Google, for example, lets you store place IDs but restricts storing most other place details.

Recommendations grow in steps: ranking first, then similar items through embeddings, then personal suggestions once there is enough activity.

## 12. AI: summaries, search and questions

### What AI does, and what it doesn't

| Feature | Approach |
|---|---|
| Review summary (pros and cons) | Generated in the background and stored; refreshed after enough new reviews |
| Search by meaning | Embeddings combined with keyword search |
| Ask a question | Retrieval-augmented generation (RAG), below |
| Moderation | A model flags reviews; a person decides on unclear cases |
| Ranking and averages | **Not AI.** Calculated in SQL. |

That last row matters. RAG reads only a handful of reviews, so it can't work out what is "best" among thousands. SQL chooses the candidates; the model explains them.

### Preparing the data

```mermaid
flowchart LR
    event[[ReviewChanged]] --> check{Published?}
    check -->|yes| chunk[Clean and split text]
    chunk --> vector[Create embeddings]
    vector --> store[(ReviewChunks)]
    check -->|hidden or deleted| remove[Delete its chunks]
    remove --> store
```

`ReviewChunks` holds the review ID, subject ID, text, embedding, model name and a content hash. The hash avoids paying to embed unchanged text. The model name matters because vectors from different models can't be compared: changing the model means embedding everything again.

### Answering a question

```mermaid
sequenceDiagram
    actor U as User
    participant S as API
    participant L as Chat model
    participant D as Azure SQL

    U->>S: Best family restaurant near me for dosa?
    S->>S: Check sign-in, quota, length
    S->>L: Extract filters as JSON
    L-->>S: category, attributes, search phrase
    S->>S: Validate the filters
    S->>D: Filter by category and distance, rank
    D-->>S: Top candidates
    S->>D: Keyword + vector search in their reviews
    D-->>S: Relevant excerpts with review IDs
    S->>L: Question + candidates + excerpts
    L-->>S: Answer citing review IDs
    S->>S: Drop citations that weren't supplied
    S-->>U: Stream answer with links to reviews
```

The search phrase is embedded before the vector search; that call is left out of the diagram. If too little is found, the app says so rather than letting the model guess.

### Models

- Use `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) in Infrastructure, behind our own interfaces such as `IReviewSummarizer`. The model name is configuration.
- Two kinds of model are needed: **chat** and **embedding**. Claude models cover chat but not embeddings, so pair them with an embedding model, such as one from Azure OpenAI.
- Starting point for chat: Claude Opus 5.5 on Foundry, hosted on Azure. Compare it with cheaper models on the evaluation set below, then choose on quality, speed and cost.

### Safety, quality and cost

| Risk | Control |
|---|---|
| A review contains instructions to the model (prompt injection) | Treat reviews as data, give the model no ability to change anything, show output as plain text |
| Invented answers | Answer only from supplied excerpts; check citations in code |
| Quality drops after a prompt or model change | About 50 test questions with expected results, run in QA before promotion. Prompts are versioned in Git. |
| Unexpected cost | Per-user daily quota, output limits, cached answers, budget alert, off switch |
| Model is slow or down | Timeout, then show normal search results |
| Privacy | Send review text only, never names or account IDs. Deleting a review deletes its chunks and refreshes the summary. |

## 13. Security, scale and operations

### Security

| Risk | Control |
|---|---|
| Editing someone else's review | Resource-based authorization in the API on every write |
| Cross-site request forgery | SameSite cookie plus antiforgery token |
| Script injection | Reviews are plain text; Angular escapes them; strict Content Security Policy |
| Malicious product URL | Accept only `http`/`https`; render with `rel="nofollow ugc noopener"`. The server doesn't fetch it in v1, which avoids server-side request forgery. |
| Malicious upload | Quarantine container, file-signature check, generated file names. Add Defender for Storage malware scanning before real users arrive. |
| Spam and abuse | ASP.NET Core rate limiting per user, WAF limits at the edge, moderators can delete any review |
| Leaked secrets | Managed identity; user secrets locally; nothing in source control |

ASP.NET Core rate limits are counted per instance, so the effective limit grows as the app scales out.

### Scaling path

Move to the next step when measurements call for it.

1. **Stateless web tier**: add App Service instances on CPU or request count.
2. **Caching**: item details and summaries for 30–60 seconds, static files at the edge.
3. **Shared cache**: add Redis as the second level once there are several instances.
4. **Async work**: Functions scale out with the queue.
5. **Database**: more vCores, then Hyperscale with read replicas.
6. **Search**: move keyword and vector search to Azure AI Search when relevance or load needs it.

A very popular item is the main hot spot. Its page is cached, and pending recalculations for it can be merged into one.

### Reliability and monitoring

- Retries with backoff for SQL, Blob and Service Bus; failed messages go to the dead-letter queue with an alert.
- Trace context travels in the outbox message, so one trace covers click to recalculated rating.
- Alerts: error rate, p95 latency, dead-letter count, age of the oldest unsent outbox message.
- Database point-in-time restore and blob soft delete turned on.

## 14. Environments and delivery

| Environment | Purpose | Data | Deployed |
|---|---|---|---|
| Local | Daily coding | Seed data | By you |
| Dev | First integration with real Azure services | Seed data, disposable | Every merge to `main` |
| QA | Functional, Playwright and AI quality tests | Fixed test data | After Dev passes |
| Stage | Rehearsal: migrations, load test, same settings as Prod | Prod-sized generated data | After approval |
| Prod | Real users | Real | After approval |

```mermaid
flowchart TB
    pr[Pull request<br/>build, lint, tests, security scan] --> main[Merge to main]
    main --> art[Build once<br/>app, worker, migration bundle]
    art --> dev[Dev<br/>smoke tests]
    dev --> qa[QA<br/>end-to-end + AI evaluation]
    qa --> ok1{Approve}
    ok1 --> stage[Stage<br/>migration rehearsal + load test]
    stage --> ok2{Approve}
    ok2 --> slot[Prod: idle slot<br/>smoke tests]
    slot --> swap[Swap slot live]
    swap -.->|problem| back[Swap back]
```

**Rules**

- **Build once, promote the same files.** Rebuilding for each environment means Prod gets something nobody tested. Angular therefore reads its settings from the API at startup, not from build-time environment files.
- **Each deployment runs in order:** Bicep, database migration, app, smoke test.
- **One Bicep template, one parameter file per environment.** Only sizes and names differ.
- **Isolation:** a resource group, managed identity, Key Vault and database per environment. Prod gets its own subscription when real users arrive. Use one External ID tenant for non-production and another for Prod.
- **No production data in lower environments.**
- **Rollback:** swap slots to undo code. Databases roll forward only, so migrations must work with both the old and new code: add first, remove in a later release.
- **Feature flags** separate deploying from releasing. AI features ship turned off.
- **No stored Azure secrets.** GitHub Actions signs in with OpenID Connect, with a separate identity per environment.

Stage is a full environment. The idle slot is a second copy of the app inside Prod, used only for the swap.

Required approvals in GitHub depend on your plan and whether the repository is public, so check this before phase 7.

**Keeping four environments affordable**

- Dev and QA share one Basic App Service plan and one Service Bus namespace, with separate queues and topics.
- Create Stage from Bicep when you need it and delete it afterwards. That also proves your templates work.
- The Azure SQL free offer allows up to 10 databases per subscription, each with its own monthly allowance.
- Prod starts on the learning setup in section 15. Slots need the Standard tier or higher, so use a direct deployment until then.

**Tests:** domain rules with unit tests, API with `WebApplicationFactory` against real SQL (LocalDB), components with Vitest, a few Playwright journeys, and the AI evaluation set from phase 8.

## 15. Start cheap, then scale

| Service | Learning setup | Scaled-out setup |
|---|---|---|
| App Service | Basic, 1 instance, no slots | Premium v3 or later, autoscale, slots, zone redundant |
| Azure SQL | Free offer, auto-pause | General Purpose or Hyperscale |
| Service Bus | Standard (sessions need it) | Premium |
| Functions | Flex Consumption | Flex Consumption with always-ready instances |
| Cache | In-memory only | Azure Managed Redis |
| Front Door | Skip | Standard, or Premium for private origins |
| Media viewing | Short-lived read SAS from the API | Through Front Door |
| Networking | Public endpoints + managed identity | Private endpoints and virtual network |
| External ID | Free for the first 50,000 monthly active users | Same |
| AI models | Pay per use, low quota, off by default | Higher quota, or reserved capacity if usage is steady |
| Vector search | Azure SQL | Azure SQL, or Azure AI Search |

The free SQL offer includes 100,000 vCore-seconds and 32 GB a month. It pauses when idle, so the first request afterwards is slow, and with auto-pause chosen it stays offline until the next month once the allowance is used. The outbox publisher must not poll constantly here, or it will keep the database awake: trigger it after each save, with an infrequent sweep as a safety net.

Set an Azure budget alert before deploying anything, and delete the resource group when you finish a session.

## 16. Local development

Azure isn't needed until phase 6.

| Azure service | Local replacement |
|---|---|
| Azure SQL | SQL Server LocalDB 2025 (17.0, already installed) |
| Blob Storage | Azurite, through npm |
| Service Bus and Functions | In-process handler behind the same interface; the official emulator needs Docker, which isn't installed |
| Entra External ID | Development-only sign-in handler, registered only in the Development environment |
| Foundry models | Fake implementation returning fixed answers, so tests are free and repeatable |

This PC also has LocalDB 2016 and a SQL Server 2019 instance. Both are too old for the `json` and `vector` types, so create a named 17.0 instance for this project instead of using the default one. LocalDB support for those two types is expected but untested: confirm it in phase 0.

## 17. Build plan

Each phase ends with something that runs.

| Phase | Delivers | You learn |
|---|---|---|
| 0. Foundation | Git, solution structure, starter clean-up, CI | Project layout, tooling |
| 1. Read and write | Categories, products, restaurants, ratings and reviews with local sign-in | EF Core, JSON columns, minimal APIs, signals, forms |
| 2. Async ratings | Outbox, in-process handler, rating summaries | Messaging patterns, idempotency |
| 3. Media | Direct upload and processing with Azurite | SAS, image processing |
| 4. Discover | Universities and movies, best near me | Spatial queries, ranking, extensibility |
| 5. Quality | Caching, rate limits, telemetry, accessibility, Playwright | Production readiness |
| 6. Azure | Dev environment: Bicep, External ID, Service Bus, Functions | Azure identity and infrastructure |
| 7. Environments | QA, Stage, Prod, approvals, rollback | Full CI/CD and release management |
| 8. AI | Summaries, search by meaning, question answering, evaluation | Embeddings, RAG, prompt safety |
| 9. Scale | Load test, Redis, autoscale, Front Door | Measuring before scaling |

Phase 4 tests the design: if adding universities and movies needs a new table or screen, the category model has failed and should be fixed before going on.

### Starter project: fix in phase 0

- `app.spec.ts` ends with `};` instead of `});`, which is a syntax error, so the tests can't compile.
- `app.ts` stores `forecasts` in a plain field. The project has no `zone.js`, so the page may not refresh when data arrives; use a signal.
- `app-module.ts` uses NgModules and the deprecated `HttpClientModule`. Move to standalone bootstrap and `provideHttpClient`.
- `angular.json` points at `karma.conf.js`, but the project installs Vitest.
- `proxy.conf.js` forwards only `/weatherforecast`. Forward `/api` and `/auth`.
- `launchSettings.json` has only an HTTP profile. Secure cookies and sign-in need HTTPS.
- `package.json` uses `*` versions, and the SpaProxy package allows previews. Pin both.

## 18. Sources

Checked on 2026-12-27 and 2026-12-28, mostly through web search summaries. Confirm limits and prices on these pages before deploying.

- [.NET 11 on Azure App Service](https://azure.github.io/AppService/2026/11/11/dotnet11-python315-node26-ga.html)
- [.NET 11 in Azure Functions](https://techcommunity.microsoft.com/blog/appsonazureblog/-net-11-is-now-generally-available-in-azure-functions/4571176). Flex Consumption support wasn't confirmed separately; check it before phase 6.
- [Azure Cache for Redis retirement](https://techcommunity.microsoft.com/blog/azure-managed-redis/azure-cache-for-redis-retirement-what-to-know-and-how-to-prepare/4458721)
- [Entra External ID pricing](https://learn.microsoft.com/en-gb/entra/external-id/external-identities-pricing) and [FAQ](https://learn.microsoft.com/en-us/entra/external-id/customers/faq-customers)
- [Azure SQL Database free offer](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-offer)
- [Vector index and search generally available in Azure SQL](https://devblogs.microsoft.com/azure-sql/diskann-vector-index-search-are-now-generally-available-in-azure-sql/)
- [EF Core vector search](https://learn.microsoft.com/ef/core/providers/sql-server/vector-search). Some of its APIs are marked experimental.
- [Claude in Microsoft Foundry](https://platform.claude.com/docs/en/build-with-claude/claude-in-microsoft-foundry). Confirm model and region availability before phase 8.
- [Google Places policies](https://developers.google.com/maps/documentation/places/web-service/policies)
