# Stryker Guidelines and Conventions

This document outlines the design decisions, conventions, and guidelines for using **Stryker.NET** (mutation testing) within the ClinicFlow project.

Configuration is managed through per-project `stryker-config.json` files:
- [Domain Tests Config](../../ClinicFlow.Domain.Tests/stryker-config.json)
- [Application Tests Config](../../ClinicFlow.Application.Tests/stryker-config.json)
- [Infrastructure Tests Config](../../ClinicFlow.Infrastructure.Tests/stryker-config.json)
- [Infrastructure Integration Tests Config](../../ClinicFlow.Infrastructure.IntegrationTests/stryker-config.json)

For the CI workflow integration, see [.github/workflows/mutation-testing.yml](../../.github/workflows/mutation-testing.yml).

---

## Design Decisions & Philosophy

### 1. Domain-First Test Integrity Over Code Purity

Earlier revisions of this document enforced a strict "pure code" policy: no C# attributes (`[ExcludeFromCodeCoverage]`) and no Stryker suppression comments anywhere in Domain, Application, or Infrastructure. That policy has been **revised**, based on a recurring, well-understood pattern that the previous policy could not handle cleanly, and later extended to Infrastructure once the same reasoning proved to apply there too.

#### The problem the old policy created

ClinicFlow is a health system. Mutation testing is not a vanity metric here: it is one of the tools we rely on to catch real logical gaps before they become real bugs affecting patient data. A mutation report is only useful if a survived mutant reliably means "there might be a real gap here." Under the old policy, that signal was drowned out by a specific, repeating, structurally unavoidable false positive in Domain:

```csharp
public string TemplateCode { get; private set; } = string.Empty;
```

Properties with a private setter, populated exclusively through a validated factory method or constructor, still carry a default value assigned inline. Stryker has no way to know that the default is unreachable in practice: it mutates the literal (`string.Empty` → `"Stryker was here!"`) and generates a mutant that **cannot be killed by any reasonable test**, because reaching it would require asserting on a transient default value that the factory always overwrites before the object is ever usable.

With every regeneration of the report, these false positives reappeared indistinguishably alongside genuine survivors. Verifying each one ("is this the known false positive, or a real gap this time?") for every survived mutant, every run, is exactly the kind of manual, error-prone triage that erodes trust in the tool and, eventually, gets skipped under deadline pressure. That is the real risk: not that the score looks worse than it is, but that a genuine gap gets waved through because it looked like the familiar noise.

#### The revised policy

`// Stryker disable once <mutator>` comments are now permitted, under a single condition: the mutant must be genuinely unreachable by design, or proven behaviorally equivalent, or a documented, justified cost/benefit trade-off, never suppressed merely because writing the test is inconvenient. The comment is a deliberate, per-line, per-mutator decision, never a blanket suppression, and it exists to keep the report's signal clean, not to inflate the score.

This is a conscious trade-off. We are accepting a small amount of tooling annotation inside source files in exchange for a report where a survived mutant reliably means "look here." We are explicitly **not** doing this to chase a 100% score: a suppressed mutant does not count toward the score at all (see [Effect on Mutation Score](#effect-on-mutation-score)); it is removed from consideration entirely, same as an `Ignored` mutant from the `mutate` config exclusions.

Every suppression must be documented at the point of use with a reason, and, for anything beyond the trivial Domain pattern below, cross-referenced in [Documented Survived & Equivalent Mutants](#documented-survived--equivalent-mutants), so the justification lives in git history and PR review, not just in a one-line comment.

#### Why per-line `disable once`, not `disable all` / `restore all`

We initially considered using ranged suppression to cover multiple adjacent properties with a single pair of comments:

```csharp
// Stryker disable all: props overwritten by factory method
public string Name { get; private set; } = string.Empty;
public string Description { get; private set; } = string.Empty;
// Stryker restore all
```

**This does not reliably work in Stryker.NET.** We verified directly against our own codebase that a mutant between a `disable all`/`restore all` pair can still survive uninhibited, confirmed against known upstream issues in the Stryker.NET repository describing the same failure (ranged `disable`/`restore all` not consistently respected, particularly across separate member declarations). Do not use `disable all` / `restore all` for this purpose. It is not a matter of syntax mistakes; the feature has known reliability gaps in this scenario.

The reliable pattern is `disable once`, scoped to the specific mutator, applied individually above each affected declaration:

```csharp
// Stryker disable once String
public string Name { get; private set; } = string.Empty;

// Stryker disable once String
public string Description { get; private set; } = string.Empty;
```

Yes, this means one comment per property, with no shortcut for grouping several at once. That repetition is the accepted cost of a suppression mechanism we can actually trust, confirmed working, run after run, over one that silently fails a fraction of the time.

#### Domain: when this applies (and when it does not)

Two recurring, pre-approved cases in Domain:

1. **Properties with a private setter and a literal default, populated only through a factory method or constructor that fully replaces the default before the entity is usable.**
   ```csharp
   // Stryker disable once String
   public string Code { get; private set; } = string.Empty;
   ```
   Mutator: `String`. Reason: the mutated default is never observable outside object construction.

2. **Private, parameterless constructors that exist solely for EF Core materialization and are never invoked by application code.**
   ```csharp
   // Stryker disable once all
   // EF Core constructor
   private AppointmentTypeDefinition()
   {
       // ...
   }
   ```
   Mutator: `all` (there is no specific mutator to isolate; the whole construct is unreachable by design). Reason: EF Core invokes this exclusively via reflection during materialization; no application-level test can reach it without instantiating a real `DbContext` and asserting on ORM internals, which would test EF Core's behavior, not ours.

This exception does **not** cover:
- Any property or method with real branching, validation, or domain logic.
- A survived mutant simply because writing the test is inconvenient or time-consuming.
- Anything where killing the mutant would actually close a real gap: those get a test, not a comment.

Before adding `// Stryker disable once` to a new case, confirm it is genuinely unreachable by the same reasoning as the two cases above. If in doubt, treat it as a real gap and write the test.

#### Infrastructure: same mechanism, individually justified cases

The five previously-documented Infrastructure survivors ([CreateRangeAsync empty check](#1-repository-createrangeasync-empty-check-count--0-vs-count--0), [ApplicationDbContext setup](#2-applicationdbcontext-infrastructure-setup), [UnitOfWork events filter](#3-unitofwork-domain-events-filter-count--0-vs-count--0), [ToStableLong bitwise conversion](#4-unitofwork-advisory-lock-key-conversion-high--low-vs-high--low), and [UnitOfWork retry tracker clear](#5-unitofwork-retry-changetracker-clear)) now also carry `// Stryker disable once` comments at their exact location, pointing back to their full proof or rationale below. Unlike the Domain pattern, these are **not** a repeating structural case: each is a unique, individually reviewed piece of logic, and each one's comment exists only because the accompanying proof or rationale in this document already justified it in full. The comment is a pointer to that justification, not a replacement for it. Any new Infrastructure survivor must go through the same documentation process (a full proof of equivalence or an explicit cost/benefit rationale) before it is suppressed; it is never suppressed on the strength of the comment alone.

#### Application: no suppressions needed

Unlike Domain and Infrastructure, the Application layer currently has no documented suppressions and needs none. Its 100% score is achieved purely through test coverage, not through any `// Stryker disable` comment. This isn't a gap in the exception process, it simply reflects that Application code (CQRS handlers, validators, mapping logic) doesn't exhibit the structural patterns that make Domain and Infrastructure need suppression: no factory-populated default properties, no EF Core materialization constructors, no equivalent-mutant arithmetic. If a genuinely unreachable or equivalent mutant ever does surface in Application, it follows the same documentation process as Infrastructure: a full proof or rationale added to this document before any suppression comment is added to the code.

#### Effect on mutation score

A mutant marked `Ignored` via `// Stryker disable` is **removed from the score calculation entirely**, same treatment as mutants excluded via the `mutate` glob patterns. It is not counted as killed, and it is not counted as survived; it simply does not enter the denominator. This is different from `NoCoverage`, which **does** count against the score (a `NoCoverage` mutant is treated as equivalent to a survivor, since no test exercises that line at all). Suppressing a genuinely unreachable EF Core constructor moves it from `NoCoverage` (penalizing the score) to `Ignored` (neutral): a legitimate correction, not score inflation, because the code is not testable by design in the first place.

### 2. Non-Blocking CI Status & Baseline Drift
Stryker mutation testing runs in CI via GitHub Actions, but **it is intentionally configured as a non-blocking check for Pull Requests**.

This decision was made due to recurring tooling limitations in incremental baseline mode:

**Baseline Reset on Accumulated Edits:**
Stryker's `--with-baseline` mode operates by only evaluating mutants within changed code and comparing against a base commit. When a file accumulates modifications across multiple commits or refactorings, Stryker resets the baseline status for all mutants in the modified blocks. Consequently, previously killed or suppressed mutants can lose their baseline status and resurface as survived mutants in CI reports without any real regression in business logic.

Due to this baseline inconsistency, Stryker is not a required gating check in PRs. Instead, developers verify mutation results locally before pushing. Local runs execute a full (non-baseline) analysis, so new mutants are not automatically isolated from pre-existing ones. Developers should review any survived mutants and confirm whether they require a new documented suppression (see above) or represent a real gap in business logic before merging.

### 3. Mutation Score Thresholds & Current Status
Each project defines three mutation score thresholds in its `stryker-config.json`:

| Project | High (Target) | Low (Warning) | Break (Failure) | Current Status |
|---|---|---|---|---|
| **Domain** | ≥ 95% | 90% | < 85% | **100% (0 surviving mutants)** |
| **Application** | ≥ 95% | 90% | < 80% | **100% (0 surviving mutants)** |
| **Infrastructure** (unit + integration configs) | ≥ 95% | 90% | < 85% | **100% (0 surviving mutants)** |

**Domain**, **Application**, and **Infrastructure** all achieve and maintain a **100% mutation score with zero surviving mutants**. Every mutation generated across domain entities, value objects, domain services, CQRS command/query handlers, validators, repository implementations, persistence logic, and policies is either killed by the corresponding test suite or deliberately suppressed via a documented `// Stryker disable once` comment, per the policy above.

Suppressed mutants are not hidden from scrutiny: every suppression in Infrastructure is backed by a full proof of equivalence or an explicit rationale in [Documented Survived & Equivalent Mutants](#documented-survived--equivalent-mutants), and any newly introduced suppression must be added there and reviewed before merging.

---

## Configured Exclusions

Certain file patterns and namespaces are globally excluded from mutation analysis in each `stryker-config.json` because they represent pure data contracts, DI registrations, or boilerplate infrastructure without testable branching logic.

### Domain Layer (`ClinicFlow.Domain.Tests/stryker-config.json`)
- **`**/Enums/**`:** Enum declarations.
- **`**/Interfaces/**`:** Interface definitions.
- **`**/Events/**`:** Simple data-carrying domain event records.
- **`**/Properties/**`:** Assembly-level attributes and metadata (`AssemblyInfo.cs`).
- **`**/Services/Args/**`:** Method argument encapsulation records.
- **`**/Services/Contexts/**`:** Domain service validation context records.
- **`**/Common/IDomainEvent.cs`:** Domain event marker interface.
- **`**/Common/ThirdParty/**`:** Third-party vendored code kept identical to upstream (such as `Levenshtein.cs`), excluded to avoid mutating external algorithms not authored within the project.

### Application Layer (`ClinicFlow.Application.Tests/stryker-config.json`)
- **`**/DependencyInjection.cs`:** Service collection registration boilerplate.
- **`**/ValidationException.cs`:** Exception model wrapper.
- **`**/DTOs/**`:** Data transfer objects with no behavior.
- **`**/*Command.cs` & `**/*Query.cs`:** CQRS message definitions (records with primary constructors).

### Infrastructure Layer (`ClinicFlow.Infrastructure.Tests/stryker-config.json` and `ClinicFlow.Infrastructure.IntegrationTests/stryker-config.json`)
Both configs mutate `ClinicFlow.Infrastructure.csproj`; the split follows the test project split. The unit config additionally excludes `**/Repositories/**`, `**/Persistence/UnitOfWork.Locking.cs`, and `**/Persistence/UnitOfWork.Transactions.cs`, and the integration config additionally excludes `**/Services/**` and `**/Time/**`, so each suite only mutates the area it covers.

Excluded by both configs:
- **`**/DependencyInjection.cs`:** Infrastructure service registrations.
- **`**/Migrations/**`:** EF Core auto-generated migration history.
- **`**/Configurations/**`:** EF Core Fluent API entity configurations.
- **`**/ApplicationDbContextFactory.cs`:** Design-time factory for EF Core CLI.
- **`**/ColumnNames.cs`:** Database column name constants.
- **`**/Options/**`:** Configuration binding option classes.
- **`**/Seeding/**`:** Database seed data generators.

Excluded only by the unit config (`ClinicFlow.Infrastructure.Tests`):
- **`**/Repositories/**`:** Repository tests live in `ClinicFlow.Infrastructure.IntegrationTests` and run against real PostgreSQL.
- **`**/Persistence/UnitOfWork.Locking.cs`:** The `ExecuteWithLockAsync` overloads and their advisory lock helpers require a relational provider (transactions and PostgreSQL advisory locks), which the in-memory unit tests cannot exercise. Their tests live in `ClinicFlow.Infrastructure.IntegrationTests/Persistence/UnitOfWorkLockTests.cs`, so the integration config still mutates this file.
- **`**/Persistence/UnitOfWork.Transactions.cs`:** The transaction-aware event dispatch (deferred publication versus immediate publication) requires `Database.CurrentTransaction` to be non null. The in-memory provider never exposes an active current transaction: calling `Database.BeginTransactionAsync` returns an `InMemoryTransaction` and `CurrentTransaction` remains `null` before, during, and after the transaction. In addition, the deferred notifications are only observable through `ExecuteWithLockAsync`, which requires PostgreSQL advisory locks. Both branches are covered by `ClinicFlow.Infrastructure.IntegrationTests/Persistence/UnitOfWorkLockTests.cs`, so the integration config still mutates this file.

Excluded only by the integration config (`ClinicFlow.Infrastructure.IntegrationTests`):
- **`**/Services/**`:** Service tests (hashers, security options) live in `ClinicFlow.Infrastructure.Tests`.
- **`**/Time/**`:** Time tests live in `ClinicFlow.Infrastructure.Tests`.

---

## Documented Survived & Equivalent Mutants

> [!NOTE]
> **Zero Survived Mutants Across All Layers:**
> `ClinicFlow.Domain`, `ClinicFlow.Application`, and `ClinicFlow.Infrastructure` all have **zero surviving mutants** (100% mutation score). Mutants that would otherwise survive are either killed by tests or intentionally suppressed via `// Stryker disable once` comments, each backed by the proof or rationale below.

The following mutants are intentionally suppressed via code comment. Each is documented below with either a proof of behavioral equivalence or a rationale for why killing it would require disproportionate test complexity (e.g., reflection against private members) without practical benefit. No new suppression is permitted outside this process; any newly introduced survivor must either be killed, or added here with equivalent proof/rationale, reviewed, and only then suppressed in code.

### 1. Repository `CreateRangeAsync` Empty Check (`Count > 0` vs `Count >= 0`)

**Files:**
- [PatientPenaltyRepository.cs](../../ClinicFlow.Infrastructure/Persistence/Repositories/PatientPenaltyRepository.cs)
- [ScheduleRepository.cs](../../ClinicFlow.Infrastructure/Persistence/Repositories/ScheduleRepository.cs)

```csharp
public Task CreateRangeAsync(
    IEnumerable<PatientPenalty> penalties,
    CancellationToken cancellationToken = default
)
{
    var detachedPenalties = penalties
        .Where(p => dbContext.Entry(p).State is EntityState.Detached)
        .ToList();

    // Stryker disable once Equality: see docs/tooling/stryker.md, section "1. Repository CreateRangeAsync Empty Check"
    if (detachedPenalties.Count > 0)
        dbContext.PatientPenalties.AddRange(detachedPenalties);

    return Task.CompletedTask;
}
```

#### Mathematical and Operational Proof of Equivalence (Scoped to Real EF Core Behavior)
Stryker mutates the relational operator from `Count > 0` to `Count >= 0`.

1. **Behavior for `Count > 0` (1, 2, 3...):**
   Both `Count > 0` and `Count >= 0` evaluate to `true`. Both the original code and the mutant invoke `AddRange(detachedPenalties)` with the non-empty list. Their behavior is identical.

2. **Behavior for `Count == 0` (Empty List):**
   This is the only input where the two conditions differ:
   - **Original (`Count > 0`):** Evaluates to `false`. `AddRange(...)` is not invoked.
   - **Mutant (`Count >= 0`):** Evaluates to `true`. `AddRange([])` is invoked with an empty list.

3. **Indistinguishable Side Effects (Real EF Core Implementation Only):**
   In the real Entity Framework Core implementation, calling `AddRange` with an empty collection is an absolute no-op:
   - The `ChangeTracker` attaches zero entries.
   - No entity state changes occur.
   - No SQL is generated or queued.
   - No internal state is altered.

   Note: `DbSet<TEntity>.AddRange(IEnumerable<TEntity>)` is virtual in EF Core 10.0.11. This equivalence claim holds only for tests exercising the real EF Core implementation. A mock or derived `DbSet` could still observe the call itself (e.g. via `Verify(x => x.AddRange(...))`), even though no tracked or persisted state changes.

4. **Conclusion:**
   Restricted to tests that use the real EF Core implementation and assert only tracked or persisted state, `AddRange([])` and not calling `AddRange` produce the exact same observable outcome. Within that scope, the mutant is an **equivalent mutant** and cannot be killed by any assertion on tracked entities, persisted state, or generated SQL. Suppressed via `// Stryker disable once Equality`.

---

### 2. `ApplicationDbContext` Infrastructure Setup

**File:** [ApplicationDbContext.cs](../../ClinicFlow.Infrastructure/Persistence/ApplicationDbContext.cs)

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    // Stryker disable once all: see docs/tooling/stryker.md, section "2. ApplicationDbContext Infrastructure Setup"
    base.OnModelCreating(modelBuilder);

    // Stryker disable once String: see docs/tooling/stryker.md, section "2. ApplicationDbContext Infrastructure Setup"
    modelBuilder.HasPostgresExtension("btree_gist");

    // Stryker disable once String: see docs/tooling/stryker.md, section "2. ApplicationDbContext Infrastructure Setup"
    modelBuilder.HasPostgresExtension("pg_trgm");

    // Dynamic soft-delete filter expressions and sequence number conventions...
}
```

Mutants generated inside `OnModelCreating` are suppressed due to the following characteristics:

1. **`base.OnModelCreating(modelBuilder)` Statement Removal:**
   In EF Core's base `DbContext` class, the virtual `OnModelCreating` method is an empty method (a complete no-op). When Stryker mutates this line by removing the invocation, calling an empty base method versus omitting the call produces zero side effects and leaves the model in an identical state. This makes the statement removal an **equivalent mutant** that cannot be distinguished by tests.

2. **Model Metadata and Engine Extensions:**
   Invocations such as `modelBuilder.HasPostgresExtension("btree_gist")` and `modelBuilder.HasPostgresExtension("pg_trgm")`, alongside dynamic query filter / row version metadata bindings, target database engine extensions and ORM conventions. These configurations are exercised when applying database migrations against PostgreSQL, but have no branchable domain logic to verify in isolated unit or repository tests.

This exception is strictly limited to the setup lines above. It does **not** extend to the `foreach` loops configuring `SequenceNumber`/`Version` (`BaseEntity`) or the dynamically-built soft-delete query filter (`SoftDeletableEntity`): both are exercised by `ApplicationDbContextModelTests` and `ApplicationDbContextIntegrationTests` respectively, and any survived mutants there represent real gaps and must not be suppressed.

---

### 3. `UnitOfWork` Domain Events Filter (`Count > 0` vs `Count >= 0`)

**File:** [UnitOfWork.cs](../../ClinicFlow.Infrastructure/Persistence/UnitOfWork.cs)

```csharp
public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
{
   // Stryker disable once Equality: see docs/tooling/stryker.md, section "3. UnitOfWork Domain Events Filter"
    var domainEntities = dbContext
        .ChangeTracker.Entries<BaseEntity>()
        .Where(x => x.Entity.DomainEvents.Count > 0)
        .ToList();

    var domainEvents = domainEntities.SelectMany(x => x.Entity.DomainEvents).ToList();

    foreach (var entity in domainEntities)
        entity.Entity.ClearDomainEvents();

    var result = await dbContext.SaveChangesAsync(cancellationToken);
    // Notification publishing follows...
}
```

#### Mathematical and Operational Proof of Equivalence
Stryker mutates `x.Entity.DomainEvents.Count > 0` to `x.Entity.DomainEvents.Count >= 0`.

1. **Entities with Events (`Count > 0`):**
   Both `Count > 0` and `Count >= 0` evaluate to `true`. Entities containing domain events are included in `domainEntities`, their events are collected into `domainEvents`, and their internal event collections are cleared.

2. **Entities without Events (`Count == 0`):**
   - **Original (`Count > 0`):** Evaluates to `false`. Entities with zero domain events are excluded from `domainEntities`.
   - **Mutant (`Count >= 0`):** Evaluates to `true`. Entities with an empty `DomainEvents` list are included in `domainEntities`.

3. **Indistinguishable Side Effects (Persistence & Notifications):**
   When an entity with 0 events is included:
   - `domainEntities.SelectMany(x => x.Entity.DomainEvents)` produces 0 items (no extra events added to `domainEvents`).
   - `entity.Entity.ClearDomainEvents()` on an already empty collection produces no observable difference in persisted data or published notifications. Note: internally, `List<T>.Clear()` still increments the list's version counter even when empty, which could invalidate a concurrent enumerator over that same `DomainEvents` instance. No such concurrent enumeration occurs within the current `SaveChangesAsync` flow.
   - Dispatched notifications, database persistence, and entity states remain completely identical.

4. **Conclusion:**
   The output collection of events, the published MediatR notifications, and the database changes are identical. This is an **equivalent mutant** for the purposes of persisted state and published notifications, and cannot be distinguished by tests covering those concerns. Suppressed via `// Stryker disable once Equality`.

---

### 4. `UnitOfWork` Advisory Lock Key Conversion (`high ^ low` vs `~(high ^ low)`)

**File:** [UnitOfWork.Locking.cs](../../ClinicFlow.Infrastructure/Persistence/UnitOfWork.Locking.cs)

```csharp
private static long ToStableLong(Guid guid)
{
    Span<byte> bytes = stackalloc byte[16];
    guid.TryWriteBytes(bytes);
    var high = BitConverter.ToInt64(bytes[..8]);
    var low = BitConverter.ToInt64(bytes[8..]);
    // Stryker disable once Bitwise: see docs/tooling/stryker.md, section "4. UnitOfWork Advisory Lock Key Conversion"
    return high ^ low;
}
```

#### Rationale and Why This Mutant is Suppressed
Stryker applies a bitwise mutation on `high ^ low`, converting it to `~(high ^ low)`.

1. **Behavioral Context:**
   `ToStableLong` is a `private static` helper function that compresses a 128-bit `Guid` into a 64-bit `long` to use as an integer key for PostgreSQL transaction-level advisory locks (`SELECT pg_advisory_xact_lock({key})`).

2. **Operational Effect on PostgreSQL:**
   Both `high ^ low` and `~(high ^ low)` produce a stable, deterministic 64-bit integer for any given `Guid`. PostgreSQL advisory locking behaves identically regardless of the specific integer value, provided it is stable per lock scope. Integration tests exercising `ExecuteWithLockAsync` verify transactional serialization and lock acquisition successfully under either computation.

3. **Testing Complexity and Trade-Off:**
   Because `ToStableLong` is private and static, killing this mutant would require either:
   - Invoking the private static method via **Reflection** in unit tests, which violates clean testing boundaries and adds fragile reflection plumbing.
   - Injecting complex EF Core command interceptors to inspect low-level raw SQL text and parameters sent to PostgreSQL.

4. **Conclusion:**
    Writing fragile reflection-based tests or complex database command interceptors to assert on an internal bitwise hashing formula adds significant maintenance complexity without improving business logic reliability. Therefore, this mutant is intentionally suppressed via `// Stryker disable once Bitwise`.

---

### 5. `UnitOfWork` Retry ChangeTracker Clear

**File:** [UnitOfWork.Locking.cs](../../ClinicFlow.Infrastructure/Persistence/UnitOfWork.Locking.cs)

The retry guard now appears exactly once, as the first statement inside the execution strategy delegate of the core `ExecuteWithLockAsync<TResult>(IReadOnlyCollection<Guid>, ...)` overload. The single-key overloads and the void overloads delegate to it, so they inherit the same behavior without duplicating the guard:

```csharp
// Stryker disable once all: see docs/tooling/stryker.md, section "5. UnitOfWork Retry ChangeTracker Clear"
if (attempt++ > 0)
    dbContext.ChangeTracker.Clear();
```

Observed mutants on this line (report `StrykerOutput/2026-10-07.18-17-14`, back when the guard was duplicated per overload): Equality (`attempt++ > 0` to `< 0` and `>= 0`), Negate expression (`!(attempt++ > 0)`), PostIncrement to PostDecrement (`attempt++` to `attempt--`), and Statement (removal of `ChangeTracker.Clear()`). The removal mutant reports as `NoCoverage` and the decrement mutant as `Survived`, because no existing test ever executes the delegate a second time. After the refactor, that same set of mutants applies only to this single core overload.

#### Rationale and Why These Mutants Are Suppressed

1. **Retry path is not deterministically reachable in tests:**
   The delegate re executes only when the Npgsql execution strategy decides to retry, which requires a genuine transient PostgreSQL failure. The strategy instance comes from `dbContext.Database.CreateExecutionStrategy()` with no seam to inject a fake that fails once and then succeeds. Provoking a real transient failure inside Testcontainers tests (deadlock, connection drop) is slow, flaky, and non deterministic by nature.

2. **First attempt behavior must stay untouched:**
   Clearing unconditionally would detach entities the operation legitimately needs on its first and normally only pass. The guard exists precisely to preserve first attempt behavior while discarding stale `Added` or `Modified` entries left over from a rolled back attempt, so they are not resubmitted on retry.

3. **Explicit cost/benefit trade-off:**
   Killing these mutants would require either a test controllable execution strategy seam (a design change made only to satisfy the tool) or orchestrating real transient database faults in integration tests. Both add significant complexity and flakiness without improving coverage of any business rule. This is the documented cost/benefit exception the policy permits, not suppression for convenience: the retry clearing has exactly one correct observable behavior, and the existing `UnitOfWorkLockTests` already cover commit, rollback, event deferral, and lock serialization around it.

4. **Conclusion:**
   Suppressed via `// Stryker disable once all`, scoped strictly to the single retry guard in the core overload.

### 6. `AddressStateCatalog` Official Display Names

**File:** [AddressStateCatalog.cs](../../ClinicFlow.Domain/Common/AddressStateCatalog.cs)

```csharp
// Stryker disable String: see docs/tooling/stryker.md, section "6. AddressStateCatalog Official Display Names"
private static readonly (AddressState State, string DisplayName)[] MexicoEntries =
[
    // ...
];
```

The same `disable` comment precedes `UnitedStatesEntries` and `CanadaEntries` individually, so each array carries its own suppression anchor. In Stryker.NET, a `disable` comment suppresses the mutator from the comment onward until the end of the file, and the file ends immediately after `CanadaEntries`. Since `GetStates` and `GetCountry` sit above the first comment, the effective suppression scope is exactly the three array declarations. The repeated comments are redundant in effect (the first one alone already covers the file tail) but are kept as per-array anchors, each pointing back to this section.

#### Rationale and Why These Mutants Are Suppressed

Observed mutants on these three arrays (report `StrykerOutput/2026-10-20.14-31-26`, Domain run `2026-10-20.14-31-26`): 95 `String` mutations, one per entry, replacing each official display name with `""` (all 32 Mexican federal entities, all 50 United States entries, and all 13 Canadian provinces and territories).

1. **The display names are not observable behavior of the current API.** No consumer reads the `DisplayName` component of any entry: `GetStates` projects only `entry.State`, `GetCountry` compares only `entry.State`, the `Address` value object consumes only `GetCountry`, and the test suite asserts only on states and countries. The bodies of these display name strings are static reference catalog data (the official Spanish names of the states), and mutating any of them to the empty string cannot affect any assertion, persisted state, or API response that exists today.

2. **Why they were not killed in the observed run.** All 95 display-name literals live in `static readonly` field initializers, which the compiler emits into the class's static constructor. In the observed run, none of the 95 mutants were killed, and each reported an empty `coveredBy` list. This describes the current test suite only: no existing test observes `DisplayName`. It is not a claim that Stryker can never kill these mutants. Stryker.NET runs static-constructor mutants against all tests, so a reflection test, a public accessor, or a consumer of `DisplayName` (usage from `Address`, UI) would be able to observe a changed value and kill them. If `DisplayName` gains a consumer or a test, this suppression must be revisited and probably removed.

3. **What remains under test.** The catalog shape is covered: entry counts per country (32, 50, 13), completeness against the `AddressState` enum, uniqueness of catalogued states, `GetCountry` returning the expected country for one representative state per country, and the `Guard.IsDefined` rejections. These checks do not assert the country of every individual state, so swapping two non-representative states between country arrays would not be detected today. That gap is independent of the display-name suppression, which only covers the literals.

4. **Conclusion.** Suppressed via a `// Stryker disable String` comment preceding each array declaration, with the effective scope described above. Every covered mutant was verified to report as `Ignored` in a fresh local run before use. The suppression is justified by the absence of any observer of `DisplayName` in the current API and tests, and should be re-evaluated when one appears.

### 7. `AddressStateCatalog` GetCountry Exhaustive Mapping

**File:** [AddressStateCatalog.cs](../../ClinicFlow.Domain/Common/AddressStateCatalog.cs)

```csharp
public static Country GetCountry(AddressState state)
{
    Guard.IsDefined(state);

    if (MexicoEntries.Any(entry => entry.State == state))
        return Country.Mexico;

    if (UnitedStatesEntries.Any(entry => entry.State == state))
        return Country.UnitedStates;

    // Stryker disable once Equality: see docs/tooling/stryker.md, section "7. AddressStateCatalog GetCountry Exhaustive Mapping"
    if (CanadaEntries.Any(entry => entry.State == state))
        return Country.Canada;

    // Stryker disable once Statement: see docs/tooling/stryker.md, section "7. AddressStateCatalog GetCountry Exhaustive Mapping"
    throw new DomainValidationException(DomainErrors.Address.StateNotInCatalog);
}
```

Observed mutants on these lines (report `StrykerOutput/2026-10-20.14-49-11`, Domain run): one `Equality` mutation on the Canada check (`entry.State == state` to `entry.State != state`) reported as `Survived`, and one `Statement` mutation removing the final `throw` reported as `NoCoverage`.

#### Proof of Equivalence and Unreachability

The analysis rests on a structural invariant already enforced by tests: `GetStates_ShouldCoverEveryAddressState_WhenAllCountriesAreCombined` asserts that the union of the three catalogs equals every value of the `AddressState` enum, and `GetStates_ShouldNotRepeatStates_WhenAllCountriesAreCombined` asserts the entries are unique. Together they guarantee that every defined enum value belongs to exactly one country array.

1. **Equality mutant (`==` to `!=`) on the Canada check:**
   Per the invariant, execution reaches the Canada check only for a defined enum value found in neither the Mexico nor the United States arrays, which must therefore belong to the Canada array.
   - **State catalogued for Canada (the only reachable case at this line):** both the original `Any(entry => entry.State == state)` and the mutated `Any(entry => entry.State != state)` evaluate to `true` (the array holds 13 entries, at least 12 of which differ from `state`), so both return `Country.Canada`.
   - **State not catalogued for Canada (the only divergent case):** the original evaluates to `false` and falls through to the `throw`; the mutant evaluates to `true` and returns `Country.Canada`. Such an input would require a defined enum value absent from all three catalogs, which the invariant rules out. The divergent input cannot exist.

   The mutant is therefore an **equivalent mutant**: no input reachable through the public API distinguishes it, and no test can kill it without first breaking the catalog-completeness invariant the test suite itself protects.

2. **Statement mutant removing the final `throw`:**
   The `throw` executes only for a defined enum value present in none of the three catalogs. No such value exists per the invariant, so the statement is unreachable by design, which is why the mutant reports as `NoCoverage`. A `NoCoverage` mutant counts against the score (see [Effect on Mutation Score](#effect-on-mutation-score)); the complementary existing test `GetCountry_ShouldThrowException_WhenStateIsUndefined` uses `(AddressState)999`, which is rejected by `Guard.IsDefined` before the statement is ever reached, so the final throw is genuinely untestable.

3. **Why a suppression instead of a restructure:**
   Three alternatives were considered and rejected on 2026-10-20:
   - **Exhaustive tail (`return Country.Canada;` without a guard):** deletes the defensive throw. Adding a new country together with its states later would silently map that country's states to Canada at runtime until the completeness test fails in CI, leaving the shipped runtime behavior wrong in the interim. The `throw` fails fast instead.
   - **Dictionary lookup (`Catalog[state]`):** structurally removes both mutants, but replaces the defensive branch with the BCL `KeyNotFoundException` on the (currently unreachable) failure path, weakening the failure mode without any behavioral benefit on reach inputs, and reformats working code.
   - **Global mutator exclusions in `stryker-config.json`:** would disable genuinely testable `Equality` and `Statement` mutants across the whole project in exchange for addressing two structurally unkillable ones.
   
   The `if`-chain is also the structure that best supports the evolve case above: a future country contributes one more `if (Entries.Any(entry => entry.State == state)) return Country.X;` line before the same catch-all throw, with the catalog-completeness tests extended to the new array.

4. **Conclusion:**
   Suppressed via `// Stryker disable once Equality` on the Canada check and `// Stryker disable once Statement` on the catch-all throw, each pointing back to this section. Both comments were verified in a fresh local Domain run after being added: the `Equality` mutant that previously reported as `Survived` and the `Statement` mutant that previously reported as `NoCoverage` both now report as `Ignored`, confirming the comments are effective and correctly placed. The behavioral half of `GetCountry` remains fully under test via `GetCountry_ShouldReturnCountry_WhenStateIsDefined` (one representative state per country) and the `Guard.IsDefined` rejection tests.

### 8. `Address` Postal Code Switch Default

**File:** [Address.cs](../../ClinicFlow.Domain/ValueObjects/Address.cs)

```csharp
// Stryker disable once Boolean: see docs/tooling/stryker.md, section "8. Address Postal Code Switch Default"
_ => false,
```

Observed mutant (report `StrykerOutput/2026-10-20.17-24-48`): one `Boolean` mutation (`_ => false` to `_ => true`) reporting as `NoCoverage`.

#### Rationale

The arm is unreachable by design: `MatchesCountryPostalCode` is `private static`, and its only caller (`Create`) runs `Guard.IsDefined(country)` before it, so `country` is always one of `Mexico`, `UnitedStates`, or `Canada`, the three explicit arms above. No test can reach the default, and the mutant cannot be killed.

The default is kept anyway as defensive code against a future enum extension (documented structural decision, same spirit as the exhaustive-tail rejection in [section 7](#7-addressstatecatalog-getcountry-exhaustive-mapping), where removing the catch-all was rejected so new values fail fast instead of getting a silent answer). Deleting the arm would also make a new country compile silently as an unreachable `false` default until someone notices the switch.

#### Conclusion
Suppressed via `// Stryker disable once Boolean`. The behavioral arms are covered: every `Create` postal-code path is validated for one representative per country format.
---

## Local Verification Protocol

Before submitting a Pull Request, contributors are expected to run Stryker locally on the affected test projects to ensure no regressions in test coverage.

### Running Stryker Locally

Navigate to the corresponding test project directory and run the Stryker tool:

```bash
# Domain Layer (fast, pure in-memory tests)
cd ClinicFlow.Domain.Tests
dotnet stryker

# Application Layer (fast, pure in-memory tests)
cd ClinicFlow.Application.Tests
dotnet stryker
```

#### Infrastructure Layer & Repository Testing

Infrastructure repository tests run against a real PostgreSQL container via **Testcontainers**. Running mutation testing across the entire Infrastructure project can take 10 to 20+ minutes on local machines, and multiple concurrent test runners can compete for connections and database resources within the container, potentially causing flaky test timeouts or false positives.

For this reason, **it is strongly recommended to target specific repository files with single concurrency (`--concurrency 1`)** when verifying infrastructure changes:

```bash
# Target a specific repository with single concurrency (from the integration test project)
cd ClinicFlow.Infrastructure.IntegrationTests
dotnet stryker -m "**/ScheduleRepository.cs" --concurrency 1

# Or target all repository implementations sequentially
dotnet stryker -m "**/Repositories/*.cs" --concurrency 1
```

For changes covered by the infrastructure unit tests (Services, Time, EF Core model), run Stryker from `ClinicFlow.Infrastructure.Tests` instead; those tests need no database. The `UnitOfWork` lock helpers live in `UnitOfWork.Locking.cs` and are covered by `ClinicFlow.Infrastructure.IntegrationTests`.

For changes to `UnitOfWork.Transactions.cs`, run Stryker from `ClinicFlow.Infrastructure.IntegrationTests` so transaction dispatch changes are mutation-tested by the configuration that includes that file:

```bash
cd ClinicFlow.Infrastructure.IntegrationTests
dotnet stryker -m "**/UnitOfWork.Transactions.cs"
```

### Reviewer and Contributor Checklist

When reviewing mutation test output:

1. **Verify Business Logic Mutants:** Ensure all mutants across Domain, Application, and Infrastructure are killed or suppressed, maintaining a 100% mutation score with zero surviving mutants.
2. **Inspect Any `// Stryker disable` Comment:** Confirm it falls into one of the pre-approved Domain patterns (factory-populated property default, EF Core materialization constructor) or references an entry in [Documented Survived & Equivalent Mutants](#documented-survived--equivalent-mutants). A suppression comment with no corresponding documentation entry (for anything beyond the trivial Domain pattern) should be rejected in review.
3. **No Unjustified Suppressions:** Any newly introduced suppression outside the pre-approved Domain patterns must come with a full proof of equivalence or an explicit cost/benefit rationale added to this document before merging. If in doubt, write the test instead of suppressing the mutant.