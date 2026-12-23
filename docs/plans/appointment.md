# Plan: appoint one of three officers

**Status: proposed, 2026-12-23. Not authorised.** Nothing here is built. The convoy sample must be judged first. The numbers and names are invented for this repository.

## Objective

The player fills one empty post from three officers. Each is the best choice for a different reason, the screen says why, and what follows can be compared from one save, as in the convoy sample.

## The situation

First Flotilla has no commander, so it gives no orders. Convoy CV-1 should sail within hours, and two escorts are promised to Saltmere.

| Officer | Fit for the fleet | When she takes the post | What it leaves behind |
| --- | --- | --- | --- |
| Teal | Best | When she docks, hours after the convoy should have left | Nothing. She holds no post |
| Marrow | Good | At once | Amber Quay without a commander |
| Lark | Weakest | At once | Saltmere without a commander |

Appointing nobody is the fourth branch. The post stays empty and the convoy stays in port.

This needs no new rule for travel or for the effect of an empty post. Time decides between the best officer and a promise.

## What exists and what is missing

| Need | Today |
| --- | --- |
| The order, given by the leader's office, in force a minute later, replaceable while it waits | Exists: `AppointOfficer` |
| She takes the post once present, and the old holder acts until then | Exists, ADR-0006 |
| An empty post gives no orders | Exists: `OFFICE_VACANT` |
| Reports of an appointment and of taking a post, with who learns of them | Events exist. The desk has no texts for them |
| Save, load, replay, preview and forecast of the order | Exists. The forecast says nothing about posts |
| Abilities of an officer | **Missing** from the scenario |
| What a post needs, and a rating for each candidate | **Missing** |
| Screens for posts, candidates, one person and the order | **Missing** |
| A demonstration that starts at another decision than the convoy's | **Missing**. The desk is written for one convoy, one meeting and one letter |
| An effect of the rating on results | **Missing**, see question 1 |

## Scope

**In.** Three officers of the player's own government, one fleet post, four branches from one stored save. Four screens: the list of posts, the comparison of the three, one officer's page and the order with its preview.

**Out.** Foreign candidates, several posts for one officer, workload, experience, traits, trust as part of a rating, refusal by the officer, effects on anyone's standing, portraits, battle, and any AI that appoints.

## Rules to add

1. **Abilities.** A character of the scenario may have whole-number abilities from 1 to 20. A post says which it reads and with which weights, in tenths that add up to ten. Both are scenario data.
2. **Rating.** One pure function: the weighted sum in tenths, with whole numbers only. 13.5 is stored and compared as 135. Two officers less than a point apart are shown as "little to choose".
3. **Knowledge.** The leader reads exact abilities of the leader's own officers and nothing about others. `LeaderFacts` remains the only class of the desk that reads the state.
4. **Nothing else changes.** A rating changes no result in this slice unless question 1 is answered otherwise, and the screen then says so.

## Acceptance criteria

| # | Criterion |
| --- | --- |
| 1 | The post, its needs and the three candidates can be read from the screens alone, with the same lines in the same order for each |
| 2 | Each rating equals a table worked out by hand, kept outside the simulation. An ability that the post does not read changes no rating |
| 3 | The preview names when she takes the post and which post she leaves empty, and both come true |
| 4 | The four branches end as pinned: who holds which post, when the convoy sailed, whether the promise was kept |
| 5 | The same orders by a player and by an AI, in any time step and with a reload, give the same results |
| 6 | An appointment that is refused, replaced or overtaken by another changes nothing and says so |
| 7 | Nothing about a foreign officer's abilities reaches a screen, a report or a refusal code |
| 8 | The convoy sample still ends with its pinned checksums, except where the save format changed, which is named |
| 9 | Every screen works by mouse and by keyboard at 1280×720 and passes the present measurements |

## Test plan

| Layer | What it proves |
| --- | --- |
| Unit | 2, 6 and 7. Scenario files with a wrong scale, unknown ability or weights that do not add up are refused with a code |
| Comparison runs | 4 and 5, with expected values written by hand before the first run |
| Desk | 1 and 3. Every offered order is given in random situations and ends as the preview said, as for the convoy. Runs that differ only in what the leader cannot know give equal screens |
| Window check | 9, for all four branches |
| Regression | 8, with the present checks |
| By hand | Whether a person can say afterwards why she chose, and what it cost. No script can judge that |

Faults are planted for each new rule, and an independent reviewer plants others.

## Steps, one pull request each

1. Abilities and post needs in the scenario, their checks, the rating, an ADR.
2. The sample with its save, four scripts and expected results.
3. The desk: facts, texts and preview. This includes separating what is about the convoy from what every demonstration needs.
4. The four screens in the window.

Steps 1 and 2 add nothing a player sees and can be taken back alone. **Hard to undo:** the scenario fields of step 1, once someone else produces such files.

## Questions to answer first

| # | Question | Options | Recommendation |
| --- | --- | --- | --- |
| 1 | Does a better rating change a result? | **A.** Not yet. The screen shows fit, and says that it has no effect. **B.** One small, visible effect, for example on the time a convoy needs to leave | **A** for this slice. What a commander's skill does belongs to battle, which is not started, and an effect invented now would be thrown away. The choice still has consequences, through time and empty posts |
| 2 | Does an officer keep her old post? | **A.** No, as built. **B.** The player chooses | **A.** B needs a rule for divided work, and the one-post rule can be changed later |
| 3 | Which abilities exist? | **A.** Only the two or three this post reads. **B.** The full list | **A.** The format takes more names later without a new version |
| 4 | Does the leader see everything about own officers from the start? | **A.** Yes, abilities. **B.** Only what has been seen | **A.** B needs a rule for discovery |
| 5 | Where does a fleet's commander have to be? | **A.** Docked anywhere, as built. **B.** At the fleet's home port | **A.** With B, someone would have to order her voyage while the fleet has no commander |

## Risks

- With 1A the best officer can look pointless. The page has to say plainly what the rating does and does not do.
- The desk may need more separation than expected. If step 3 grows beyond one review, the separation becomes a pull request of its own.
- Three columns of text at 1280×720 are tight. The window check will show it, and the order of the lines decides what can be cut.
