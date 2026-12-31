# ADR-0012 — News takes time

## Status
Proposed, 2026-12-25, with the second half of the third pull request of [step 2](../plans/step-two.md). Extends the part on who learns what in [ADR-0006](0006-people-and-promises.md), and [ADR-0011](0011-abilities-and-delegation.md) by one field of scenario version 3.

## Context
Until now everyone who is told of an event reads it in the same minute, however far away. A leader should decide with what has reached the leader, and see when that was.

## Decision
**One delay for the whole scenario**, `newsDelay`, from 0 to 1440 minutes. Who is told of an event stays as in ADR-0006. Only when changes. With 0 everything is as before, and the convoy sample has 0.

**At once** hears whoever is there:

| Event | Who hears at once |
| --- | --- |
| A departure, or a change of the plan | The office that gave the order and the one that decided it (not the leader, if a ship leaves an enemy's port in the leader's name), everyone aboard, also of the other ships of one move of a fleet, and whoever is in that port, with its office. An officer who was left out of the plan and is elsewhere hears of it later |
| A delay | Everyone aboard |
| An arrival | Whoever is in that port, with its office |
| A promise falls due | Whoever is in the port where the convoy was to arrive, with its office |
| A meeting is judged | Both, because both know the hour |
| She sailed in a convoy, as promised | She, and the leader only in that port or in that convoy |
| A letter, or the answer to it | The writer, and whoever is in the same port. Nobody has to be told that the time for an answer has passed |
| A hull is laid down | Whoever gave or decided the order, and whoever is in that port, with its office |
| Cargo sails | Whoever gave or decided the order, and whoever is in the port it leaves, with its office. The port it goes to hears of it as news, and so does the leader of that port if it is abroad |
| Cargo lands | Whoever is in that port, with its office. If it came from abroad, the leader of the sender hears of it as news too |
| A hull is finished, a project ends | Whoever is in that port, with its office. The leader who begins a project can count its days, so she always reads how far it is |
| A project begins | The leader's office, which orders it. The port that receives the yield hears of it later |
| An officer takes a post | She, and whoever is in that port, with its office |
| An appointment, an order refused or replaced | Everyone concerned, wherever they are. An order still reaches its office without delay |

A station's office hears of its own port at once even while its holder is away, because someone there keeps its papers. Any office hears at once if its holder does. **Everyone else** hears after the delay, at the end of that minute. An order acts before the news of its own minute.

**An office hears, not a person.** Who holds it is asked when the news arrives. Whoever took over the post meanwhile reads them, and whoever left it does not.

**A report has two times**, when it happened and when it was told, and reports are in the order of telling.

**A letter that has not arrived does not exist** for its reader: an answer is refused as for a letter to someone else.

**A forecast is meant to show nothing that is still news.** One case is open, see the consequences. If the person who decides has not heard of a delay, the convoy counts with its planned arrival, and once that has passed, as due any minute. Whoever stands in the port sees that it is not there, and it is left out. Whoever has heard of the delay does not see it again until its arrival has been told too.

A sailing that is still news is not shown either: whatever depends on it is left out until the news come, or until the person sees the ship in the port where she is. What an office of hers has read counts as read. That something is left out can be noticed. To show the forecast as before the sailing, the campaign would have to be taken back.

**Across a border nobody reads the stocks of the other side** (added 2026-12-28). A report of cargo says what was left in a port, and only the leader of that port is shown it. Of a station abroad an office knows the shipments to its own government and no others. So it counts on the whole amount, even where the sender has too little, or too few ships for all whom it serves. That such a sender falls short shows only when a smaller sailing is reported, or none is.

**A reason gives nothing away.** Whoever sees at the deadline that a convoy or a person is not there, but has not heard of the sailing or the delay, reads only that nobody came. Who decided it is in the news.

**What happens does not change.** Meetings, promises, trust and letters are judged by what is so and not by what is known.

## Alternatives
- A delay by distance: needs the way that news takes, and a rule for ships at sea. One number is enough to find out whether late news makes the game better.
- Keep the time of telling beside each entry in a save: it follows from the event and the delay, so one mark for "late" is enough and a save cannot contradict itself.
- Show a forecast as it will be and mark it uncertain: it would give the delay away.

## Consequences
- Saves have format 4 and rules 5, and older ones are refused.
- News on the way are saved, each with who will read them. Loading checks that each arrives at its minute. It does not check that nobody was left out, as for the exact readers of an event (ADR-0006).
- `NewsRules.cs` is a new file above the modules, because it asks several of them where people are.
- Someone at sea can read that a new promise was kept before the letter with that promise has reached her. Both are true, only the order is odd.
- Two ships that arrive in the same minute are docked one after the other, so the first does not see the second arrive and hears of it later.
- A promised place in the next convoy can still tell a little. If none sailed, the leader reads at the deadline that no order was given. If one sailed without her unseen, only that nobody came.
- **A refusal still tells the present state.** Whoever tries to send a ship that is late learns that she is at sea. The check before an order did so too until 2026-12-26. Now a ship whose sailing is still news lies in port for the person who decides, and a post is held by whoever she was told of, so the check can find no fault and the order is refused all the same. A forecast tries the order from the same state. A headless host that checks a command without an order still gets the present state. An officer who took a post unheard still waits for it in the trial. For an officer who decides herself, a sailing that nobody tells her of can stand in the trial where it is now. The screens ask only as the leader, who is told of all of her government. If more than 30,000 records fall into one day, yesterday itself is cut, and then a sailing can count as news although a later move of the ship was heard.
- **Closed on 2026-12-26, with the economy: a forecast gave an unheard sailing away through its fuel.** Whatever depended on the ships of such a sailing was left out, but the fuel they took was not put back. With a leader in the other port and a delay of six hours, a promise turned from kept to missed before any report. Whoever decides now counts from the last closing that has been told, or from the start if days do not close. She takes the fuel that the last sailing left which she or an office of hers has read of, and adds the days since, because she knows what a station makes and uses. In the port she has the stock itself. What that sailing left can already lack the fuel of a ship she has not heard of, if that one sailed before it. That is no leak: the report names the stock. A leader who orders a ship out of another port has that report at once, so her reading then holds the stock of that minute. She does not remember what she saw in a port that she has left.
- **Cargo on a short way can be heard to land before it is heard to have sailed.** The landing tells of both, so a check then counts that sailing in the day's capacity. Since 2026-12-28 it also takes the goods and the fuel from what the sender is thought to have, so the check of an order and the days until a shortage are right. The page of the sender still shows the older stock, because what is left there is only known when the news of the sailing arrive.
- **Whoever is in a port learns there which cargo has left it today,** and where it went, although no report has reached her. She forgets it when she sails on, like everything she saw in a port, and at midnight, even if she stays: then she sees what leaves on the new day, and the report tells her of the day before. For a sailing late in a day the days until a shortage at the receiver can so go back to the older answer until the report comes.
- **A standing shipment is no news of its own.** Nobody gets a report that one was set, only of each sailing. Whoever knows of the shipment expects the sailing of a midnight before the news of it, and is wrong if the station changed the shipment or its stock unheard. That is on purpose: the count is the same whatever happened.
- **The window and a delay above 0.** The convoy sample cannot meet these four. All were closed on 2026-12-26, and a test follows every link and reads every station report with delays of 0, 360 and 1440 minutes:
  - A station's report reaches the leader at once, so it can tell of an arrival before the news of it. *Now it is written when it happens and travels as long as the news.*
  - A station's report crashes if the leader is aboard the late convoy and hears of its arrival before the missed promise. *It no longer did when this was checked. Now one report tells of both.*
  - Some links from the promises and the inbox open "Nothing to read", because they look for a report by the time of the event and not by the time it was told. *Both now use one list of these reports.*
  - An officer's letter can leave out a sentence about the delay. *She was aboard and says it.*
- **Where the window looks.** A ship's port, a station's fuel, letters, and the outcomes of promises and commitments are shown as the leader last heard of them. Standings and the holders of posts too, since 2026-12-26, and in the port where the leader is she sees which ships are gone. What a station keeps back, and since 2026-12-28 what it sends every day, is heard like news since the same day: the state holds the changes that can still be on the way, until the next change drops the old ones. The office that decided a change knows it at once. Orders are still read from the present state. Its own run has 0. The panels of the next pull request have to read what was told.
