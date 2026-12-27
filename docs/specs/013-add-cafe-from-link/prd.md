# PRD - 013 Add a Cafe from a Google Link API

# A) Problem Statement

The cafes come from OpenStreetMap, which misses some, such as Coffee Stain in Bangsar. Members can add a missing cafe by
typing its details, but people usually have it open in Google and tap Share. Pasting that link should fill in the form.

---

# B) Goals

- read the name of a cafe from a link shared from Google Search or Google Maps
- suggest its area, type and street address
- keep the person in charge: nothing is saved until they check the form and add the cafe
- show a cafe at once when a moderator or admin adds it

---

# C) Non-Goals

- reading Google's pages, or using its paid Places API
- copying positions, ratings, reviews, opening hours or photos from Google
- links from other sites

---

# D) Rules

- **No scraping.** Google's short links redirect to a longer address that has the name in it. The service follows the
  short link, reads the name from that address, and stops before the page itself.
- **Only Google.** The service opens only Google's own short links, over HTTPS, and checks every step of the way. A link
  can never make it call another server.
- **Little is kept.** A position in the link is used to suggest the area and street, then dropped.
- **The street comes from OpenStreetMap** (added 26 December 2026), unless the Google Maps link has the address in it. The
  building number is left out, as the nearest building on the map can be a neighbour. OpenStreetMap allows one free lookup a
  second, for people's own requests only. Without an answer the address stays empty.
- The usual rules still apply: the check for similar cafes, 10 new cafes a day, and Klang Valley only.

---

# E) Functional Requirements

```
POST /me/places/from-link
{ "link": "Coffee Stain Bangsar https://share.google/..." }
```

Signed-in members only. The text around the link is ignored, as phones often share both.

```
200 { "name": "Coffee Stain Bangsar", "kind": "Other", "areaSlug": "bangsar",
      "address": "Jalan Telawi 3, 59100, Kuala Lumpur" }
```

`areaSlug` and `address` are null when the link does not tell: links from Google Search have neither address nor position. `400` means that the text has no Google link, the link does not lead to a
place, or Google did not answer. The form can still be filled in by hand.

A cafe that a moderator or admin adds is `active` at once. A member's cafe stays `pending` until 2 other members log a cup
there, as before.

---

# F) Acceptance Criteria

- Given the link that Google shares for Coffee Stain in Bangsar, the name and the area Bangsar come back.
- Links from Google Maps (short, full, and search links) work too.
- The Google Maps link for Coffee Stain in Bangsar also gives its street, and still works when OpenStreetMap does not answer.
- A link to another site, or a Google link that redirects to one, is refused without that site being called.
- A link to a pin without a name is refused.
- A signed-out request is refused.
- A cafe added by an admin is in the public search at once; one added by a member is not.

---

# G) Risks & Mitigations

Google can change its links at any time. The form then says that it could not read the link, and typing still works.
