# Plan: appoint one of three officers

**Status: proposed, 2026-12-23. Not authorised.** Nothing here is built. The convoy sample must be judged first. The numbers and names are invented for this repository.

## Objective

The player fills one empty post from three officers. Each is the best choice for a different reason, the screen says why, and what follows can be compared from one save, as in the convoy sample.

## The situation

First Flotilla has no commander, so it gives no orders. Convoy CV-1 should sail within hours, and two escorts are promised to Saltmere. A second convoy is to leave Amber Quay days later. It gets its fuel only after the commander of Amber Quay has lowered the port's reserve.

| Officer | Fit for the fleet | When she takes the post | What it costs |
| --- | --- | --- | --- |
| Teal | Best | When she docks, hours after the first convoy should have left | The first convoy sails late and the promise is missed |
| Marrow | Good | At once | Amber Quay has no commander. Nobody lowers the reserve and the second convoy is refused its fuel |
| Lark | Weakest | At once | Nothing in this sample. Saltmere is without a commander, and nothing waits there |

Appointing nobody is the fourth branch. Both convoys stay in port.

**One decision only.** The player fills the fleet post, from these three. The desk offers no appointment to another post, and nobody else. Otherwise Fulmar, who has just given up the fleet and is still in port, could take it back or follow Marrow at Amber Quay, and the choice would cost nothing. This is a limit of the sample, not a rule of the simulation, and the comparison says in one line why Fulmar is not offered.

**Who gives the other orders.** The script, for the offices, each at a planned minute:

| Order | Office | When |
| --- | --- | --- |
| First convoy sails | Fleet | At its planned minute, or as soon as the fleet has a commander |
| Reserve is lowered | Amber Quay | Day 12, one day before the second convoy |
| Second convoy sails | Fleet | Day 13 |

None is the leader's choice, so none costs standing. If the post is empty, its order is refused with `OFFICE_VACANT`. The empty post is then the cause of what follows, and the reports can say so. The player gives no other order than the appointment.

| Branch | First convoy | Reserve | Second convoy |
| --- | --- | --- | --- |
| Teal | Late, promise missed | Lowered | Sails |
| Marrow | On time, promise kept | Refused, post empty | Refused, `FUEL_RESERVE` |
| Lark | On time, promise kept | Lowered | Sails |
| Nobody | Stays in port, promise missed | Lowered | Stays in port |

**How the save is made.** A scenario cannot place a ship at sea, and a fleet without a commander cannot send one. So Fulmar commands the fleet first and sends Teal from Saltmere to Amber Quay. Then Fulmar is appointed to Amber Quay, and a minute later Marrow back to it, which leaves the fleet empty. The reports show it.

**Tried on today's code.** An independent reviewer played these branches with a temporary test, with the reserve order given by hand. It was removed afterwards, so step 2 builds them anew. Amber Quay holds 200 t, the convoys take 24 t and 12 t, and the reserve is 170 t, lowered to 60 t. **Only 165 to 176 t works.** At 164 t the second convoy needs no help, and at 177 t the first is refused as well. A test has to hold both edges, or a change of any fuel value breaks the sample without a sign.

## What exists and what is missing

| Need | Today |
| --- | --- |
| The order, given by the leader's office and in force a minute later | Exists: `AppointOfficer`. A newer order replaces it only if it is about the same officer |
| She takes the post once present, and the old holder acts until then | Exists, ADR-0006 |
| An empty post gives no orders | Exists: `OFFICE_VACANT` |
| Reports of an appointment and of taking a post, with who learns of them | Events exist. The desk has no texts for them |
| A second appointment to a post for which another officer still waits | The first one disappears. **No event says so, and she is not told** |
| Save, load, replay, preview and forecast of the order | Exists. The forecast says nothing about posts |
| Abilities of an officer | **Missing** from the scenario |
| What a post needs, and a rating for each candidate | **Missing** |
| Screens for posts, candidates, one person and the order | **Missing** |
| A demonstration that starts at another decision than the convoy's | **Missing**. The desk is written for one convoy, one meeting and one letter |
| An effect of the rating on results | **Missing**, see question 1 |

## Scope

**In.** Three officers of the player's own government, one fleet post to fill, four branches from one stored save. The player gives this one appointment and may replace it with a newer one. Four screens: the list of posts, the comparison of the three, one officer's page and the order with its preview.

**Out.** Appointments to other posts, foreign candidates, several posts for one officer, workload, experience, traits, trust as part of a rating, refusal by the officer, effects on anyone's standing, portraits, battle, and any AI that appoints.

## Rules to add

1. **Abilities.** A character of the scenario may have whole-number abilities from 1 to 20. A post says which it reads and with which weights, in tenths that add up to ten. Both are scenario data. This needs scenario version 3, because [ADR-0004](../adr/0004-scenario-v2.md) raises the version for every change now and older builds refuse unknown fields. Files of version 2 stay valid and have no ratings.
2. **Rating.** One pure function: the weighted sum in tenths, with whole numbers only. 13.5 is stored and compared as 135. Two officers less than a point apart are shown as "little to choose".
3. **Knowledge.** The leader reads exact abilities of the leader's own officers and nothing about others. `LeaderFacts` remains the only class of the desk that reads the state.
4. **An appointment that is overtaken is reported.** If another officer is appointed to a post for which one still waits, or the waiting one is appointed elsewhere, an event tells her and the leader. This changes ADR-0006. An officer who has already taken the post and is replaced does not get her old post back, and the preview says so before.
5. **Nothing else changes.** A rating changes no result in this slice unless question 1 is answered otherwise, and the screen then says so.

## Acceptance criteria

| # | Criterion |
| --- | --- |
| 1 | The post, its needs and the three candidates can be read from the screens alone, with the same lines in the same order for each |
| 2 | Each rating equals a table worked out by hand, kept outside the simulation. An ability that the post does not read changes no rating. Less than a point apart reads as "little to choose", a whole point does not |
| 3 | The preview names when she takes the post and which post she leaves empty, and both come true if nothing delays her and no newer appointment follows |
| 4 | The four branches end as pinned: who holds which post, when each convoy sailed or why it was refused, whether the promise was kept |
| 5 | The same orders by a player and by an AI, in any time step and with a reload, give the same results |
| 6 | A refused order, or one replaced before it acts, changes nothing and says so. An overtaken appointment is reported to the officer and to the leader |
| 7 | Nothing about a foreign officer's abilities reaches a screen, a report or a refusal code |
| 8 | The convoy sample still ends with its pinned checksums, except where the save format changed, which is named |
| 9 | Every screen works by mouse and by keyboard at 1280×720 and passes the present measurements |

## Test plan

| Layer | What it proves |
| --- | --- |
| Unit | 2, 6 and 7. Scenario files with a wrong scale, unknown ability or weights that do not add up are refused with a code |
| Comparison runs | 4 and 5, and both edges of the reserve, with expected values written by hand before the first run |
| Desk | 1 and 3. No other officer and no other post is offered. Every offered order is given in random situations and ends as the preview said, as for the convoy. Runs that differ only in what the leader cannot know give equal screens |
| Window check | 9, for all four branches |
| Regression | 8, with the present checks |
| By hand | Whether a person can say afterwards why she chose, and what it cost. No script can judge that |

Faults are planted for each new rule, and an independent reviewer plants others.

## Steps, one pull request each

1. Abilities and post needs in the scenario, their checks, the rating, an ADR.
2. The event for an overtaken appointment, with its part of ADR-0006. The sample with its save, four scripts and expected results.
3. The desk: facts, texts and preview. This includes separating what is about the convoy from what every demonstration needs.
4. The four screens in the window.

Steps 1 and 2 add nothing a player sees. The event changes the rules number, so older saves are refused and the stored start of the convoy sample is made again. **Hard to undo:** the scenario fields of step 1, once someone else produces such files.

## Questions to answer first

| # | Question | Options | Recommendation |
| --- | --- | --- | --- |
| 1 | Does a better rating change a result? | **A.** Not yet. The screen shows fit, and says that it has no effect. **B.** One small, visible effect, for example on the time a convoy needs to leave | **A** for this slice. What a commander's skill does belongs to battle, which is not started, and an effect invented now would be thrown away. The choice still has consequences, through time and the reserve at Amber Quay. An empty post alone costs nothing today |
| 2 | Does an officer keep her old post? | **A.** No, as built. **B.** The player chooses | **A.** B needs a rule for divided work, and the one-post rule can be changed later |
| 3 | Which abilities exist? | **A.** Only the two or three this post reads. **B.** The full list | **A.** Each later name raises the scenario version again |
| 4 | Does the leader see everything about own officers from the start? | **A.** Yes, abilities. **B.** Only what has been seen | **A.** B needs a rule for discovery |
| 5 | Where does a fleet's commander have to be? | **A.** Docked anywhere, as built. **B.** At the fleet's home port | **A.** With B, someone would have to order her voyage while the fleet has no commander |

## Risks

- With 1A the best officer can look pointless, and Lark can look like the only sensible choice. The page has to say plainly what the rating does and does not do.
- The desk may need more separation than expected. If step 3 grows beyond one review, the separation becomes a pull request of its own.
- Three columns of text at 1280×720 are tight. The window check will show it, and the order of the lines decides what can be cut.
