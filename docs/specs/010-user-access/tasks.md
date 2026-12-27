> **Replaced on 26 Dec 2026.** People no longer wait for approval, and Coffee Codex stores no passwords or emails. Sign-up happens in Auth0, a profile is created on the first visit, and the roles are member, moderator and admin. See `docs/SPEC.md` in coffee-codex-service.

# Tasks - 010 User Access & Approval API

Tasks must be executed sequentially.

---

# Task 1 - Finalize The Identity And Approval Contract [x]

Lock the implementation contract before code changes begin.

Define:

- the canonical `User` fields and enums from `prd.md`
- whether rejected-user retry reuses the same record or recreates a pending account
- the exact approval preconditions:
  - whether email verification is required before approval
  - which invalid transitions must fail
- how recipe ownership maps to access control without collapsing `Author` into `User`
- how recipe publication state is represented and filtered by existing public endpoints
- how contributor identity is resolved for `/me` alongside the existing admin authentication stack

Verify:

- the chosen contract stays aligned with `docs/vision.md` and `docs/architecture.md`
- the boundary clearly extends `009-authentication` instead of duplicating it
- the plan covers the PRD side effect that approved users publish their recipes

---

# Task 2 - Add User Access Domain Types [x]

Create the domain model for contributor lifecycle and approval.

Add:

- `User`
- `UserRole`
- `UserStatus`
- email-verification token entity or equivalent domain type

Include:

- `email_verified`
- `approved_at`
- `approved_by`
- status-transition invariants needed by approval and rejection flows

Verify:

- the domain model can represent every user field required by `prd.md`
- role, status, and verification concepts are separated clearly

---

# Task 3 - Extend Recipe Ownership And Publication Modeling [x]

Prepare the recipe domain for approval-driven visibility.

Update:

- `src/CoffeeCodex.Domain/Recipes/Recipe.cs`
- related domain types only where required

Add:

- contributor ownership or a stable link back to the responsible user/account
- explicit publication or visibility state needed to hide unapproved contributor recipes

Verify:

- the model supports "approve user -> publish user recipes"
- public attribution through `Author` remains intact

---

# Task 4 - Expand EF Core DbContext And Entity Configurations [x]

Wire the new user-access model into persistence.

Update:

- `src/CoffeeCodex.Infrastructure/Persistence/CoffeeCodexDbContext.cs`
- `src/CoffeeCodex.Infrastructure/Persistence/Configurations/`

Add configuration for:

- `users`
- verification-token storage
- new recipe visibility/ownership columns and relationships

Include:

- keys
- foreign keys
- required fields
- enum conversions
- delete/update behavior consistent with approval history

Verify:

- the EF model builds cleanly
- the new relationships do not break current recipe mappings

---

# Task 5 - Add Schema Migrations, Indexes, And Bootstrap Adjustments [x]

Create the database support needed by the new lifecycle.

Add or update:

- EF Core migration(s)
- seed/bootstrap logic if required for local startup

Include schema support for:

- unique normalized email
- user-status filtering
- approval foreign-key lookup
- verification-token lookup and expiration handling
- recipe-publication filtering

Verify:

- migrations apply cleanly
- local database initialization still works predictably

---

# Task 6 - Add User Access Service Contracts And DI Wiring [x]

Introduce the application and infrastructure boundaries needed by the feature.

Add:

- user repository or read/write service interfaces
- verification-token service/store interface
- password-hashing abstraction
- email-delivery abstraction
- current-user resolution abstraction
- clock/time abstraction if needed by token expiration and approval timestamps

Update:

- `src/CoffeeCodex.Application/DependencyInjection.cs`
- `src/CoffeeCodex.Infrastructure/DependencyInjection.cs`

Verify:

- controllers will be able to depend on handlers only
- user-access logic remains isolated from the API layer

---

# Task 7 - Implement Signup Validation And Command Handling [x]

Create the contributor signup use case.

Add:

- signup command
- signup validator
- signup handler

Implement:

- contributor role assignment
- `pending` initial status
- password hashing
- duplicate-email handling
- rejected-user retry behavior

Verify:

- successful signup creates a pending contributor account
- invalid or duplicate inputs fail through the established validation pattern

---

# Task 8 - Implement Verification Token Creation And Email Dispatch [x]

Support email verification after signup.

Add or update:

- verification-token generation logic
- token persistence
- email-sending workflow

Implement:

- single-use token behavior
- expiration rules
- verification-email composition and dispatch through an abstraction

Verify:

- signup produces a usable verification token
- delivery behavior can be tested without a live email provider

---

# Task 9 - Implement Email Verification Command Handling [x]

Complete the email-verification flow.

Add:

- verify-email command
- validator if needed
- handler

Implement:

- token lookup
- expiration checks
- single-use enforcement
- `email_verified = true`
- token invalidation after success

Verify:

- valid tokens mark the user verified
- expired, missing, or reused tokens fail explicitly

---

# Task 10 - Add Current-User Resolution And The `/me` Query [x]

Expose the authenticated user's access state.

Add:

- current-user query
- current-user response DTO
- principal-to-user resolution logic

Implement:

- lookup of the authenticated user record from request identity
- return of email, role, status, and verification metadata

Verify:

- `/me` can return the correct user profile for an authenticated request
- missing or unmapped identities fail safely and explicitly

---

# Task 11 - Implement Admin User Listing By Status [x]

Add the admin read model for moderation.

Add:

- admin users query
- query handler
- response DTO for admin-facing user summaries

Implement:

- status filtering for `pending`, `active`, and `rejected`
- ordering that makes moderation predictable

Verify:

- admins can retrieve pending-user lists required by the PRD
- filtering does not expose unrelated data shapes

---

# Task 12 - Implement User Approval Command Handling [x]

Add the core activation workflow.

Add:

- approve-user command
- handler

Implement:

- transition from `pending` to `active`
- `approved_at` timestamp
- `approved_by` reference
- publication of the contributor's eligible recipes

Verify:

- approved users become active
- approval metadata is recorded
- recipe visibility updates happen atomically with approval

---

# Task 13 - Implement User Rejection Command Handling [x]

Add the rejection workflow required by moderation.

Add:

- reject-user command
- handler

Implement:

- transition from `pending` to `rejected`
- explicit handling of invalid transitions
- preservation of data needed for rejected-user retry

Verify:

- rejected users move to the correct terminal state
- later retry behavior remains possible without corrupting approval history

---

# Task 14 - Update Existing Recipe Queries And View Recording To Honor Publication State [x]

Prevent unpublished contributor recipes from leaking through existing public APIs.

Update:

- recipe listing reads
- recipe detail reads
- random recipe reads
- recipe view recording

Implement:

- filtering so only public recipes are reachable through anonymous endpoints
- not-found behavior for unpublished recipes on public routes

Verify:

- public recipe APIs remain functional for public content
- unpublished contributor recipes are excluded consistently across all existing surfaces

---

# Task 15 - Extend Authorization Policies And Status Guards [x]

Apply the new access rules consistently.

Update:

- `src/CoffeeCodex.API/Authentication/`
- `src/CoffeeCodex.API/Program.cs`
- endpoint attributes or policy usage where needed

Implement:

- continued admin-only protection for `/admin/**` routes
- authenticated-user protection for `/me`
- status-aware guards that prevent blocked account states from using protected contributor behavior beyond what the PRD allows

Verify:

- admin routes still rely on the shared auth foundation from `009-authentication`
- contributor-only behavior is not accidentally exposed anonymously

---

# Task 16 - Expose The User Access API Endpoints [x]

Add the HTTP surface for the new feature.

Add:

- public auth controller or equivalent for:
  - `POST /auth/signup`
  - `POST /auth/verify-email`
- current-user controller or equivalent for:
  - `GET /me`
- admin user-management controller or equivalent for:
  - `GET /admin/users`
  - `POST /admin/users/{id}/approve`
  - `POST /admin/users/{id}/reject`

Implement:

- request binding
- handler delegation
- response metadata
- validation-error handling consistent with the current controller style

Verify:

- the full user-access surface is reachable through the API
- route protection matches the feature contract

---

# Task 17 - Add Configuration And Testable Delivery Infrastructure [x]

Finish the runtime dependencies needed by the feature.

Update:

- API configuration files if new settings are required
- test infrastructure for email and user-access flows

Include:

- placeholder configuration for email delivery
- safe handling of token and secret configuration
- test doubles or fake implementations where external delivery is not desirable

Verify:

- the feature can boot locally with clear configuration requirements
- no secrets or raw tokens are exposed through logs or docs

---

# Task 18 - Add Automated Coverage For User Lifecycle And Authorization [x]

Protect the new behavior with focused tests.

Add tests for:

- signup success
- signup duplicate-email failure
- rejected-user retry behavior
- verification success
- verification failure for invalid, expired, or reused tokens
- `/me` success and authorization failure cases
- admin user listing by status
- approve and reject flows
- recipe-publication side effects after approval
- public recipe endpoints excluding unpublished recipes
- admin authorization enforcement on `/admin/users` endpoints

Verify:

- user lifecycle, moderation, and publication rules are covered at application, persistence, and API levels

---

# Task 19 - Run Focused Regression And Smoke Verification [x]

Confirm the new feature does not break the current backend surface.

Execute:

- the repository test suite covering recipe APIs, authentication, and the new user-access slice

Validate:

- existing public recipe behavior still works for public recipes
- admin auth remains intact
- the documented signup, verification, `/me`, approval, and rejection flows behave as planned

Verify:

- the implementation matches `docs/specs/010-user-access/prd.md` and `docs/specs/010-user-access/plan.md`

---

# Completion

User access is complete when:

- contributor signup and email verification work
- admin approval and rejection work
- `/me` exposes the authenticated user's status correctly
- recipe publication follows approval state
- admin and contributor authorization rules are enforced consistently
- automated coverage protects the main lifecycle and regression paths
