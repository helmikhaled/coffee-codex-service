# Plan - 013 Add a Cafe from a Google Link API

- `GoogleLink` (Application) is plain text work without network access: finds the link in the shared text, knows which
  addresses are Google's, and reads the name, type and area from a full address.
- `GoogleLinkReader` (Infrastructure) follows a short link one redirect at a time. Automatic redirects are off, so each
  step is checked first. It reads headers only, with a limit of 4 steps and 5 seconds.
- `StreetFinder` (Infrastructure) asks OpenStreetMap's Nominatim for the street at a position, at most once a second and for
  at most 3 seconds.
- `POST /me/places/from-link` returns the suggestion and saves nothing. The link is in the body, so it is not in access logs.
- `CupService.AddPlaceAsync` saves the cafe as active when the person is a moderator or admin.

The area comes from the position when the link has one, otherwise from an area name in the text. Street names, such as
Jalan Klang Lama, do not count as areas. The type uses the same rules as the OpenStreetMap import.
