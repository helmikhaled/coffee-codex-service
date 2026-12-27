# Share It

Status: the first part is built, but not live. Previews can only be tested in real chat apps once it is.

People share what settles a question for their friends, or what says something about them. So a shared link carries the
answer in its preview, and a rated cup becomes a picture worth posting.

## Scope

**First: before the public launch**

- **Previews that answer.** A drink link sent in a chat shows the glass, "Best americano near Bangsar" and the top 3 cafes
  with their scores. A recipe link shows its photo, name, author and time.
- **Share a drink.** The drink page gets a Share button. The link keeps the area, for example
  `/drinks/americano/near/bangsar`. Whoever opens it sees that answer, and one tap shows their own area.
- **Share a cup.** After rating a cup, "Share" makes a tall picture for stories: the glass, the drink, the cafe, the score and
  the quick notes, with coffeecodex.my on it.

**Next: once there are rankings to show**

- The cup as a clip of about 5 seconds, with the drink pouring.
- A post and a printable counter card with a QR code for the cafe that is best for a drink in its area.
- "My top 5", and a recap of the month.
- A recipe card with the steps and the author. A remix names the original.
- Previews for cafes, together with their own pages.

## Rules

- A private cup has no Share button.
- A cup picture is made on the phone of the person who shares it, and is not sent to us. It never holds the written note, the
  price or a name. They see it before it leaves the phone.
- Previews only show what the page shows everyone: scores from at least 3 people, and recipes that are live. The author of a
  recipe is named because the page already names them. Nobody else ever is.
- A link holds an area, never a position. "Near me" becomes the closest area.
- Fewer than 3 raters means no winner. The preview then says "No winner near Bangsar yet. Had a good one?"
- Nobody can pay for a place in a preview or for a counter card. A counter card says the month in which it was true.
- No reward for sharing, because that would buy ratings.

## Acceptance Criteria

- A drink link and a recipe link show a picture and an answer in WhatsApp, Telegram and Instagram messages.
- Opening a shared link is as fast as opening the page today.
- The answer in a new preview is at most an hour old. A chat app may keep a preview that was already sent.
- Deleting a recipe or an account removes it from new previews within a day.
- If the service cannot draw a picture, the preview still shows the glass and the name of the drink.
- Every card can be read on a small phone, in English and Malay.
- We can count how many visits come from each kind of share, without knowing who shared.
