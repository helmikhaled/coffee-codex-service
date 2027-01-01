# Changelog

Versions follow [Semantic Versioning](https://semver.org/).

## 1.2.0

### Added

- A cup can be saved before its comparisons, which move it afterwards

### Changed

- The latest cups include drinks that are not on our list, as they were typed

## 1.1.1

### Fixed

- The preview picture of a Dirty Latte has no ice, like the drink in the app

## 1.1.0

### Added

- An overview of every cafe and recipe for moderators, with what needs attention and why
- Moderators can put a cafe right: listed twice, wrong address, no position, closed or hidden
- A read-only setting, to look at live data from your own computer without changing it

## 1.0.6

### Fixed

- More added cafes show for "near me", when Google writes their street in another way than the map

## 1.0.5

### Fixed

- Added cafes also show for "near me" when their address has a section without a space, such as "Jalan SS21/58"

## 1.0.4

### Fixed

- Added cafes also show for "near me" when only their building is on the map, and not their street
- Cafes that were added while the map did not answer get their position the next night

## 1.0.3

### Fixed

- Cafes that people add with an address show for "near me", by the middle of their street
- A cafe outside Klang Valley is refused, also from a Google link or by its postcode

## 1.0.2

### Fixed

- Moderators and admins can add more than 10 places and 5 recipes a day

## 1.0.1

### Fixed

- The pictures of a live recipe stay until the ones that replace them are approved
- New pictures that a moderator saves in the form are approved, instead of staying hidden

## 1.0.0

"Rank Every Cup": from a library of recipes to a place where people who drink coffee help the people who make it. Why and how is in
the [build spec](docs/SPEC.md).

### Added

- Cafes in Klang Valley from OpenStreetMap, by area, distance and drink, and adding one from a Google Maps link
- Logging a cup with scores, a photo and the price paid, also without an account
- Ratings for each drink at each cafe, once 3 people have scored it, and usual prices
- One list of 48 drinks that ties cups, menus and recipes together
- Recipes from members, with a review by moderators, remixes and ratings
- Photos from members, private until they may be seen
- Moderators, reports, and deleting your own account
- Pictures for shared links

### Changed

- Data moved from PostgreSQL to Azure Table, Blob and Queue Storage, see the [decision records](docs/adr/README.md)
- Everyone can have an account. Roles are member, moderator and admin, and are kept in our own data

### Removed

- The recipes of the first version. They are [kept to read](docs/first-recipes.md)
- Invitations and approval of accounts
