# Screens · What comes after the frame

Status: proposed, 2026-12-26. It goes on with pull request 4 of [step 2](step-two.md). Each part is a small pull request of its own. A window check opens each with mouse and keyboard. It proves state and text, not how it looks.

**One rule for all:** a screen shows only what the leader was told. What a screen needs comes from the desk, never from the campaign.

| | Part | Done when |
| --- | --- | --- |
| A | An officer's page | Below |
| B | Colour on the world map: who holds the land, and whose waters a zone is | A player can tell at a glance whose land and sea it is, with a legend |
| C | Faults that were left in the screens | Each has a test that failed before |
| D | A move order: choose a fleet, then a station, and see what it costs before confirming | Planned only. It needs a command in the core |

## A · An officer's page

Pressing an officer opens her page at the right, in place of the other panel there: from her station, her fleet, her ship, a letter, a report or a promise. Whoever is named as commander of a station or fleet can be opened from there too, even while she is away. Another nation's officer cannot be opened, because nothing about her is known.

| In this order | Shows |
| --- | --- |
| Picture | 120 by 150 pixels at the top left. Without one, her initials and "no picture" in the same frame, so that nothing moves |
| Beside it | Her post, where she is and since when, and her standing with you, in words |
| Told | The last three things your office told her, newest first: an order that moved her ship, an instruction to a fleet she commands, an answer to her letter. What others told her is not shown, and the page does not guess it |
| Promises | Those between you, the open ones first |
| Abilities | Tactics, logistics and administration, from 1 to 20 |

**Pictures** come from one folder outside the checkout, named by the option `--pictures` or the variable `MARITIME_PICTURES`. There is no default folder. The file is the officer's picture identifier with `.png`.

- An identifier of anything but letters, digits and hyphens is not looked up, so it cannot leave the folder.
- No folder, no file or a broken file: the initials. The game goes on, and the log says that a picture could not be read, without its name or path.
- A picture is cut to the frame about its middle and never stretched. It is read once in a run of the program.
- No rule, save or checksum knows of pictures. None is in the repository. The check draws its own.
