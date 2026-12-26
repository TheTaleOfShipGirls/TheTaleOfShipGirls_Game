# The inside of the Narrative module

Status: planned, 2026-12-26. The names of types and calls are **provisional** until the owner of the campaign's core has agreed to them.

**Goal.** Written events reach an office at the right time, wait for an answer until a deadline, and ask other modules to do what the answer says. All of it is one pure function, tested alone. Nothing in the game calls it yet: wiring it into the campaign is a later change by another author.

This is the thinnest form: no chances, no chains of events, no pictures and no automatic pause.

## What goes in and what comes out

- **In:** the events as data, what the module kept from the day before, the day, plain facts such as "oil at the lighthouse: 12", the answers given since the last day, and the choices that other modules would refuse now.
- **Out:** what to keep for the next day, which events opened, closed or lapsed, the requests for other modules, and the answers that were refused. Each opening, closing, lapse and request has one line that says why.
- The module writes nothing but its own record of events. An effect is a request for a command of the module that owns the value.
- It draws no random number and sees nothing of the campaign.

## Rules

Whole numbers only. A day is a minute divided by 1,440, rounded down. The clock and the reasons show it one higher.

| Rule | What happens |
| --- | --- |
| An event | Has an office that is asked, a first and a last day, requirements, a number of days to answer, two or more choices, and a default |
| Requirement | A fact is at least, at most or exactly a number. Yes is 1 and no is 0. All of an event's requirements must hold |
| Opens | On the first day from its first to its last day on which the requirements hold. Once, ever. A fact that such an event needs has to be told every day of its window, or the day is refused with `MISSING_FACT` |
| Lapses | At the end of its last day, if it has not opened. It never opens later |
| Deadline | The day it opened plus its days to answer. An answer on that day still counts |
| Default | Taken on the deadline if there is no answer. **Silence never accepts:** a choice marked as accepting what somebody offers cannot be a default |
| Blocked choice | One whose commands would be refused. It cannot be picked: the answer is refused with that code and the event stays open. If the default is blocked on the deadline, the event closes with the code and asks for nothing |
| Effects | All effects of a choice are requested together, in the order written. Whoever carries them out does all or none |
| Order of a day | Answers in the order given, then defaults that are due, then openings and lapses. Events go by their first day, then by identifier |
| Once a day | A day can only follow the day before it. So nothing happens twice, not even after a save is loaded |

## Worked examples, which become the first tests

A lighthouse keeper asks for oil. The event may open from day 10 to day 14, if the lighthouse has at most 20 barrels. There are 3 days to answer. "Send" asks Economy for 30 barrels. "Refuse" does nothing and is the default. **Every name and number is invented.** Days are as the clock shows them.

| Example | Input | Result |
| --- | --- | --- |
| N1 Opens when it becomes true | 25 barrels on day 10, 21 on day 11, 20 on day 12 | Opens on day 12, to be answered by day 15 |
| N2 Never outside its window | 5 barrels on day 9, 21 on days 10 to 14, 5 on day 15 | Does not open. It lapses on day 14 |
| N3 Answered | N1, and "send" on day 15 | Closes with "send" and asks Economy for 30 barrels |
| N4 Silence | N1, and no answer | Closes on day 15 with "refuse". Nothing is asked for |
| N5 Too late | N4, and "send" on day 16 | The answer is refused with `AFTER_DEADLINE`. Nothing changes |
| N6 Once | N3, and 5 barrels on every day after | Never opens again |
| N7 Blocked | N1, and "send" on day 13 while the depot is empty | The answer is refused with the depot's code. The event stays open and the default comes on day 15 |

## Tests besides

- Two events that open or close on one day come in the stated order, however the input is ordered.
- The same input under another language of the computer gives the same result and the same text.
- Every definition, kept state or day that makes no sense is refused with a code that names the event, and several at once.
- Random events over many days: each opens at most once, only in its window, closes exactly once and by its deadline, and is requested exactly when it closes.
- Playing a day, saving what it returned and playing on gives the same as playing without a break.

## Left out

Landmarks and losses by decree, chances, events that start other events, prominent bulletins, automatic pauses, who may answer for an office, how an inbox shows an event, and everything outside the module.
