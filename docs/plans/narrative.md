# The inside of the Narrative module

Status: built, 2026-12-26, and not yet called by the game. The names of types and calls were agreed with the owner of the campaign's core.

**Goal.** Written events reach an office at the right time, wait for an answer until a deadline, and ask other modules to do what the answer says. All of it is pure functions, tested alone. Nothing in the game calls it yet: wiring it into the campaign is a later change by another author.

This is the thinnest form: no chances, no chains of events, no pictures and no automatic pause.

## The calls

| Call | When | What comes back |
| --- | --- | --- |
| `Step` | Once after each day has closed, with the day and plain facts such as "oil at the lighthouse: 12" | Which events opened or lapsed, and whose default is due now |
| `Close` | For one event at a time: in the minute it is answered, and right after `Step` for each default that is due | The closed event and the requests for other modules, or the code with which the choice was refused |
| `Problems` | When a scenario or a save is loaded | A code for all that makes no sense, with the event it belongs to |
| `FactsNeeded` | When a scenario is loaded | The names of all facts that `Step` will ask for |

- Every opening, closing, lapse and request has one line that says why.
- The module writes nothing but its own record of events. An effect is a request for a command of the module that owns the value.
- It draws no random number and sees nothing of the campaign.
- **Two calls and not one a day,** which was the first plan. With one, an answer waited for the end of the day, and two choices that compete for the same thing could both be recorded as carried out.

## Rules

Whole numbers only. Day 1 closes at minute 1,440, like in the Economy. What happens in the minutes after a day has closed, and before the next one does, is recorded with the day that closed last.

| Rule | What happens |
| --- | --- |
| An event | Has an office that is asked, a first and a last day, requirements, a number of days to answer, two or more choices, and a default |
| Requirement | A fact is at least, at most or exactly a number. Yes is 1 and no is 0. All of an event's requirements must hold when the same day closes. Requirements that can never hold together are refused with `CONTRADICTION` |
| Opens | After the first day from its first to its last on which the requirements hold. Once, ever |
| Lapses | After its last day, if it has not opened. It never opens later |
| Deadline | The day after which it opened plus its days to answer. An answer counts until that day closes |
| Default | Due when that day closes. It must be closed before the next day or anything else. **Silence never accepts:** a choice marked as accepting what somebody offers cannot be a default |
| Refused by another module | The caller first tries the commands of a choice and passes on the first code. An answer is then refused and the event stays open. A default closes the event with that code and asks for nothing |
| Code of a refused answer | The first that applies: no such event, no such choice, what became of the event, and then the code of another module |
| Effects | A choice may have none, and so may all choices of an event that only brings news. All effects of a choice are requested together, in the order written. The caller carries out all or none |
| Order | Openings, lapses and defaults of one day go by the first day of the event, then by its identifier. Defaults come after openings, so an event that opens does not see what a default of that day changes |
| Once | A day can only follow the day before it, and an event has at most one record. So nothing happens twice, not even after a save is loaded |

## Worked examples, which become the first tests

A lighthouse keeper asks for oil. The event may open after days 10 to 14, if the lighthouse has at most 20 barrels. There are 3 days to answer. "Send" asks Economy for 30 barrels. "Refuse" does nothing and is the default. **Every name and number is invented.**

| Example | Input | Result |
| --- | --- | --- |
| N1 Opens when it becomes true | 25 barrels when day 10 closes, 21 after day 11, 20 after day 12 | Opens after day 12, to be answered before day 15 closes |
| N2 Never outside its window | 5 barrels after day 9, 21 after days 10 to 14, 5 after day 15 | Does not open. It lapses after day 14 |
| N3 Answered | N1, and "send" at once, or as late as in the last minute of day 15 | Closes with "send" and asks Economy for 30 barrels |
| N4 Silence | N1, and no answer | The default is due when day 15 closes: "refuse". Nothing is asked for |
| N5 Too late | N4, and then "send" | Refused with `AFTER_DEADLINE`. Nothing changes |
| N6 Once | N3, and 5 barrels on every day after | Never opens again |
| N7 Refused by another module | N1, and "send" while the depot is empty | Refused with the depot's code. The event stays open and the default comes after day 15 |

## Tests besides

- Events that open, lapse or fall due on one day come in the stated order, however the input is ordered.
- The same input under another language of the computer gives the same result and the same text.
- Every definition and kept state that makes no sense is refused with a code that names the event, and several at once.
- Random events over many days: each opens at most once, only in its window, and closes exactly once and by its deadline. Every state on the way is accepted when it is loaded.

## For the wiring

- **`Problems` is asked once, when a scenario or a save is loaded. `Step` and `Close` trust that.** With faulty events or a faulty state, what they do is not defined. Checking everything again in each call took most of their time.
- **Compare `FactsNeeded` with the facts the campaign can supply, when a scenario is loaded.** `Problems` does not know them, so a fact that nobody supplies has no code. `Step` throws on the first day it needs one.
- `Step` and `Close` still throw for a day out of turn, a missing fact, or a default that is not due. These are mistakes of the caller, not of a player.
- A name follows the rule for all names of the game, `PlainText.IsName`: one line, not padded, and it survives being saved. One that breaks it is `UNREADABLE_NAME`, a blank one is `NARRATIVE_INCOMPLETE`, and one that has to match another and does not has the code for that. Texts and the values of effects are not names and are not checked: whoever turns an effect into a command checks its values.
- `Step`, an answer and a default out of its order also throw while a default is still due. So `Step` and its defaults belong into one change of the campaign.
- Facts are what is true, not what an office was told. An event tells something by opening, so a scenario must not use a secret fact.
- If the events change between versions, an old save may not fit them any more. `Problems` then says `UNKNOWN_EVENT` or `STATE_BROKEN`. A new event whose last day is already over does that too, and so can a changed window, deadline or choice of an event that is long over.
- `Close` does not know who answers. The caller checks that the answer comes from the office of the event.

## Left out

Landmarks and losses by decree, chances, events that start other events, prominent bulletins, automatic pauses, who may answer for an office, how an inbox shows an event, and everything outside the module.
