> **Replaced on 26 Dec 2026.** People no longer wait for approval, and Coffee Codex stores no passwords or emails. Sign-up happens in Auth0, a profile is created on the first visit, and the roles are member, moderator and admin. See `docs/SPEC.md` in coffee-codex-service.

# Plan - 010 User Access & Approval API

This spec expands Coffee Codex from admin-only content management into a controlled contributor model.

The implementation should add backend-owned contributor signup, email verification, manual admin approval, and status-aware authorization while preserving the existing JWT/admin authentication foundation introduced by `009-authentication`.

---

# Scope

In scope

- contributor user lifecycle:
  - signup
  - email verification
  - pending / active / rejected status handling
  - admin approval and rejection
- role model for:
  - `admin`
  - `contributor`
- persistent user records and approval metadata
- `GET /me` current-user profile/status endpoint
- admin user-management endpoints:
  - `GET /admin/users`
  - `POST /admin/users/{id}/approve`
  - `POST /admin/users/{id}/reject`
- recipe publication gating so contributor-owned recipes stay non-public until approval
- retry flow for rejected users
- email delivery abstraction for verification
- automated coverage for state transitions, authorization, and API behavior

Out of scope

- social login providers
- profile editing or profile customization
- password reset
- MFA
- audit logging
- automated approval
- later user deactivation

---

# Planning Notes

- `009-authentication` already added JWT bearer validation and a reusable admin policy. This spec should build on that work instead of re-implementing token validation from scratch.
- `docs/architecture.md` does not yet model users, approval metadata, or recipe publication state. This feature must extend the shared backend model with those concepts.
- The current public recipe surface assumes every recipe is visible. To satisfy the approval workflow safely, this spec should introduce explicit recipe visibility/publication state and update existing public read paths so unpublished contributor recipes cannot leak.
- `Author` is currently a public-facing recipe attribution model. `User` should be introduced as a separate access-control model rather than overloading `Author` with authentication concerns.
- The PRD requires `password_hash`, but the existing codebase already uses bearer-token authentication for admin APIs. The implementation should preserve the current admin auth path and introduce the minimum contributor-auth plumbing needed to support signup, `/me`, and status-aware authorization without breaking existing admin flows.
- Contributor authentication will continue using Auth0-issued bearer tokens. `POST /auth/signup` should provision or link the Auth0 user account and persist the Auth0 `sub` on the local user record so `/me` and future protected contributor flows can resolve the current user deterministically.
- The PRD references login behavior but does not define a login endpoint. This spec therefore stops at signup, verification, approval, and current-user resolution rather than introducing a new backend token-issuance flow.
- Approval behavior must be centralized in application/domain services, not spread across controllers, because approval changes both user state and recipe visibility.
- Rejected-user retry should reuse the same local user record: re-signup resets the account back to `pending`, rotates the stored password hash, resets email verification, and issues a fresh verification token rather than creating duplicate rows for the same email address.
- Email verification is a prerequisite for admin approval. Invalid transitions should fail explicitly for:
  - `active -> active`
  - `rejected -> rejected`
  - approval of unverified users
  - approval or rejection of missing users
  - verification with missing, expired, or already-consumed tokens
- Recipe ownership should remain distinct from public author attribution. The recipe model should keep `Author` for public DTOs and add separate internal ownership/publication state so contributor-owned recipes can stay private until approval.

---

# Planned File Touchpoints

Domain

- `src/CoffeeCodex.Domain/UserAccess/` for:
  - `User`
  - `UserRole`
  - `UserStatus`
  - email-verification token entity or equivalent
- `src/CoffeeCodex.Domain/Recipes/Recipe.cs`
- `src/CoffeeCodex.Domain/Recipes/Author.cs` only if a stable link between author profile and user account is required

Application

- `src/CoffeeCodex.Application/UserAccess/Commands/`
- `src/CoffeeCodex.Application/UserAccess/Queries/`
- `src/CoffeeCodex.Application/DependencyInjection.cs`
- application service interfaces for:
  - password hashing
  - email sending
  - token generation/validation
  - current-user resolution
  - user and recipe access reads/writes

Infrastructure

- `src/CoffeeCodex.Infrastructure/Persistence/CoffeeCodexDbContext.cs`
- `src/CoffeeCodex.Infrastructure/Persistence/Configurations/`
- `src/CoffeeCodex.Infrastructure/Persistence/Migrations/`
- `src/CoffeeCodex.Infrastructure/DependencyInjection.cs`
- infrastructure services for:
  - user persistence
  - verification-token persistence
  - email delivery implementation
  - hashing/token helpers
  - current-user data access

API

- `src/CoffeeCodex.API/Program.cs`
- `src/CoffeeCodex.API/Authentication/` for any shared policy/current-user helpers
- `src/CoffeeCodex.API/UserAccess/` for signup, verification, current-user, and admin-user controllers

Tests

- `tests/CoffeeCodex.RecipeListing.Tests/Application/`
- `tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/`
- `tests/CoffeeCodex.RecipeListing.Tests/Api/`

---

# Phase 1 - Lock The Identity And Approval Contract

Define the user-access rules before changing the model.

Work

- confirm the user aggregate fields from the PRD:
  - `id`
  - `email`
  - `password_hash`
  - `role`
  - `status`
  - `email_verified`
  - `created_at`
  - `approved_at`
  - `approved_by`
- define the canonical state transitions:
  - `pending -> active`
  - `pending -> rejected`
  - `rejected -> pending` through re-signup
- define which endpoints are public, authenticated, and admin-only:
  - public:
    - `POST /auth/signup`
    - `POST /auth/verify-email`
  - authenticated user:
    - `GET /me`
  - admin-only:
    - `GET /admin/users`
    - `POST /admin/users/{id}/approve`
    - `POST /admin/users/{id}/reject`
- define rejected-user retry to reuse the same user row
- define the approval side effect on recipes:
  - contributor-owned recipes remain non-public until approval
  - approval publishes the contributor's eligible recipes
- define contributor identity resolution:
  - Auth0 remains the token issuer
  - signup provisions or links the Auth0 user account
  - the local user stores the Auth0 `sub`
  - `/me` resolves the authenticated principal from the bearer-token subject claim
- lock the `/me` response shape so frontend clients can branch on role, status, and verification state
- align the feature boundary with `009-authentication` so admin bearer validation remains intact

Outcome

- identity lifecycle, state transitions, and endpoint protection rules are unambiguous before implementation starts

---

# Phase 2 - Extend The Domain Model

Add the domain concepts needed to represent contributor access and approval.

Work

- add a `User` aggregate in a new `UserAccess` domain area
- add enums for:
  - `UserRole`
  - `UserStatus`
- add approval metadata and verification state to the user model
- add a verification-token entity or equivalent domain concept with:
  - token value or token hash
  - expiration
  - single-use semantics
  - relation to user
- keep `Author` as a public presentation concept and define a stable relationship between recipes and the user account responsible for moderation/visibility
- extend `Recipe` with publication state or equivalent visibility flag so the public API can hide unapproved contributor content

Outcome

- the domain can represent contributor lifecycle, admin decisions, and recipe-publication rules cleanly

---

# Phase 3 - Expand Persistence And Database Schema

Persist the new user-access model and wire it into the existing EF Core setup.

Work

- add DbSets for users and verification tokens
- add EF Core configuration for:
  - `users`
  - verification-token table
  - any new recipe visibility/ownership columns
- add constraints and indexes for:
  - unique normalized email
  - user status filtering
  - approval foreign keys
  - token lookup and expiration cleanup
  - recipe visibility queries
- add migration(s) for the new schema
- update database initialization and seed/bootstrap behavior as needed so local development still starts predictably

Outcome

- the database model supports user lifecycle, verification lookup, and publication filtering efficiently

---

# Phase 4 - Introduce Access Services And Application Boundaries

Add the application-layer contracts that keep auth and approval logic out of controllers.

Work

- define application interfaces for:
  - user repository or read/write services
  - verification-token store
  - password hashing
  - email sending
  - clock/time access
  - current-user lookup
- register new handlers and validators in Application DI
- register new infrastructure implementations in Infrastructure DI
- choose one consistent place for user-state transition rules so approval, rejection, verification, and retry flows reuse the same logic

Outcome

- the use cases are isolated behind application contracts and can be tested without HTTP concerns

---

# Phase 5 - Implement Public Signup And Verification

Deliver the contributor onboarding flow.

Work

- implement `POST /auth/signup`
- validate:
  - email shape
  - password strength
  - duplicate-email handling
  - rejected-user retry rules
- on signup:
  - create contributor user
  - set `status = pending`
  - hash and store the password
  - create verification token
  - dispatch verification email
- implement `POST /auth/verify-email`
- validate token:
  - exists
  - not expired
  - not already used
  - belongs to the expected user
- on verification:
  - set `email_verified = true`
  - invalidate the token

Outcome

- contributors can register safely and complete email verification before broader account access is granted

---

# Phase 6 - Implement Current-User And Admin Approval Flows

Add the operational API surface for user visibility and moderation.

Work

- implement `GET /me`
- resolve the authenticated principal to the stored user record
- return current user identity, role, status, and verification information
- implement `GET /admin/users?status=...`
- implement `POST /admin/users/{id}/approve`
- on approval:
  - set `status = active`
  - set `approved_at`
  - set `approved_by`
  - publish the contributor's eligible recipes
- implement `POST /admin/users/{id}/reject`
- on rejection:
  - set `status = rejected`
  - keep approval metadata rules consistent
- guard invalid transitions explicitly:
  - approving already active users
  - rejecting already rejected users
  - approving unverified users if verification is required first

Outcome

- admins can manage contributor access through explicit, testable state transitions

---

# Phase 7 - Enforce Authorization And Publication Rules Across Existing APIs

Prevent approval-state leakage and keep current admin/public behavior coherent.

Work

- keep admin endpoints behind the shared admin policy from `009-authentication`
- add or extend authenticated-user policy/guards for contributor-only surfaces such as `/me`
- enforce status-driven behavior:
  - unverified users cannot complete authenticated contributor flows that require verified identity
  - pending users can see their own account state but not gain active-only capabilities
  - rejected users are blocked except for retry/recovery behavior defined by the PRD
- update current public recipe paths so they only operate on public recipes:
  - `GET /recipes`
  - `GET /recipes/{id}`
  - `GET /recipes/random`
  - `POST /recipes/{id}/view`
- ensure future contributor-owned recipes can exist without becoming public prematurely

Outcome

- authorization and publication behavior stay correct across both the new user APIs and the existing recipe APIs

---

# Phase 8 - API Contracts, Configuration, And Delivery Integrations

Finish the HTTP surface and supporting runtime configuration.

Work

- add request/response models for signup, verification, current-user, and admin-user endpoints
- keep validation and response semantics consistent with the current controller style
- add configuration for email delivery and any user-access token settings
- keep secrets and raw verification tokens out of logs and docs
- update OpenAPI metadata if protected user-management routes need clearer development visibility

Outcome

- the feature is reachable through stable, documented API contracts and deployable configuration

---

# Phase 9 - Testing And Verification

Protect the new lifecycle with focused automated coverage and regression checks.

Work

- add application tests for:
  - signup validation
  - invalid state transitions
  - approval/rejection rules
  - verification token handling
- add persistence tests for:
  - unique email constraints
  - publication updates on approval
  - status-based user filtering
  - token persistence and expiration behavior
- add API/integration tests for:
  - signup success
  - duplicate signup failure
  - email verification success/failure
  - `/me` behavior by user state
  - admin list/approve/reject endpoints
  - admin authorization enforcement
  - public recipe endpoints continuing to hide non-public recipes
- run the existing recipe and auth regression suite after the changes

Outcome

- the contributor lifecycle is protected without regressing the current public and admin API surface

---

# Suggested Implementation Order

1. Lock the identity, status, and publication contract.
2. Add the new domain types and recipe visibility model.
3. Expand EF Core mappings, schema, and bootstrap data.
4. Add application service contracts, validators, and DI wiring.
5. Implement signup and email verification.
6. Implement `/me`, admin list, approve, and reject flows.
7. Enforce publication and authorization rules across existing endpoints.
8. Add configuration, integrations, and end-to-end tests.

---

# Completion Criteria

The feature is complete when:

- public users can sign up as contributors
- signup creates a pending contributor account with a hashed password
- verification emails can be issued and consumed safely
- `GET /me` returns the authenticated user's current status
- admins can list, approve, and reject users
- approval records `approved_at` and `approved_by`
- rejected users can retry according to the documented rules
- contributor-owned recipes remain hidden until approval and become public on approval
- existing public recipe endpoints continue working, but only for public recipes
- admin routes remain protected by the established auth pipeline
- automated coverage exists for state transitions, authorization, and recipe-publication side effects

---

# Follow-On Dependencies

This feature should leave the codebase ready for:

- contributor recipe submission and editing
- richer contributor authorization rules
- future admin moderation screens
- later notification or audit-log enhancements

It should also establish reusable patterns for:

- user-lifecycle commands and queries
- approval-state transitions
- publication gating across recipe queries
- current-user resolution in the API layer
