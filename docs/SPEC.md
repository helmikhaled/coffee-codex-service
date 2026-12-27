# Coffee Codex build spec

Dec 25, 2026 · @Helmi

This spec turns the Rank Every Cup recommendation into work a coding agent can build, milestone by milestone. Coffee Codex is a free, non-commercial passion project: no payments, ads, paid tiers or paid placement, and running costs held to free hosting tiers plus the domain. It matches the clickable Coffee Codex mockup, and the research behind it is in a relaunch research document. Both are private.

**Updated 26 Dec 2026:** the revamp improves the two existing repositories. An earlier version of this spec replaced them with a new Next.js app; that was a misunderstanding, and that code stays unmerged on the `revamp` branch for reference only.

- **coffee-codex-client** (Angular) holds every page. It stays on Azure Static Web Apps.
- **coffee-codex-service** (.NET) holds the data, rules and permissions. It stays on Azure Container Apps.
- Auth0 stays for sign-in. The data moves from Postgres to Azure Storage (decided 26 December 2026, see "Data in Azure Storage").
- There are three roles: member, moderator and admin. Recipe uploads stay and join the ranking.
- Work happens on the `rank-every-cup` branch in both repositories. Merging to `main` deploys, so the owner approves every push, pull request and merge.

## Guiding principles

Coffee Codex exists so that people who drink coffee help the people who make it, and coffee in Malaysia gets better with every
cup. The owner's manifesto sets eight beliefs. Every page, text and rule is checked against them.

1. **Every cup is feedback**, to the next person who orders it and to the person who made it.
2. **We rank the drink, not the place.** The best cup wins, wherever it is.
3. **Every kind of coffee counts.** Kopi O and a V60 are treated the same, and each is judged as what it is.
4. **Honest, kind and specific.** "Too sweet, milk too hot" helps a barista. "One star" does not.
5. **Try more.** We encourage new cafes and new drinks, without pressure.
6. **Good cups deserve to be found**, also in small shops.
7. **Great coffee belongs at home, too.** Recipes are open, and ranked by people who brewed them.
8. **Real people, real cups.** No paid rankings, no bought reviews, and no scores from other sites.

The loop: find it, drink it, rank it. The best rise, and everyone improves. In short: **Find it. Make it. Rank it.**

## Working rules

- Build step by step, in the order under "Steps". Stop after each step for review.
- For each piece of work: write the code, test the logic, run the build and all tests in both repositories, then commit.
- Commit messages follow Conventional Commits; the pipeline derives the next semantic version from them (`feat` → minor, `fix` → patch).
- No payments, ads, tracking or paid services without asking first.
- Do not change the live database, live settings or any Azure resource without asking first. The API creates missing tables when it starts.
- Never print, log or commit secrets. Local ones go in `appsettings.Local.json`, which git ignores.
- No scraping of Google Maps, chain store locators or any site whose terms forbid it.
- Old `/r/` recipe links must keep working.
- Explain any change to the data model beyond this spec.

## Product scope

The MVP is a mobile-first web app for Klang Valley that lets people log and rank cups, vote in Menu Battles, take the Kopi Code quiz and share cards of the results. Everything else waits until people are using it.

**Decided on 26 December 2026:** Coffee Codex opens at New Year 2027 for the whole of Klang Valley. Menu Battles and the quiz come after the
launch. Recipes are added as we go, and the first members add popular cafes that are missing.

**In the MVP**

- Browsing everything, the quiz and up to 5 Battle votes a day without an account, so a shared link works straight away.
- Sign-in through the existing Auth0 setup (Google, a password or a code by email), public profiles with a handle, and account deletion. Existing accounts carry over.
- Three roles: member, moderator and admin, with the permissions under “Roles” below.
- Place search over pre-loaded cafes, kopitiams, mamaks and chain outlets in Klang Valley, plus “add a missing place”.
- Logging a cup: place, drink, reaction (loved it, it was fine, not for me), optional quick notes such as “too sweet”, note and photo.
- Home brews: “I brewed this” on any recipe logs a cup made at home, ranked like any other.
- Pairwise ranking that turns each cup into a personal score out of 10 and a rank on your list.
- Crowd scores per drink at a place and per recipe, shown once enough people have ranked it.
- Recipes in a “Brew at home” section: every existing recipe migrated, new uploads by members with a quick moderator review, “remix of” and “tastes like” links.
- Community tags on places: open late, fast wifi, power plugs, work-friendly, prayer room nearby.
- Menu Battles: weekly matchups.
- Kopi Code quiz (8 questions, 4 results) and a kopitiam order guide, in English and Bahasa Melayu.
- Share cards: personal top 5, monthly recap, battle result, quiz result, place ranking badge.
- Public, server-rendered pages for places, areas, drinks, recipes and “best X in Y” lists.
- Following friends and a simple friends feed.
- A few badges (Kopi Explorer, Night Owl, Home Barista, Founding Member, state passport).
- Reporting, a moderator queue and admin tools.
- Free cafe page claims, so owners can fix hours and download their badge.

**Not in the MVP**

- Any money feature: payments, ads, Pro tier, paid placement or paid cafe profiles. Coffee Codex stays free and non-commercial.
- Native iOS or Android apps. The web app is installable (“add to home screen”) instead.
- A map view. Lists by area come first; a map can follow later.
- Halal or Muslim-friendly tags. A wrong crowd tag can mislead people about their religious practice, so this waits for a version that links to the official certification listing instead of crowd votes.
- Areas outside Klang Valley until it is working there; Penang and Johor Bahru come next.

## Stack and hosting

| Layer | Choice |
| --- | --- |
| Pages | Angular 21 with signals and Tailwind CSS, on Azure Static Web Apps |
| API | .NET 10 Web API, on Azure Container Apps |
| Data | Azure Table Storage, with a queue for work that can wait a few seconds. Search runs in the API's memory |
| Sign-in | Auth0 (Google or email). Passwords and emails stay in Auth0 |
| Photos | Private Azure Blob Storage, served by the API, which decides who may see each one |
| Place data | OpenStreetMap, imported once and then edited by members |
| Languages | English and Bahasa Melayu |
| Tests | xUnit and Azurite (a local copy of Azure Storage) for the API, Vitest for the client, GitHub Actions for both |

**Still to decide**

- **Search engines and link previews.** Angular builds its pages in the browser, so crawlers and chat apps see an empty page. A solution is proposed and agreed before share cards (step 4).

**Rules**

- Every permission check happens in the API. The client only hides what a person cannot use.
- Resize photos in the browser to 1080 px wide WebP before upload, or JPEG where the browser cannot write WebP. The API takes up to 1 MB and checks that it is an image.
- Update crowd scores when a cup is logged, with a full rebuild every hour. Place ratings are stored on the place, brought forward from step 7 so search can sort by them. Drink scores and recipe scores are also here now, ahead of step 7.
- Ratings are Coffee Codex members' own. Google's terms do not allow its ratings to be stored, so they cannot be sorted. Cafe links open Google Maps.
- Open and close Battles by their start and end times when a page loads, not by a scheduled job.

## Data model

These are the kinds of data in the MVP, added one step at a time. "Data in Azure Storage" says where each is kept. Every id is a UUID unless noted, and timestamps (`created_at`, `updated_at`) are left out below. All database access runs in the API, which checks the signed-in person’s role before every write.

| Table | Key fields | Who can write |
| --- | --- | --- |
| `profiles` | `id`, `auth0_sub` (unique, from Auth0), `handle` (unique), `display_name`, `avatar_url`, `home_area_id`, `kopi_code`, `role` (member, moderator, admin), `is_private`, `is_founding_member` | The person, own row; admin changes `role` |
| `areas` | `slug`, `name`, `state`, `parent_id` (Bangsar → Kuala Lumpur) | Admin |
| `chains` | `slug`, `name` (ZUS Coffee, Kopi Kenangan, Gigi Coffee…) | Admin |
| `places` | `slug`, `name`, `kind` (specialty, kopitiam, mamak, chain\_outlet, other), `chain_id`, `area_id`, `address`, `lat`, `lng`, `osm_id`, `hours_text`, `status` (active, pending, closed, hidden), `created_by`, `claimed_by`, `aliases` (other names, such as Chinese ones, for search) | Members add as pending; moderators approve; claim holder edits details |
| `drinks` | `slug`, `name`, `category` (espresso\_milk, black, kopitiam, tea, matcha, other), `aliases` (text array) | Admin; members suggest |
| `recipes` (today's table, extended) | existing columns, plus `owner_profile_id`, `status` (live, pending, rejected, hidden), `tastes_like`, `remix_of_id` | Members create as pending and edit their own; moderators set status |
| `checkins` | `user_id`, `place_id` (null for a home brew), `recipe_id` (set for a home brew), `drink_id`, `custom_drink`, `reaction` (loved, fine, not\_for\_me), `note` (280 chars), `photo_id`, `visibility` (public, private), `personal_score` (0–10, 1 decimal), `personal_rank` | The person, own rows |
| `comparisons` | `user_id`, `new_checkin_id`, `other_checkin_id`, `result` (better, worse, tie) | The person, own rows |
| `crowd_scores` | `place_id` or `recipe_id`, `drink_id` (null = whole place), `score`, `raters`, `rank_in_area` | Server only, updated on each new cup and rebuilt daily |
| `place_tags` (the name `tags` was already used by recipes) | `slug`, `label_en`, `label_ms` | Admin |
| `place_tag_votes` | `place_id`, `tag_id`, `user_id`, `value`; unique per person, place and tag | Members |
| `follows` | `follower_id`, `followee_id` | The follower |
| `battles` | `slug`, `title`, `area_id`, `starts_at`, `ends_at`, `status` (draft, scheduled, closed) | Admin |
| `battle_matchups` | `battle_id`, `position`, `a_label`, `a_brand`, `b_label`, `b_brand`, `a_votes`, `b_votes` | Admin; vote counts by server only |
| `battle_votes` | `matchup_id`, `voter_key` (profile id, or hashed cookie for signed-out voters), `choice` (a, b); unique per matchup and voter | Server only |
| `quiz_results` | `user_id` (nullable), `anon_key`, `code`, `answers` (jsonb), `locale` | Server only |
| `user_badges` | `user_id`, `badge_slug`, `earned_at` | Server only |
| `reports` | `reporter_id`, `target_type` (place, checkin, recipe, photo, profile), `target_id`, `reason`, `status` (open, actioned, dismissed), `handled_by` | Members create; moderators update |
| `moderation_log` | `actor_id`, `action`, `target_type`, `target_id`, `note` | Server only, written on every moderator or admin action |
| `place_claims` | `place_id`, `user_id`, `role_note`, `status` (pending, approved, rejected) | Members create; admin approves |

Quiz questions, quiz results text, badge rules and the kopitiam order guide live in typed config files in the code, not the database, so they ship with translations and need no admin screens. Areas, chains, drinks and place tags are in the code too, since they change only with a new version.

## Ranking and crowd score rules

Personal scores come from where a cup sits on your own list, and crowd scores average those personal scores across people. Both live in one tested module in the API, so every rule below has a unit test.

**Personal ranking**

1. A ranked entry is one place and drink pair per user. Logging the same pair again re-ranks that entry; older check-ins stay as history for stats and badges.
2. The reaction picks a band: loved = 6.7 to 10.0, fine = 3.4 to 6.6, not for me = 0.0 to 3.3.
3. Within the band, the new entry is placed by binary insertion: the app asks “which was better?” against the middle entry of the remaining range, at most 3 times. “Too close to call” places it directly above the entry it was compared with.
4. The first entry in an empty band needs no comparison.
5. After insertion, scores in the band are spread evenly from top to bottom (score = band top − (position + 0.5) × band width ÷ entries in band), rounded to 1 decimal.
6. `personal_rank` is the position across all bands, highest score first.

**Crowd scores** (updated for the affected place, drink and recipe each time a cup is logged, and fully rebuilt once a day)

- For each place and drink pair, take each eligible user’s personal score for it, then smooth toward the mean for that drink across the area, so one rave review cannot top a list:

```latex
\text{crowd score} = \frac{n\,\bar{x} + k\,m}{n + k}, \quad k = 5
```

- Here n is the number of eligible raters, x̄ their average personal score and m the area mean for that drink.
- A place has no overall score, because we rank the drink and not the place.
- Scores stay hidden until 3 people have ranked the pair, and show an “early” label until 10.
- Drinks at a cafe are smoothed toward the average for that drink in all of Klang Valley, not in one area, until areas have enough ratings.
- The latest cups on the home page show the drink and the place, never the person, until public profiles are built.
- Area lists (“Top iced lattes in Bangsar”) need at least 5 raters per place. “Trending” lists count “loved it” check-ins from the last 30 days.

**Logging without signing in** (decided 26 December 2026): anyone can log up to 30 cups and gets scores and a ranked list. The cups stay in that browser and count toward nothing. Signing in moves them into the account in their order, mixed with cups already there by score, within the limit of 30 a day. They are dated the day they are moved. The ranking rules therefore also exist in the client (`cup-ranking.ts`), with the same test cases.

**Prices** (added 26 December 2026): after the score, people can say what they paid for the drink alone, from RM 0.50 to RM 200. It is optional and saved as `price` on `checkins`. Cafe results show up to 3 drinks per place as the middle half of prices (“Latte, usually RM 12–14”), from each person’s latest price in the past 12 months. It needs 3 people who also count toward crowd scores, leaves out prices more than 2.5 times above or below the middle one, and never shows one person’s price. “Best value” sorting waits until there are enough prices.

**Who counts toward crowd scores**

- People with a confirmed email address, from their first cup ([spec](specs/019-email-code/prd.md)). One address is one person. Throwaway addresses, and people whose scores a moderator left out, do not count.
- Not the approved claim holder of that place.
- Private check-ins count toward scores but never show the person.

**Home brews and recipes**

- “I brewed this” creates a check-in with `recipe_id` set and no place, then runs the same reaction and comparison steps, so a home brew sits on the same list as cafe cups.
- A recipe’s crowd score uses the same formula over the home brews of that recipe, with m as the mean of all recipe scores. It shows after 3 home brews.
- Today’s “brews” counts (page views) are kept and shown as “brewed 98 times before the relaunch” until real home brews replace them; they never feed the score. The app no longer counts page views.
- Up to 5 new recipes a day. Changing a live recipe keeps it live and puts it back in the moderators' queue; changing any other sends it for review again. The reason for a rejection is read from the moderation log.
- “Best recipes” lists sort by crowd score, “Newest” by publish date, and “Our picks” keeps today’s curator order.

## Pages and routes

Every screen in the mockup maps to one route below; public routes are indexable, and signed-in routes are not indexed. Bahasa Melayu versions sit under `/ms/` (for example `/ms/quiz`), with English at the root.

| Route | Mockup screen | Purpose | Access |
| --- | --- | --- | --- |
| `/` | Home (phone and desktop) | Battle card, top and trending lists for your area, Brew at home card, friends feed and your month (signed in), quiz card | Public |
| `/add` | Add | Choose: log a cup, share a recipe, add a missing place | Public; kept on the device until sign-in |
| `/log` | Log and rank a cup | Place, drink and reaction, up to 3 comparisons, result with score, rank, badge and crowd score | Public; kept on the device until sign-in |
| `/add-place` | Add (inline form) | Name, kind, area, pin or address, or a Google link that fills in the name and area ([spec](specs/013-add-cafe-from-link/prd.md)); starts pending | Signed in |
| `/battles`, `/battles/[slug]` | Menu Battle | Live bracket and past results; 5 votes a day signed out, unlimited signed in | Public |
| `/brew` | Brew at home | Recipe library with Top rated, Newest and Our picks, filters and search | Public |
| `/brew/[slug]` | Recipe page (phone and desktop) | Recipe, crowd score, I brewed this, remix, home brews of it, where to drink it out | Public; actions signed in |
| `/brew/new`, `/brew/[slug]/edit` | Share a recipe | Three steps: basics, brew and steps, review; sent to moderators | Signed in; edit by the author or a moderator |
| `/r/[id]` | (today’s links) | Keeps working, and leads to `/brew/[slug]` once that page exists | Public |
| `/u/[handle]` | My list (phone and desktop) | Ranked list with type filters, recipes, badges, follow | Public unless private |
| `/u/[handle]/share`, `/u/[handle]/recap/[yyyy-mm]` | Share card | Top 5 or monthly recap card, share or save | Owner; recap page public |
| `/quiz`, `/quiz/[code]` | Kopi Code quiz | Quiz and the 4 result pages friends land on | Public |
| `/kopi-guide` | Quiz intro | Kopitiam order guide | Public |
| `/p/[slug]` | Cafe page (phone and desktop) | Crowd score, badge, tags, top drinks, recent check-ins, make it at home, claim link | Public |
| `/area/[slug]`, `/area/[slug]/[drink]` | Best in an area | Top places and “best iced latte in Bangsar” lists | Public; noindex under 3 ranked places |
| `/drinks/[slug]` | (desktop lists) | Where a drink scores best across Klang Valley | Public |
| `/settings` | (new) | Handle, home area, private profile, language, export and delete account | Signed in |
| `/my-recipes` | (new) | Recipes that someone shared, and what happens to them | Signed in |
| `/admin/recipes`, `/reports`, `/new-accounts`, `/menus` | (new) | Queues: pending recipes, reports, scores from new accounts, menus. `/mod` leads here | Moderator and admin |
| `/admin/places`, `/admin/users` | (new) | Cafes and roles, later battles, drinks, areas, chains, claims, moderation log | Admin |
| `/manifesto`, `/privacy` | (new) | What Coffee Codex is and what we believe; the privacy notice ([spec](specs/017-ready-for-people/prd.md)) | Public |

The phone navigation matches the mockup: Home, Battles, Add, Brew, My list. On desktop the header shows Home, Battles, Brew and Quiz, a search box, a “Log a cup” button and the profile picture.

## Contribution, moderation and privacy rules

Anyone can browse, take the quiz and vote in a few Battles without signing in; ranking, uploading recipes and adding cafes need a member account. Moderators keep the content clean and admins run the site, and every moderator or admin action is written to `moderation_log`.

**Roles**

| Can do | Signed out | Member | Moderator | Admin |
| --- | --- | --- | --- | --- |
| Browse places, lists, recipes, profiles | Yes | Yes | Yes | Yes |
| Take the quiz, see results | Yes | Yes | Yes | Yes |
| Vote in Battles | 5 a day | Unlimited | Unlimited | Unlimited |
| Log and rank cups, follow people | No | Yes | Yes | Yes |
| Share and edit own recipes, add places, vote on tags, report | No | Yes | Yes | Yes |
| Approve or reject recipes and places, hide reported content | No | No | Yes | Yes |
| Edit any recipe or place details | No | No | Yes | Yes |
| Run Battles, edit drinks, areas and chains, approve claims | No | No | No | Yes |
| Change roles, see the moderation log | No | No | No | Yes |

New accounts start as members. The first admin is named in the API setting `Auth0:AdminSubjects`; admins promote moderators from `/admin`.

**Limits per account**

| Action | Limit | What happens past it |
| --- | --- | --- |
| Check-ins | 30 a day | Blocked until the next day, with a friendly message |
| Photos | 1 per check-in, 3 per recipe, 40 uploads a day, any picture the device can open | Rejected with a reason |
| New recipes | 5 a day | Blocked until the next day |
| New places | 10 a day | Blocked until the next day |
| Tag votes | 100 a day | Blocked until the next day |
| Battle votes | 1 per matchup per voter; signed out, 5 a day per cookie and 60 an hour per hashed IP | A prompt to sign in to keep voting |
| Reports | 20 a day | Blocked until the next day |

**Places**

- A new place starts as `pending`: the person who added it can log there, and it appears for everyone once 2 other accounts log there or an admin approves it. A place that a moderator or admin adds appears at once.
- Who serves a drink: ratings, logged cups, a yes or no from people, and menus of chains and cafes that moderators keep ([rules](specs/015-who-serves-it/prd.md)).
- Duplicate check: warn when a new place is within 50 m of one with a similar name. The same name nearby or on the same street cannot be added again ([rule](specs/014-make-it-or-find-it/prd.md)).
- Any member can report that a cafe has closed or is listed twice. Only a moderator takes it off the list.
- Tags show on a place when at least 3 people voted yes and at least 70% of votes are yes.

**Content and reports**

- New recipes go to the moderator queue as `pending` and are visible only to their author until approved. Moderators check that the recipe is complete, safe to make and not copied without credit; a rejection carries a short reason the author can fix.
- Edits to a live recipe by its author go live straight away but appear in the moderator queue for a look.
- Existing recipes stay `live` under their original authors.
- A new recipe photo is hidden until a moderator approves it, also on a live recipe. The photo of a cup is only for its owner until profiles are built. Uploads that nothing uses are deleted after a week.
- A recipe is hidden automatically after open reports from 3 people whose accounts are at least 48 hours old, until a moderator reviews it. Notes and photos of cups are only for their owner, so they need no reports yet.
- Community rules: rate the coffee, not the people; no photos of staff or other customers’ faces; credit the recipe you remix; no ads or self-promotion; no hate or harassment.
- Battles name chains and drinks in text only, with no logos or product photos, and carry the line “Fan votes. Not affiliated with any brand.”
- Cafe claims are free and approved by an admin; a claim holder can edit hours and details but cannot reply to check-ins or change scores.

**Privacy**

- Public by default: handle, display name, avatar, ranked list, badges. Each check-in can be set to private, and the whole profile can be made private.
- No exact location is stored for users; check-ins link to places, not GPS points.
- Settings offer “export my data” (JSON) and “delete my account”, which removes the profile, check-ins, comparisons, photos and answers at once, and from the nightly backups within 30 days. Live recipes go too, unless the person leaves them for others without their name. The export is not built yet. The sign-in itself stays in Auth0 until an admin removes it there.
- Anonymous battle and quiz keys are hashed, never stored as raw IPs.
- A plain-language privacy notice covers Malaysia’s Personal Data Protection Act 2010; no third-party ad or tracking scripts, except the Google Analytics that the site already had: Helmi decided on 26 December 2026 to keep it, and the notice must name it.

## SEO and share cards

Search brings people to place and “best X in Y” pages; share cards bring them from Instagram, TikTok, Threads and WhatsApp. Both are built into the first release, not added later.

**SEO**

- Every public page has a unique `<title>` and meta description built from its data, for example “Best iced latte in Bangsar, ranked by 312 coffee lovers | Coffee Codex”.
- Canonical URLs, `hreflang` links between English and `/ms/` pages, and a generated `sitemap.xml` split by type (places, areas, drinks, battles, recipes).
- Thin pages (an area list with under 3 ranked places, a place with no check-ins) carry `noindex` until they fill up.
- Place pages include JSON-LD `CafeOrCoffeeShop` with name, address, geo and opening hours; recipe pages include JSON-LD `Recipe` with ingredients, steps, time and photo. Leave out rating markup until there is enough real data to justify it.
- `/kopi-guide`, the four `/quiz/[code]` pages and each `/battles/[slug]` page are written as evergreen, linkable content.
- The `/r/[id]` recipe links keep working for everyone who already shared one.

**Share cards** (the way they are drawn is chosen in step 4)

| Card | Story size (1080×1920) route | Link preview (1200×630) |
| --- | --- | --- |
| Personal top 5 | `/og/story/top/[handle]` | `opengraph-image` on `/u/[handle]` |
| Monthly recap | `/og/story/recap/[handle]/[yyyy-mm]` | on the recap page |
| Battle result | `/og/story/battle/[matchupId]` | on `/battles/[slug]` |
| Quiz result | `/og/story/quiz/[code]` | on `/quiz/[code]` |
| Place ranking badge | `/og/story/place/[slug]` and a printable A6 PDF for the counter | on `/p/[slug]` |

- Every card carries the Coffee Codex name, the coffeecodex.my address and a short call to action (“Rank yours”).
- The Share button uses the Web Share API with the image file where the phone supports it, and falls back to download plus copy link.
- Shared links carry `?ref=share&c=[card]` so you can count which cards bring new visitors back.
- Cards are cached for 24 hours and rebuilt when the underlying list changes.

## Cold-start seeding plan

The first visitor should never see an empty screen: places, drinks, battles and the quiz are all filled before launch, and real rankings come from you and a founding group under real names.

**Data to load**

1. **Today’s recipes and accounts:** these stay where they are. Each person's profile is created the first time they sign in.
2. **Places:** a one-off script queries the OpenStreetMap Overpass API for Klang Valley nodes and ways tagged `amenity=cafe`, plus `amenity=restaurant` with `cuisine=coffee_shop` and kopitiam-style names, and loads them as active places with `osm_id`. The site shows “Place data © OpenStreetMap contributors” with a link to the [OSM copyright page](https://www.openstreetmap.org/copyright/en.html) in the footer and on `/about`. Because OSM data is ODbL share-alike, the places table (names, kinds, locations; no user data) is offered as an open download under ODbL.
3. **Chain outlets:** added from a CSV that you fill in by hand for the chains people vote on most. No scraping of chain store locators.
4. **Areas:** about 40 Klang Valley areas (Bangsar, PJ SS2, Subang, Shah Alam, Cheras, Puchong, Cyberjaya and so on) with their state.
5. **Drinks:** 48 canonical drinks with aliases, and add-ons such as iced or oat milk instead of a drink for each ([rules](specs/016-one-drink-list/prd.md)), covering kopitiam drinks (kopi, kopi O, kopi C, kosong, peng, cham, teh tarik, Ipoh white coffee), espresso drinks, chain signatures and matcha.
6. **Battles:** four weeks of matchups written in advance, mixing chain head-to-heads, kopitiam versus specialty, and drink styles.

**People you bring**

- You and 20 to 30 cafe-hopping friends sign up first and log your back catalogue: most people can rank 15 to 30 past cups from memory in an evening.
- The first 500 accounts get the Founding Member badge.
- One cafe crawl a month in a different area; post the results as a battle or a top list.
- Ask 5 to 10 university coffee clubs and home-brew groups to run a “rank your campus” week.

**What not to do**

- No fake accounts or made-up rankings. Seed with real accounts only, so the scores can be trusted from day one.
- No copying Google Maps reviews, ratings or photos.

## Data in Azure Storage

Built on 26 December 2026 at Helmi's request, to replace Postgres. The live site still runs on Postgres until Helmi approves the switch.

**In one paragraph:** what one person writes is kept together in one partition, so it can be saved all at once without database locks. Everything that many people read (cafe ratings, usual prices, counts) is worked out beforehand by a small background worker. The cafe and recipe catalogue is small enough to search in the API's memory. The app, the API addresses and the ranking rules did not change.

### Tables and keys

Each row holds its value as JSON, split over several columns because one holds at most 64 KB.

| Table | Partition key | Row key | Holds |
| --- | --- | --- | --- |
| `Members` | profile id | `profile` | The profile |
| | | `state` | The order of the person's list and today's counts of places, recipes and reports. Every save changes this row, so two saves at once never both succeed. Scores follow from the order |
| | | `cup_{id}` | One cup, with the answers to "which was better?" |
| | | `photo_{id}` | An uploaded photo and what uses it |
| `Lookups` | `sub` | hash of the sign-in id | The profile id. Adding a row that exists fails, which keeps sign-ins unique |
| | `handle` | the handle | The profile id and name |
| `Catalogue` | `place` | place id | A cafe with the ratings of its drinks and usual prices |
| | `recipe` | recipe id | A whole recipe with its steps, ingredients, photos, status and brew count |
| | either | `_guard` | Changes with every new row, so two people cannot add the same cafe at once |
| `ReadModels` | `member` | profile id | What one person's cups add to ratings, prices and counts |
| `Moderation` | `log_{year-month}` | newest first | Everything moderators and admins did |
| | `report` | what it is about, then the reporter | A report that waits for a decision |
| | `deleted` | profile id | A deleted account, so that restoring a backup never brings it back |

### Saving, and the read models

| What people see | Kept up to date | Delay |
| --- | --- | --- |
| Own list, scores, limits, own recipes | In the same save | None |
| Moderators' queue, a recipe going live | In the same save | None for the moderator; up to 30 seconds in the public list |
| Ratings of drinks, raters, usual prices, "brewed at home N times" | Queue, then the worker | About 5 to 10 seconds, plus up to 30 on another copy of the API |
| Accounts that turn 48 hours old, prices older than a year | The worker, every hour | Up to an hour |

- **No locks:** each row has a version. A save fails if the row changed since it was read, and is tried again from the start.
- **Queue:** the API first queues a message that shows up 5 seconds later, then saves. If the API stops in between, the message still arrives, so no change is lost. Handling one twice gives the same result.
- **Worker:** runs inside the API, so nothing new is hosted. If the API was asleep, it catches up when it wakes.
- **Search:** each copy of the API keeps the catalogue in memory and fetches only changed rows, at most every 30 seconds. Typo matching follows the same rules as `pg_trgm` in Postgres. This suits up to roughly 50,000 cafes (an estimate).
- **Every night:** all tables are copied to the private `backups` container, kept for 30 days, and photos that nothing used for a week are deleted. Read models are not in the backup, because `rebuild-read-models` makes them again.
- **Access:** the API signs in to storage with its own Azure identity, so there is no storage key to keep.

### Differences from the plan

- One private photo container instead of a private and a public one. Nothing is public by accident, and taking a recipe down hides its photos at once. Popular photos pass through the API, which browsers then keep.
- One read model row per person instead of one per cafe and person. It is replaced as a whole, so it cannot drift.
- The 10 GB limit on all photos together is gone. It protected the database. The limit of 40 photos a day per person stays.
- The author of a recipe can also see photos that a moderator added to it before they are approved.

### Moving what exists

| What | How |
| --- | --- |
| 8 recipes with 10 ingredients, 24 steps, 12 tags and 17 photos | `copy-recipes`, which reads them from the live API. Ids stay the same, so `/r/` links keep working. It compares every recipe with the original |
| 2,364 cafes | `import-places`. The live site has no cafes yet |
| Accounts | None. The live database has no profiles yet; Auth0 keeps the sign-ins, and a profile appears on the next visit |

Going live, each with Helmi's approval: give the API an Azure identity with access to storage, set the storage account name, run `copy-recipes` again for the latest view counts, deploy, and only after a while turn off Postgres. Anything saved after the switch is not in Postgres.

### Risks

- Cafe ratings can be a few seconds old. People always see their own changes at once.
- New kinds of questions ("which drink is most popular in Bangsar?") need a new read model instead of one query.
- Links between rows, such as from a cup to its cafe, are checked by our own code and tests, not by the database.

## Steps

The live site keeps running unchanged until the owner approves a deployment.

| Step | Work | Done when |
| --- | --- | --- |
| **1. Foundation** (done) | Profiles created on first sign-in, three roles, settings page, admin page for roles, moderation log, tests run by GitHub in both repositories | An existing account signs in without registering again; members cannot change roles or see others' pending recipes; only admins reach the admin pages |
| **2. Cafes and drinks** (done) | Tables and lists for areas, chains, drinks and tags; the OpenStreetMap import; typo-tolerant search in the API; the search page; the new look and Bahasa Melayu | Importing twice adds no duplicates; "seng huat" finds "Kedai Kopi Seng Huat" in under 300 ms; attribution shows in the footer |
| **3. Log a cup and My list** (built, in review) | Ranking rules, the `/log` flow with at most 3 comparisons, adding a missing place, daily limits, the `/add` page and the ranked list | A cup can be logged end to end and appears with a score and rank; the 31st check-in in a day is refused |
| **4. Profiles, recipes and share cards** (recipe sharing, review and "I brewed this" and photo uploads built, in review) | Public profiles, following, badges, recipe sharing with moderator review, "I brewed this", photo uploads, share cards, data export and account deletion | Private check-ins never appear to others; a new recipe is visible only to its author until approved; deleting an account removes its data |
| **5. Menu Battles** | Admin battle editor, voting, results and archive pages | The 6th signed-out vote in a day asks the person to sign in; counts stay correct when many people vote at once |
| **6. Kopi Code quiz and order guide** | 8 questions, 4 results, result pages and the kopitiam order guide in both languages | Every set of answers leads to one of the 4 results |
| **7. Crowd scores and place pages** | Crowd scores, place, area and drink pages, tag voting, search engine data, cafe claims | Scores stay hidden below 3 raters; a daily rebuild gives the same numbers as the live updates |
| **8. Moderation and launch** | Reports, moderator queues, admin lists, about, rules and privacy pages, speed and accessibility checks, founding content | Every moderator action is logged; a first-time visitor sees a live battle, filled lists and a working quiz |

**After launch, not part of this build:** a map view, Penang and Johor Bahru, Singapore and Jakarta, and halal certification links from the official listing.

## Sources

Pages opened for this spec on 25 Dec 2026. Free-tier limits change, so check them again before you build.

- [OpenStreetMap copyright and licence](https://www.openstreetmap.org/copyright/en.html)
- [Auth0 pricing](https://auth0.com/pricing.md)
