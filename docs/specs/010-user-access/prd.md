> **Replaced on 26 Dec 2026.** People no longer wait for approval, and Coffee Codex stores no passwords or emails. Sign-up happens in Auth0, a profile is created on the first visit, and the roles are member, moderator and admin. See `docs/SPEC.md` in coffee-codex-service.

# PRD - 010 User Access & Approval API

# A) Problem Statement

Coffee Codex currently restricts all content creation to administrators, limiting scalability and contribution diversity.

To enable controlled growth while maintaining quality, the system must support public user registration with a manual approval process.

The backend must provide APIs for user signup, email verification, and admin approval workflows, while enforcing role-based access control and user status-driven behavior across the platform.

---

# B) Goals

- allow public user signup
- enforce email verification
- support manual admin approval workflow
- define user roles (admin, contributor)
- define user status (pending, active, rejected)
- enforce authorization rules across APIs
- support retry flow for rejected users

---

# C) Non-Goals

- social login providers
- automated approval logic
- user reputation systems
- profile customization
- audit logs

---

# D) Target Consumers

Primary

- Angular frontend application

Future

- mobile client
- admin tools

---

# E) Assumptions

- email service is available
- authentication middleware exists or will be implemented
- user volume remains < 50
- manual approval is sufficient

---

# F) User Journey

## Signup & Verification

1. User submits signup request
2. System creates user with status = pending
3. Verification email sent
4. User verifies email
5. User can log in (pending state)

---

## Approval

1. Admin retrieves pending users
2. Admin approves or rejects user
3. If approved:
   - status = active
   - all user recipes become public
4. If rejected:
   - status = rejected
   - user may retry signup

---

# G) Functional Requirements

## User Entity

Fields:

```

id
email
password_hash
role (admin | contributor)
status (pending | active | rejected)
email_verified
created_at
approved_at
approved_by

```

---

## Signup

Endpoint:

```

POST /auth/signup

```

Behavior:

- creates contributor user
- sets status = pending
- sends verification email

---

## Email Verification

Endpoint:

```

POST /auth/verify-email

```

Behavior:

- validates token
- sets email_verified = true

---

## Get Current User

```

GET /me

```

Returns user profile and status.

---

## Admin: Get Users

```

GET /admin/users?status=pending

```

Returns list of users filtered by status.

---

## Admin: Approve User

```

POST /admin/users/{id}/approve

```

Behavior:

- sets status = active
- sets approved_at
- sets approved_by
- triggers recipe visibility update

---

## Admin: Reject User

```

POST /admin/users/{id}/reject

```

Behavior:

- sets status = rejected

---

## Authorization Rules

- only admin can access /admin endpoints
- contributor can access own data
- email must be verified before login

---

## State Transitions

```

pending → active
pending → rejected
rejected → pending (via re-signup)

```

---

# H) Non-Functional Requirements

Security

- password hashing required
- email verification enforced
- role-based authorization

Performance

- auth endpoints < 150ms

Availability

- 99.5% uptime

Maintainability

- authentication isolated from domain logic

---

# I) User Stories

## Story: Signup

As a user  
I want to sign up  
So that I can contribute recipes

Acceptance Criteria

- Given valid email
- When signup completes
- Then user created with pending status

Priority: P0

---

## Story: Email Verification

As a user  
I want to verify my email  
So that I can access my account

Acceptance Criteria

- Given valid token
- When verification succeeds
- Then email_verified = true

Priority: P0

---

## Story: Admin Approval

As an admin  
I want to approve users  
So that valid contributors can publish

Acceptance Criteria

- Given pending user
- When approved
- Then status = active

Priority: P0

---

## Story: Rejection

As an admin  
I want to reject users  
So that invalid users are blocked

Acceptance Criteria

- Given pending user
- When rejected
- Then status = rejected

Priority: P0

---

# J) Out of Scope

- user profiles
- password reset
- multi-factor authentication

---

# K) Milestones

MVP

- signup endpoint
- email verification
- approval endpoints

---

# L) Success Metrics

- signup completion rate
- approval rate
- rejection rate

---

# M) Risks & Mitigations

Risk  
Spam accounts

Mitigation  
email verification + manual approval

---

# N) Open Questions

- Should admins be able to deactivate users later?
