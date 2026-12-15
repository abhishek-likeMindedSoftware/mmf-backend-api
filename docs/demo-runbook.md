# MyMassFuture demo runbook

Written for: whoever presents or rehearses the demo.

## Start

1. `cd mymassfuture-studentportal && npm install` (first time only), then `npm run dev`.
2. Open http://localhost:5173 and use **Sign in with MyMassGov**.

## Pick where Maya starts

The sign-in page lists Maya Santos's starting points. You can also switch any time from the account menu (top right, "Demo scenarios") or the **Demo** button in the header ("Restart Maya's story"). Each switch reloads the page and starts that story clean.

| Story | What it shows |
|---|---|
| New account | Find your record. Maya Santos, born June 2, 2009. Answers: Lawrence High School, Arlington Middle School, class of 2027, house number 12, phone ending 0142. |
| Finish profile | Linked, with a bare profile. |
| Ready to claim | Profile done, five offers, no claim yet. She is under 18, so a parent must consent. |
| Claim in progress | Salem State claim on step 3 of 6. |
| Waiting for parent | Claim filled in; needs her mother's consent. Sign in as Ana Santos to give it, then return to Maya. |
| Claimed | Claim sent and received; checklist, documents and messages active. |
| Locked out | Failed the identity questions; shows the DHE help page. |

The **Demo** button also has switches for a closed claim window, failed delivery, slow network and a failing next request, plus "College acknowledges the claim".

## Reset

The Demo button's "Restart Maya's story" resets all saved data to that starting point. Clearing the browser's site data does the same.
