# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.2.24] - 2026-12-27

### Changed

- The booking form and the reservation form in Beheer now say when a name or organisation is longer than 200 characters,
  a phone number longer than 50 or the remarks longer than 2,000, and send nothing until the text is shortened. Pasted text
  is never cut off.

## [1.2.23] - 2026-12-25

### Fixed

- The "Regelstatus per categorie" overview on Toegangsbeleid now also lists the categories that are approved
  automatically, so every category is in it.

## [1.2.22] - 2026-12-24

### Changed

- An opened access request or reservation has the whole page, at every width, with the decision beside the facts, a link
  back to the list and arrows to the previous and next item ("1 van 4 openstaand"). The page is the only thing that
  scrolls.
- The lists are tables with a "Let op" column, and cards on phones. The status of a row is shown in the *Alle* tab only.
- Back returns from an opened item to the list at the position it was left, also after using the arrows. A reservation row
  is a link, so it can be opened in a new tab.
- The other open requests of the same person, with their overlaps, are listed beside the form instead of inside it, also
  while a decision for them is taken back. They stay listed beside a request that is decided, without being decided with
  it.
- A requested reservation can be approved or rejected right away. Cancelling it is a separate link, and *Gegevens
  wijzigen* moved to the top.
- *Reservering toevoegen* has its own address, `/beheer/reserveringen/nieuw`.
- Shorter introduction on the reservations page, and no "Beheer" label above the two titles.

### Fixed

- The status tabs of the reservations page no longer reach past the page on a narrow desktop screen: they wrap.
- The placeholder of the search in the access request list is no longer cut off.
- *Goedkeuren* and *Afwijzen* can no longer be switched while the decision is being saved, so the page does not show
  another decision than the one that was sent.
- Adding or editing a reservation that takes long no longer pulls you away from what you opened in the meantime.

## [1.2.21] - 2026-12-24

### Changed

- Toegangsbeleid has its own address, `/beheer/toegangsbeleid`. There is no redirect from the old one, so a bookmark of it
  opens the access request list.
- The filters of the access request list, and a decision that is not saved yet, now reset when Toegangsbeleid is opened, as
  they already did when going to Reserveringen. Unsaved changes to the policy are still kept.

### Fixed

- Signing in from Toegangsbeleid returns to that page instead of the access request list. This needs auth API 1.1.5 or
  later.
- Leaving the access request list while a decision, a series or a retry of the lock access was still being saved, and
  coming back, could show the requests as they were before and let them be decided again. The list now loads when the
  save is over.

## [1.2.20] - 2026-12-23

### Changed

- Removed the to-dos above the rental prices, the dayparts and the moment the rent is due: all three are confirmed. The site
  itself is unchanged.

## [1.2.19] - 2026-12-23

### Changed

- The maximum group size is 65 people instead of 45, in the texts, the booking form and the form managers use to edit a
  reservation. All of them now take the number from one place. Groups over 45 need booking API 1.3.12 or later.

## [1.2.18] - 2026-12-23

### Added

- The FAQ on Tarieven & info answers "Hoe krijgen we de sleutel?": the renter gets a digital key by email once the payment
  and the signed agreement are in, and one link opens both front doors for a rental of both buildings.

### Changed

- The FAQ answer about the manager says that the manager is there before and after the rental and can be reached by phone or
  email during it. It no longer mentions handing over a key, nor says that the renter is the one who can be reached.

### Removed

- The FAQ question about bringing a cook or caterer.

## [1.2.17] - 2026-12-22

### Added

- Toegangsbeleid is stored and enforced by the access API (1.1.6 or later). The page reads the rules, saves one category at a
  time, marks categories with unsaved changes, shows who changed a rule last, explains refused groups and a save that a
  colleague got in ahead of, and keeps changes while you look at the requests. Opening the page again reads the rules again.
  A change is only saved by the account that made it, and a category cannot be edited while its stored rule is loaded.
- The request form confirms a request that is approved automatically, says when the locks are not ready yet or a manager
  rejected it right away, and shows on the category that no requests are taken in it.
- The management page says that a request was approved automatically by the access policy.

### Changed

- The "Proefversie" notice and the drafts in the browser tab are gone. The group list holds the groups of the rules instead of
  example addresses, only security groups count, and a category takes at most ten of them.
- "Zo werkt het" says that some requests are approved right away.

## [1.2.16] - 2026-12-21

### Fixed

- The comment form for a status change no longer closes by itself. The reservation page asked the API for the open reservation
  every 10 seconds while it had a digital key, and the refreshed copy closed the form. The key is now read once when a
  reservation is opened (and again only after it changed), and the end of the rental is worked out in the page, without any
  request. The form also closes only for another reservation or another revision, never for a copy of the same one.
- A key that was caught while it was being made, revoked or mailed is read once more after the API's 30 second claim ran
  out (a few times at most, and only for such a key), so work that was given up turns into the failed or unconfirmed state
  with its buttons, without closing the status form. Stable reservations are still never polled.
- When the rental ends while a reservation is open, the list also shows its key as expired, so choosing "Afgerond" no longer
  says the key is mailed automatically and offers the usual choice to mail the renter.
- After a completion is undone, the key section says the link was already mailed to the renter (or that it is not confirmed
  whether it was), offers no mail button, and explains that completing again mails the same link again. It no longer says
  "Nog niet gemaild." for a link that has been mailed.

### Changed

- The digital key section of a reservation is redesigned: a status pill, doors as chips, the period, the link in a single line
  with a **Kopieer link** button (the label turns into "Gekopieerd", and a failed copy is explained under the link) and a
  **Bekijk** link that opens the key in a new tab, and one row that says whether and where the link was mailed. A failed key
  has its own block with **Opnieuw proberen**.
- A reservation that is approved shows its key, which the API now makes on approval, with a note that the link is mailed when
  the reservation is completed. Choosing "Goedgekeurd" explains this in the status form. Editing the access of an approved
  reservation says that a new key is made and mailed on completion.

## [1.2.15] - 2026-12-21

### Changed

- After sending the booking form, the page scrolls to the result and moves focus to it, so the message that the request was
  sent, or why it was not, is no longer out of sight above the submit button. The page does not animate the scroll for
  visitors who prefer reduced motion.
- On a wide screen, opening another reservation or access request no longer scrolls the management page back to the top, and
  the opened item stays in view beside the list while the list scrolls. Each item it opens starts at its own top, with the
  name and date in view. On phones and tablets the page still starts at the top of each item.

## [1.2.14] - 2026-12-20

### Added

- The reservation page says "Digitale sleutels staan uit" when digital keys are switched off, with a hint to arrange access in
  Bold, and offers no key or mail buttons then. A key whose revocation is still outstanding tells the manager to revoke the
  share in Bold instead.

## [1.2.13] - 2026-12-20

### Changed

- The booking form shows only the four group names in compact cards. Rental rates and the price breakdown stay the same.

## [1.2.12] - 2026-12-20

### Changed

- The booking form and the reservation form refuse dagdelen with a gap, such as ochtend and avond without middag, with a
  message in Dutch. A rental is one unbroken stretch of time.
- A digital key that could not be made is shown as "Aanmaken mislukt" with the hint to try again or to arrange access in
  Bold. The key status "Controle nodig in Bold" is gone. A ready key whose link was not mailed yet offers "Link mailen".

## [1.2.11] - 2026-12-20

### Changed

- Compare Standaard and Bedrijven day rates in a table on phones and tablets. On desktop, switch between the two rates on building photo cards. Prices respond immediately while the page loads and screen readers announce the selected rates together. Reservation categories and prices stay the same.

## [1.2.10] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.2.9] - 2026-12-19

### Fixed

- Show the reservation form in the Reserveringen side panel in one column when the panel is narrow, so labels and inputs line up. The form uses two columns again when the panel is wide enough.

## [1.2.8] - 2026-12-19

### Added

- Reservation details can show one digital key, its doors and access hours, and renter email status when the
  booking API has WebKeys enabled.

## [1.2.7] - 2026-12-19

### Changed

- Rent the large building for € 100 per day, the small building for € 75 and both buildings for € 150. Schools and companies pay the commercial rate of 50% more (€ 150, € 112,50 and € 225); families and other groups pay the normal rate. The price is per day: the dagdelen no longer change it, but still decide what is free. Renting the outdoor area on its own is no longer offered.
- Redesign the Reserveren page: photo cards for the three buildings, group types as tiles that show whether they are commercial (the building cards show the rate of the chosen group, labelled normal or commercial), and a live price summary with the tariff, the day rate and the commercial surcharge. Choosing the group type now comes before the date. The building and group choices are marked as required for screen readers and keep a visible selection in Windows high contrast.
- Show the per-day prices on Tarieven & info, with what a school or company pays for each building, and on the home page ("Vanaf € 75 per dag").
- Management still shows and edits reservations for the outdoor area, and now offers both buildings again.
- The booking API is unchanged.

## [1.2.6] - 2026-12-19

### Changed

- Show category names in the Toegangsbeleid picker and sidebar. The selected policy summary appears above Regels and Proefaanvraag, and a separate overview lists incomplete rules, blocked categories and categories that need a manager's decision.

## [1.2.5] - 2026-12-18

### Added

- Add Toegangsbeleid to the management menu. Managers can edit policies for the six request categories and test them with example requests. Drafts are stored in the signed-in manager's browser tab.

### Changed

- Use the collapsible management menu below 60rem (960px at the default font size), giving the expanded menu enough room for Toegangsbeleid.

## [1.2.4] - 2026-12-14

### Added

- Require a category when requesting access. Draaidag uses a Saturday-only calendar, Kamp offers separate dates, and the other categories use one date. Management shows and searches the category.
- Requires access API 1.1.3 for category storage and validation.
- A one-day request can end at midnight. Management displays unfamiliar categories and searches only recorded category values.

## [1.2.3] - 2026-12-13

### Fixed

- On phones, the dagdeel cards on `/reserveren` keep their text inside the card. "Niet beschikbaar" on a taken dagdeel
  wraps onto two lines and the times break after the dash, instead of running over the next card. On screens up to
  375px wide the three cards stack as rows, because three columns are too tight for the label there.

## [1.2.2] - 2026-12-13

Works with access API 1.0.14 and later, like 1.1.1.

### Changed

- `/toegang-aanvragen` no longer lists every rented time. A warning box shows only when the chosen period overlaps a
  rented time, names just the times it overlaps, and turns into an error when the request is not sent because of it. A
  period that does not overlap a rental shows nothing about rentals.
  Screen readers announce the title and how many rented times overlap; the times themselves are in the same box, outside the
  announcement. The "could not be loaded" hint is hidden while the period is refused, because that request is not sent.

## [1.2.1] - 2026-12-13

Works with auth API 1.1.2 and later; with an older one, a signed-out visitor still lands on the default page after signing in.

### Fixed

- Signing in leads back to the reservation that was open: a signed-out visitor who opens `/beheer/reserveringen/{id}` comes
  back to that reservation, and so does the "log opnieuw in" link of the reservations page when the session ended while
  one was open (not while one is being added: that leads to the list). Until now a signed-out visitor landed on
  `Auth:PostSignInPath` (the home page by default), because the link was left out of the sign-in address, and "log opnieuw in" led
  to the list. The auth API accepts a reservation address (a lowercase UUID) as a return page.

## [1.2.0] - 2026-12-13

Works with access API 1.1.0 and booking API 1.2.0 and later; with older ones no warnings are shown.

### Added

- `/beheer/toegangsaanvragen` says when the rented periods of a request could not be checked, next to the existing warning
  on an overlapping request.
- A rented period on a request links to its reservation(s) for someone with `bookings.manage`. Every reservation has its own
  address, `/beheer/reserveringen/{id}`: opening one changes the address, a link opens it (in the tab it belongs to), and
  the host answers it with the list page like it does for requests. Signing in does not lead back to a reservation yet.
- `/beheer/reserveringen` marks a reservation in the list, and explains in its panel, when pending or approved access
  overlaps it. The panel links to the access request only for someone with `access-requests.manage`. When the check could
  not be done it says so, instead of showing no conflicts.

## [1.1.1] - 2026-12-12

Works with access API 1.0.14 and later. With an older access API the blocked periods cannot be loaded, which the form says
quietly, and nothing else changes.

### Added

- `/toegang-aanvragen` shows when the clubhouse is rented. The times in which no access can be requested (the rented
  hours plus an hour on each side) are listed under the period fields under "Het clubhuis is dan verhuurd", in Dutch time
  and as times only. They are loaded for the coming three months when the form shows, and again when the chosen period
  ends later.
- A period that overlaps one of them gets an inline error and an entry in the summary at the top, and is not sent. When
  the access API refuses a period anyway (`409` `period-reserved`), the form shows the same error and loads the times
  again. Where the times cannot be loaded the form still works and says so quietly, because the access API has the last
  word.
  A refusal by the access API counts only for the period it was given for, so a period that was released can be sent
  again after the member has looked at another one, and times that could not be brought up to date are not held against
  the member.

## [1.1.0] - 2026-12-12

Needs booking API 1.1.0 and auth API 1.1.0 (the permission `bookings.manage` and the return page `/beheer/reserveringen`).

### Added

- `/beheer/reserveringen`, where the rental team manages reservations: a list with a tab and a count per status, the
  details and history of a reservation, moving it to another status with a comment and an optional e-mail to the
  renter, *Ongedaan maken*, changing all details, and adding a reservation by hand. It says what the API answers: a
  daypart another reservation holds, a reservation somebody else changed, a session that ended, and an API that did
  not answer. An edit is a change to the version it was opened on, so a save after somebody else's change is refused
  (`412`) instead of overwriting it. Adding a reservation sends one `submissionId` per filled-in form, also on a retry, so
  a save whose answer was lost cannot add a second reservation. The list keeps its order (date, first daypart) after a
  save.
- The admin menu links *Reserveringen* for people with the permission `bookings.manage` and *Toegangsaanvragen* for the
  permission `access-requests.manage`.
- `accessTokenInterceptor` adds the bearer token to a request to the booking API when the request opts in
  (`MANAGEMENT_REQUEST`). The booking form's calls do not, and no other host gets a token.

### Changed

- `/beheer` sends a visitor to the first management page they may use instead of always to the access requests. The
  brand link of the admin menu points to `/beheer`.
- The "Naar beheer" links appear for anyone with either management permission.
- `/beheer/reserveringen` is a landing page after signing in (`RETURN_PATHS`).

## [1.0.14] - 2026-12-12

Works with access API 1.0.10 and later. The API is unchanged.

### Changed

- The warning in the form "Toegang aanvragen" about access at night now counts the small hours until 08.00 instead of
  06.00. A period that starts before 08.00 gets the warning, which says "tot 08.00 uur".

## [1.0.13] - 2026-12-12

Works with access API 1.0.10 and later; the mail with a link to one request needs access API 1.0.12, and signing in
leads back to the request with auth API 1.0.6 (an older auth API lands the visitor on the default page).

### Added

- Every access request has its own address, `/beheer/toegangsaanvragen/{id}`, so a manager can send a request to another
  manager and a notification can open the right one. The details have a "Link kopiëren" button. Older
  `/beheer/toegangsaanvragen?aanvraag={id}` links are sent on to the new address.
- Opening a link shows the status tab the request is in. An address that names a request that does not exist says
  "Aanvraag niet gevonden" and offers the list.
- Signing in leads back to the request that was open (and to the list, which it did not do before), also when the session
  ended while the decision form was open.
- The host answers a request address with the list page (`public/_redirects`), and `check:hosting` checks the rule.

## [1.0.12] - 2026-12-12

Works with booking API 1.0.5 and later: deploy the API first, because it requires the `submissionId` this version sends.

### Added

- `/reserveren` shows which dagdelen are taken on the chosen date. A taken dagdeel reads "Niet beschikbaar" and cannot be
  ticked; one that was ticked is unticked, with a short notice. The form works as before when availability cannot be read.
- Every filled-in form sends a `submissionId`. A retry of the same request keeps it, so nothing is booked twice.

### Fixed

- A dagdeel the API refused (`409`) stays unavailable when asking for the availability again fails, until another date
  is chosen or a lookup says otherwise.

### Changed

- A booking that was stored and mailed is answered with `201`; the page treats `200` and `201` as sent.
- When the API answers that a dagdeel is taken (`409`), the page marks it and asks to choose again; a conflicting
  submission id shows the general message and uses a new id on the next try.
- Booking requests no longer need a session when the booking API is reached through the gateway: they are marked
  anonymous, so no bearer token is asked for.

## [1.0.11] - 2026-12-12

Works with access API 1.0.8 and later. The API is unchanged.

### Added

- The form "Toegang aanvragen" shows a warning as soon as the chosen period has access at night (Dutch time): after 22.00 or
  before 06.00. That is the case when it ends after 22.00 on the first day, starts before 06.00, or covers several days,
  whose evenings count too. The warning says that such requests are denied by default, unless the comment makes clear why
  the access is needed after 22.00 and why that cannot be done before that hour, and names a weekend camp as an example.
  It sits above the comment field, goes away when the period is moved out of the night and does not stop the request from
  being sent.
- Screen readers announce the warning when it appears, and the comment field is linked to it while it shows.

## [1.0.10] - 2026-12-09

Works with access API 1.0.8 and later. The API is unchanged.

### Fixed

- "Ongedaan maken" keeps what the manager changed in the form when the list is read again after a save that failed: the
  unticked series and e-mail boxes and the explanation stay as they were, so trying again no longer decides requests the
  manager left out.
- When "Ongedaan maken" saved part of a series, "Annuleren" brings back the banner that says what was saved, not the one of
  the first decision. Trying again only takes back the requests that are still to do.
- The message about a decision is only shown while its request is open. When the answer comes after the manager moved to
  another request (or the list), the decision is saved and the list shows it, without a banner, "Ongedaan maken" or focus
  moving over the other request. The same goes for asking Bold again.
- "Annuleren" cannot be used while a decision is being sent, so it cannot bring back the old banner next to the result.
- A retry of "Ongedaan maken" leaves out requests that somebody else changed, also when nothing could be saved the first time.
- The note and the warning in the form of "Ongedaan maken" follow the outcome that is chosen: choosing "Goedkeuren" no longer
  says that saving records a rejection.

## [1.0.9] - 2026-12-09

Works with access API 1.0.8 and later. The API is unchanged.

### Added

- The banner after a decision has a close button in its top-right corner (and closes with Escape). Closing it only hides the
  message: the decision stands, and "Besluit herzien" still changes it. Focus moves to the open request, or to the list.
- The banner closes by itself when the open request changes: the "Aanvragen" link, the browser's Back button, another request in
  the list, "Volgende openstaande". Changing the tab, the search or the lock filter keeps it, and so does following a link in the
  banner to a request that still needs attention.
- On a narrow screen the banner puts "Ongedaan maken" under the text, in line with it, instead of floating beside it.

### Changed

- "Ongedaan maken" no longer acts at once. It opens the decision form, under "Besluit terugdraaien", with the opposite of the
  decision just saved: undoing an approval prefills "Afwijzen", undoing a rejection prefills "Goedkeuren". The manager checks it,
  can change the choice, the explanation and the e-mail, and saves like any other decision; "Annuleren" brings the banner back.
  When a revision is taken back, the earlier explanation is filled in too. The e-mail box is ticked when the decision that is
  taken back was mailed. For a series the other requests are listed and taken back together, unless the box is turned off. The
  form saves on the revision the decision left, so it can never overwrite a colleague's later decision.
- A decision that cannot be saved while taking one back (no answer, a colleague changed the request) is reported like any other
  decision, in the form or above the list, instead of in the banner with "Opnieuw proberen".
- The message for a requester whose Bold account changed no longer suggests withdrawing the decision: the page cannot do that
  any more. It says to reject the request first and approve it again afterwards.

### Removed

- Withdrawing a decision from the page. A decided request can no longer go back to open from here: undoing an approval of a new
  request records a rejection (the history shows approved, then rejected) and the requester may be e-mailed, which the form says
  before it is saved. The access API still offers `DELETE .../decision`; the page does not call it.

## [1.0.8] - 2026-12-08

Works with access API 1.0.8 and later; 1.0.9 logs why Bold refuses a share.

### Fixed

- A decision whose answer does not arrive (the call fails, or the answer cannot be read) is no longer reported as "nothing
  changed". The API saves a decision before it brings Bold in line, so it can be saved all the same: this happened with the
  first approvals in production, where the page said "Het opslaan is niet gelukt. Er is niets gewijzigd.", kept the old
  version of the request, and refused the next try as out of date. The list is now read again. When it shows the decision was
  saved, the page says so, with the lock that is not in line and the "Opnieuw proberen" button (or the usual message when
  everything is in line); when it shows another decision, it says a colleague decided first.
- Asking Bold again for the access of a request, when that call gets no answer, reads the list again too, so the next try
  names the version that is there.

### Changed

- The message in the decision form for a decision that could not be saved no longer says nothing was changed, as it cannot
  know: "Het opslaan kon niet worden bevestigd. Controleer de aanvraag in de lijst en probeer het daarna nog eens."

## [1.0.7] - 2026-12-08

Needs access API 1.0.8.

### Added

- The request form tells a member whose e-mail address Bold does not know, before anything is sent: "Je aanvraag is niet
  verstuurd, want Bold kent geen account met het e-mailadres waarmee je bent ingelogd", with the address they are signed in
  with, the advice to use the same address in Bold, and a link to the contact form (which opens in a new tab, so what they
  filled in is kept). The manager's own check when approving stays as a safety net.

### Fixed

- The access in Bold of an approval whose period has ended is shown as "verlopen" with a clock, no longer as "staat klaar"
  with a check: Bold lets the share expire at the end, and the stored result is not updated then. The panel reads the clock
  itself when a request is opened and when its period ends while it is open, not only when the list was read.
- The request form names the account the rejected request was made with (the `email` of its access token), not the one this
  tab was signed in with when it was opened, which can differ after signing in again in another tab. When that cannot be
  told, the message has no address.
- A failed submit moves focus to its message, so it is seen below a long form on a phone.

## [1.0.6] - 2026-12-08

Needs access API 1.0.7.

### Added

- The details of a request show the access in Bold per lock ("staat klaar", "geen toegang", "bijwerken
  mislukt"). When a decision was saved but Bold is not in line yet, the page says so and offers "Opnieuw
  proberen".
- Clear Dutch messages when an approval cannot be saved: the requester has no Bold account with that e-mail
  address (or several), the account changed since an earlier approval, the period starts or ends in the repeated
  hour of the autumn clock change, or Bold cannot be reached. Nothing is saved in those cases.
- The request form refuses a start or end in the hour that occurs twice when the clocks go back.

### Changed

- "Opnieuw proberen" stays available whenever the access in Bold may differ from the decision: a failed lock, a
  lock without a record, an approval that still has locks to set up, or a rejection that still shows access.
  Approvals whose period has ended are left alone.
- A series with a lock that is not in line yet is reported together with the other results, and its decisions
  can still be undone.

## [1.0.5] - 2026-12-08

### Changed

- The site calls the access API at `/access/requests` instead of `/access-requests`, to submit a lock access request
  and to list and decide on requests.

## [1.0.4] - 2026-12-06

### Fixed

- The duration of an access request in the list and in its details reads in hours and minutes
  ("1 uur en 50 minuten") instead of decimal hours ("1,8 uur"), the same wording as the request form.

## [1.0.3] - 2026-12-06

### Changed

- Document the board address for foundation contact submissions.

## [1.0.2] - 2026-12-06

### Fixed

- A stale screen can no longer overwrite a colleague's decision, and an old "Ongedaan maken" can no
  longer take back a later one. Every request carries the `revision` the access API gave it, and saving
  a decision or undoing one names it (`If-Match`). When the request changed since, the API refuses
  (`412`), the list is read again and a message says so. Undo uses the revision the saved decision left.
  Needs access API 1.0.3.
- Undoing a withdrawal no longer reads the request in a second call: the answer of the `DELETE` is the
  request, so a failing second call cannot make "Ongedaan maken" offer to withdraw again.
- An explanation longer than 1,000 characters (counted trimmed) is stopped in the form, with a character
  count and how much has to go, and a comment the API still refuses is shown beside the explanation
  instead of as a temporary outage.
- When "Ongedaan maken" is met by somebody else's change or a removed request, the message says which
  requests were left alone instead of silently clearing, with a link to each one that still exists.
- When the list cannot be read again after somebody else changed something, the page says so, no longer
  claims "De lijst is bijgewerkt", blocks new decisions on the old list and offers "Lijst bijwerken".
- In a partly saved series, a request that has been removed meanwhile is marked "(verwijderd)" and has no
  link, instead of a link to a page with no request selected.
- The footer shows "Naar beheer" only to people with `access-requests.manage`, like the account menu.

## [1.0.1] - 2026-12-06

### Added

- The manager page can e-mail the requester the decision. The checkbox "Stuur … een e-mail met het
  besluit en de toelichting" is on by default, because the request page promises an e-mail, and
  its note says what happens either way. The decision sends `notify` to the access API (access API
  1.0.2 or later does the sending).
- What the message after saving says follows the API's answer (`notified`), not the checkbox:
  - "E-mail verstuurd naar {voornaam}" when every mail went out, with the reminder that "Ongedaan
    maken" does not take a sent e-mail back;
  - "De e-mail kon niet worden verstuurd: laat {voornaam} het besluit zelf weten" when the decision
    is saved but the mail is not;
  - "Niet alle e-mails konden worden verstuurd (2 van 3)" for a series, which is one mail per request;
  - "E-mail was al verstuurd naar {voornaam}" when the box was turned off and the returned
    decision was already mailed;
  - "Er is geen e-mail verstuurd" when the box was turned off and the decision has no recorded mail.
- The history of a request shows "e-mail verstuurd" once the API recorded the mail.

### Changed

- "Ongedaan maken" never e-mails anyone: it sends `notify: false`.
- The comment hint says the requester gets the comment in the e-mail while the box is ticked.

## [1.0.0] - 2026-12-06

### Added

- The access-requests page (`/beheer/toegangsaanvragen`) handles the situations the real API brings:
  - a list that cannot be loaded says so, quotes the API's trace id and offers "Opnieuw proberen";
  - someone without the `access-requests.manage` permission sees "Je mag geen toegangsaanvragen
    beheren" instead of the list, without asking the API;
  - a decision that cannot be saved (API down, session ended, not allowed) keeps the form and says
    why, with a link to sign in again in a new tab;
  - when somebody else changed or removed the request first, the list is refreshed and a message
    above it says so;
  - a series that was only partly saved says which requests were not, with a link to each.
- Your own requests carry an "Eigen aanvraag" label and cannot be decided by you: no form, no series
  option, and "Volgende openstaande" skips them.
- The history shows "Besluit ingetrokken door …" when a decision was taken back.

### Changed

- The access-requests page uses the access API (`GET /access-requests`,
  `PUT` and `DELETE /access-requests/{id}/decision`) instead of example data. Decisions are
  recorded under the name of the signed-in manager, and a series is saved one request after the other.
- "Ongedaan maken" withdraws a first decision, and puts the earlier decision back when it undoes a
  revision.
- The e-mail checkbox in the decision form is disabled and says that e-mail cannot be sent yet, since
  the API sends none. The comment hint says the requester does not see it unless it is passed on.
- "Naar beheer" in the account menu and on the sign-in page is only shown to people with the
  `access-requests.manage` permission.

### Removed

- The example requests and the "Voorbeeldgegevens" notice. The example data now only exists for tests.

## [0.1.4] - 2026-12-06

### Fixed

- The status tabs on the access-requests page leave room below the pills for the scrollbar on
  phones, so it no longer touches them.

## [0.1.3] - 2026-12-06

### Changed

- Read the shared API response envelope `{ "data", "error", "trace" }`: the session
  (`GET /auth/session`) and the access token (`POST /auth/token`) are read from `data`, and field
  errors of the contact form from `error.fields`. A new `api/api-response.ts` holds the helpers
  (`unwrapApiData`, `apiFieldErrors`, `apiTraceId`). A body that is not an envelope is still
  accepted, so the site can be released before the APIs.
- Sign-out, contact, booking and lock access requests no longer expect an empty `204`: the APIs
  answer `200` with an empty envelope, and the site ignores the body.

## [0.1.2] - 2026-12-05

### Added

- Send lock access requests to the access API (`POST /access-requests`) instead of simulating
  them. The page asks the auth API for a short-lived bearer token (`POST /auth/token`, with the
  session cookie), kept in memory and reused until 30 seconds before it expires, and an HTTP
  interceptor adds it to requests to the access API only (never to another host); a `401` fetches
  one fresh token and sends the request once more. The API takes who asks from the token, so the
  body carries no requester.
- Build setting `ACCESS_API_BASE_URL` (Actions variable and `eng/frontend.mjs`): the origin the
  access API is reached at, `https://api.blokhutdewildert.nl` in production and
  `http://localhost:5083` in development. While it is empty, sending fails and the form says so.
- When the session has ended, the form keeps what was typed and says so, with a link that signs in
  again in a new tab so the form is not lost.

### Changed

- The form sends `start` and `end` as UTC instants (`2026-12-28T16:00:00.000Z`) instead of
  Europe/Amsterdam wall-clock times without an offset, as the API stores timestamps. What the
  visitor types, checks and sees in the confirmation is still clubhouse time.

### Removed

- `SimulatedLockAccessRequestService`.

## [0.1.1] - 2026-12-05

### Changed

- Require a sign-in for the lock access request form at `/toegang-aanvragen`. Visitors who are not
  signed in, or whose sign-in cannot be checked, go to `/inloggen` and come back to the form after
  signing in with Google; the sign-in is checked in the browser, so the prerendered page only shows
  a short check message and no form. `/inloggen?return=<page>` takes the visitor back to any page of
  the site after signing in, not only this one (`RETURN_PATHS` lists them, and a test fails when a
  route is missing from it). Needs the auth API's `return` parameter. It also needs the
  auth API on the same site as the website: without it nobody can reach the form. The page only
  hides the form: the API that receives the requests must check the session too.

## [0.1.0] - 2026-12-05

### Added

- Add the lock access request form at `/toegang-aanvragen`: choose locks, a period and a
  reason, with validation and a confirmation screen. Public, `noindex` and unlinked for now;
  submitting is simulated until the API and sign-in exist.
- Add the **Toegangsaanvragen** management page at `/beheer/toegangsaanvragen`: filter the access
  requests by status, search and lock, open one, and approve or reject it with a comment, one
  request or a person's whole series at once (showing the overlaps of every request in it), with
  undo. It shows example data, sends no e-mail and says so; saving
  decisions, sign-in checks and the decision e-mail come with the API. `/beheer` redirects to it.
- Show on `/inloggen` as whom you are signed in (name and email) with **Ander account
  kiezen** and **Uitloggen**, using the auth API's session endpoints. It needs the auth API
  on the same site as the website; otherwise the page keeps offering sign-in.
- Protect the `/beheer` pages with the sign-in: they show a placeholder until the session is
  known, send anyone who is not signed in to `/inloggen`, and offer a retry when the auth API
  cannot be reached. The management header shows who is signed in and has an **Uitloggen**
  button, and `/inloggen` links to **Naar beheer**. This only hides the pages: the APIs behind
  them must enforce access.
- Show who is signed in on the public pages. From 68.75rem the header has an account button
  (initials and first name) whose dropdown shows the name and e-mail address, links to
  **Naar beheer** and has **Uitloggen**. On phones and tablets the same account card sits in the
  open menu above **Reserveer nu**, and the bar is unchanged. The footer link changes from
  **Inloggen** to **Naar beheer** while signed in. Visitors who are not signed in see nothing new.
- Protect booking submissions with a separate Turnstile widget and fresh-token
  retries; preserve form input on failure and keep pricing usable when unavailable.

### Changed

- Fail the build when `AUTH_API_BASE_URL` is a `run.app`, `workers.dev` or `pages.dev` host:
  the session cookie never reaches the site from there, so `/inloggen` could not show who is
  signed in. Use `https://auth.blokhutdewildert.nl`.
- Show the rejected value when an API base URL variable is not a valid HTTPS origin, so a
  failed website build says what to fix (credentials are masked).
- Tell "nobody is signed in" (401) apart from "the auth API failed" on `/inloggen`, which now
  says it could not check instead of offering sign-in as if nothing were wrong.

### Removed

- Remove the deposit (borg) from the rates page, price calculation, total bar and
  payment timeline; the rent is the full amount.

## [0.0.2] - 2026-11-12

### Changed

- Submit contact requests to `/contact` and booking requests to `/bookings`, removing the `/api` prefix from both API paths.

## [0.0.1] - 2026-11-12

### Added

- Established application versioning and a changelog.
