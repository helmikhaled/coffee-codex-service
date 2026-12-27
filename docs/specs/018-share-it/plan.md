# Share It Plan

## Previews

Chat apps read the HTML of a link and do not run the app, so every link looks the same to them today.

- **Pages.** After the app is built, a script writes a small HTML page for each drink, area and language: 48 drinks, 60 areas
  and "all of Klang Valley", in 2 languages, about 5,900 files. The free plan of the host allows 15,000. Each is the normal
  `index.html` with its own title, description and picture address, so opening it stays as fast as now.
- **Recipes** are written the same way from the public recipe list. A build every night picks up new and removed ones. Until
  then a new recipe has a general preview. If the list cannot be read, the build goes on without it.
- **Pictures.** `GET /share/{en|ms}/drinks/{slug}/{area}.jpg` draws 1200 × 630 pixels from the read model that also fills the
  page, and keeps it for an hour. SkiaSharp (MIT licence) puts the text on 48 pictures of the glasses, which are made once
  from the
  app's own drawings (`tools/draw-share-backgrounds.mjs` in the client). JPEG, because it is a quarter of the size. Under 300 kB, because some chat apps skip larger ones.
- Only known drinks and areas are drawn, so nobody can fill the memory or put their own words on our picture.
- Area pages point search engines to the page of the drink until they have a winner.

Considered and not chosen: a function that answers every shared address (it sleeps when unused, so the first visitor waits),
links on the address of the API (people would not recognise it), and server rendering of the whole app (a paid plan or a new
host).

## Cup pictures

- Drawn in the app on a canvas of 1080 × 1920 pixels, from the same SVG glass, and only loaded when someone taps Share.
- Handed over through the share menu of the phone. Where that cannot take files, the picture is saved and the link copied.
- The clip records the same canvas. Phones differ in what they can record and what other apps accept, so it follows after a
  test on a real iPhone and a real Android phone.

## Results

- 5,938 files and 40 MB with 11 recipes. The free plan allows 15,000 files and 250 MB.
- 500 different pictures, 20 asked for at a time, on a development computer: no errors, half within 30 ms, up to 61 kB
  each, and 165 MB of memory for the whole API. The live service has a much slower processor.
- GitHub stops a nightly build after 60 days without a commit in a public repository.

## Counting

Shared links end in `?ref=share&c=drink`, `recipe` or `cup`. The analytics that the site already has counts them.

## Risks

- Chat apps keep a preview for an unknown time, so an old winner can stay in an old message. The picture shows its month.
- Drawing takes memory, and the service has little. Two pictures at a time at most, and a load test before release.
- Previews can only be tested for real once the site is live.
- Instagram gives no tappable link from a shared picture, so the address is printed on it.
