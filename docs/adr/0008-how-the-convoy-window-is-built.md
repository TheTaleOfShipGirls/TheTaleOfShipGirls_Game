# ADR-0008 — How the convoy window is built

## Status
Accepted, 2026-12-23, with pull request 17. Builds on [ADR-0007](0007-what-the-screens-may-read.md).

## Context
The desk hands out screens as records with their text. A window has to draw them, take input and keep its place while the clock runs. At the fastest speed the text changes in every frame. If a list is thrown away and drawn again each time, a mouse press and its release meet two different buttons, the keyboard focus is lost and a scrolled text jumps back.

The desk also trusts the window on one point: accepting the fleet's plan counts as the leader's choice, so the question must really have been on the screen.

## Decision
- **Second scene, not a new host.** `Convoy.tscn` becomes the scene that starts. The harbour scene stays for its replay checks and starts with an argument.
- **The scene draws and holds no facts.** It knows which window is open, the speed and where stations lie on the drawing. Everything else comes from the desk each time. It may not use the simulation. A test checks that.
- **Built in code, then compared.** After each change the scene builds the controls it wants and compares them with those on the screen. Equal controls stay and take the new text. Only different ones are replaced. A button is the same only if it leads to the same thing, so it cannot change its meaning under a finger. That includes the button for the next deadline. Each sheet has its own Close. When the button with the focus goes away, the focus moves to something that decides nothing. So focus, scrolling and a half-finished click survive.
- **The question is shown before it can be accepted.** The button that accepts does nothing until the engine has drawn the question's text inside the window.
- **No run is lost without a question.** The menu, "Play again" and closing the window from outside ask first, unless the run is finished and stored. Closing the window a second time goes through after 0.6 seconds, so that a double click does not answer a question nobody could read.
- **The check uses real input.** It presses keys and clicks at positions, so a covered, missing or unreachable control fails it. It plays the branches to their pinned checksums and measures every control at 1280×720.

## Alternatives
- Scenes laid out in the editor: easier to restyle by hand, but the lists are made from data anyway, and reviewers cannot read such a file well.
- Update each label by hand: less work for the engine, but every screen then exists twice, once to build it and once to update it.
- A picture comparison in the check: finds more, but fonts differ between systems, and every change of wording fails it.

## Consequences
Every refresh builds controls that are mostly thrown away. With the most on the screen one refresh took about 1 ms on an Apple Silicon Mac. Only what is open is built. The drawing's positions fit this one sample, because scenarios hold no positions. Pictures still need a person who looks at them.
