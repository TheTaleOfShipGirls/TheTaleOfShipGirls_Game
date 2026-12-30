# Entries in files of their own

`docs/engineering.md` was in 49 of the 62 merges that had a conflict, out of 183 in the history of `main` and of all pull requests. In 48 of them the only reason was that two entries were added at the same place.

- **Each new entry is a file here.** `tests/gate_tests.py` fails if an entry is added to the old file, or if a name here has another form.
- **The old entries stay where they are.** Nobody edits them, so they do not conflict, and links to them hold.
- **The risks stay in one list,** because they say how things are now. Only one of the 49 touched them.
- **Not chosen:** git keeping both sides by itself (`merge=union`). It would also keep both versions of a risk that two people edited, without a word.
