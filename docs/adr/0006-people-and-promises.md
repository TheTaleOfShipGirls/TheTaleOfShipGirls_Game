# ADR-0006 — People, promises and who knows what

## Status
Accepted, 2026-12-22, with pull request 13. The part on silence was accepted on 2026-12-23 with pull request 15, the rule for a person with several posts is proposed with pull request 19. A fleet can be delegated since [ADR-0011](0011-abilities-and-delegation.md), and then nobody has to ask the leader. Builds on [ADR-0005](0005-offices-and-voyages.md). Every trust number is provisional.

## Context
Official orders must have personal consequences, and nobody may learn more than they could know. Offices exist, but not the people who hold them.

## Decision
**Holding a post.** A post without a holder gives no orders. The leader appoints an officer to a post. She takes it at the end of the first minute in which she is present, and the old holder acts until then. Present means docked at that station, or for a fleet docked anywhere. Going to sea later does not cost her the post. An officer holds one post, so taking a new one empties the old one.

**Instructions name their source.** An instruction carries the leader's office of the same government. The person who decided an order is that leader, or else the holder of the office.

**Silence is a decision** (added 2026-12-22). A decision put to a leader has a declared default: the post's own order. If the leader was asked and gives no instruction by the deadline, that order names the leader's office that was asked. It then counts as the leader's choice in every judgement, at the same cost as an instruction. The leader and the office that asked read `LEADER_SILENT` as the reason. Everyone else reads `ORDERED_BY_LEADER`, because a report does not reveal how the leader came to a decision. Someone who learned of the silence in a post keeps that knowledge, see Events and reports. If nobody asked the leader, the order is the post's own and costs the leader nothing. An instruction still acts before a default of the same minute.

**Commitments.** A leader's commitment to an officer is judged once, after the orders of the minute.

- A scripted meeting is kept if both are at the station in its minute. A meeting offered later is kept in any minute up to its due minute. A place in a convoy is kept when she sails in one.
- Only planned times decide who caused a miss. The order that made them miss it is the cause, until another order would bring both there in time.
- The leader is at fault if the leader decided that order, or if no order broke it and nobody acted in time. An order of someone else is recorded and costs the leader nothing. Neither does a delay. A refused order counts as no order.

**Convoy promises** are judged once at their deadline: kept, partly kept or missed. The receiving commander loses trust only if a leader decided the sailing order and that order, on its planned times, could not keep the promise. A delay adds nothing.

**Trust** is a number from 0 to 100 from one person toward another, 50 at the start.

| Deed | Change |
| --- | ---: |
| Commitment kept | +4 |
| Commitment missed, leader is the cause | −6 |
| Letter answered with an explanation | +3 |
| Letter answered with a new promise | +1 |
| Convoy promise partly kept, or missed, by the leader's order | −3, −6 |

- One function computes each change from the deed, the existing trust and the person. Its weights are neutral for now.
- Changes of one minute are added up before the limits apply, so their sequence cannot matter.
- A view gives a direction in words, never the number.

**Letters.** After a scripted meeting the officer writes to the leader once, when she is docked: about a meeting missed through the leader, or about a planned convoy that the leader had sent without her by then. The leader has three days. **The declared default is no reply**, applied at the deadline. The first answer closes the letter. An explanation settles the miss. A promise opens a commitment due 30 days after the meeting, and keeping it settles the miss. The answer belongs to the person, not to an office. To anyone else the letter is unknown, written or not.

**Events and reports.** Each event has a permanent number and its cause. Beside the events, each reader has a list of those she was told of, with the reason. A report is what one observer may see of an event, numbered in that observer's own series. It never holds the event number, its cause, who else knows, or whether a player or an AI decided. What a report says goes by the post that was told, and by the person: someone told twice of one event, as a leader who also holds a post, reads the reason that says more. Whoever once read that an order followed from the leader's silence reads it in every later report of that order, even without the post. A new holder learns of it from the next report to the post. The posts themselves keep what each was told. Only the leader's office reads fuel charged and left. Who was not told of a delay reads that a ship or person did not arrive, never why. For a convoy promise this goes by what the post was told: someone who learned of a delay in an earlier post can still read `NOT_ARRIVED` in a new one. A post keeps its reports when its holder changes, and a person remembers what she learned in a post.

**Forecast.** Before an order is given, a copy of the campaign carries it out without interruptions and reports how open commitments and promises would end. It says who would be at fault. Only the person who decides the order gets it, and only for what that person answers for: a leader for commitments, a leader and the commander of the fleet for promises of its convoys. They are told of every delay in the fleet, so an item that waits for a delayed ship can be left out without telling anyone something new. In the minute before she arrives they can notice it, because an order given then finds her docked.

**Foreign stations.** No ship may start in, or be sent to, a station of another government. She could not refuel there.

## Alternatives
- Store a report for every observer: larger saves, and two records that can disagree.
- Judge a commitment from what happened, not from the planned times: a storm would then cost trust.
- Charge a leader for every order of a post: leaders would pay for decisions they never saw.
- Keep the question itself in the state, with its deadline: needed once the game asks many kinds of questions, too much for one.
- Let the leader answer letters through an office: a successor could then answer private mail.

## Consequences
Older saves are refused with `SAVE_RULES`. A commander at sea keeps her post, because no duty needs her presence yet. An offered commitment that is missed costs trust but causes no further letter. An offered meeting is kept at once if both already are at the station. A promise is then worth more than an explanation. That stays until a rule says when an offered meeting takes place.

Whoever gives an order states that the leader was asked, as for an instruction. The simulation cannot check it, so a host must set it only after it showed the question. If the same office gives the order again in the same minute without the mark, that order replaces the marked one and clears the cost. The simulation trusts the office, so the screens must not allow it. A default to do nothing cannot be marked yet, because there is no order to carry the mark. Keeping a convoy in port therefore costs a leader nothing, by silence or otherwise.

**A vacant post** (added 2026-12-28). A post without a holder gives no orders of its own. The leader may act for it: her instruction to it is carried out, for stations and fleets alike, and counts as hers. Before, it was refused with `OFFICE_VACANT`, so a government with fewer officers than posts could not use many of its stations. The code remains for an order the post would give itself, and for a government without a leader. A marked default at a vacant post stays refused, because nobody there could have asked. The number of the rules stays 7: only an instruction to a vacant post that waits in a save in its last minute ends differently.

If the leader's post is vacant, a marked default is refused with `OFFICE_VACANT` and the convoy stays in port. This is intended: nobody was there to ask, so the mark is wrong. The post gives the order without the mark, and it costs nobody anything.

`RulesVersion` stays 3 although results of existing orders can change: a fleet whose order is refused no longer joins the draw for fuel, and `OFFICE_VACANT` now comes before other reasons. That is acceptable only because version 3 has never been released. After a release, such a change needs a new number.

**What a save is trusted for.** Loading checks identifiers, times, deadlines and that events, log, judgements and letters fit each other. An event must name the office that its order names. Each event is known to someone, except an interruption, which is known to nobody. What is carried forward from the past, such as the last departure of a ship, must be what the events say. It does not check the reason, the cause, the decider, the other facts or the exact readers of an event, whether a delegation was ordered, whether a notice of an overtaken appointment is missing, whether a promise was kept as its event says, a trust value between 0 and 100, or whether the fuel in store matches the log. Once a day is cut, it does not check what fuel was owed or who admitted whose warships on that day either. Only replaying the campaign could prove them. The checksum finds accidental damage there. News on the way are checked for their time, not for whether a reader is missing. Someone who edits a save and renews its checksum changes only their own game.
