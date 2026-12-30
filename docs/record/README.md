# Entries of the engineering record

One file for each entry, so that two pull requests never write to the same one. The open risks and the entries up to 2026-12-29 are in [engineering.md](../engineering.md).

- **Name:** the date and time in UTC, then a few words: `2026-12-30-0240-entries-in-files.md`.
- **First line:** a title, `# Entries in files of their own`. What to write is unchanged: what was decided or found, why, and links to the plan or [ADR](../adr/).
- **To read all in order:** `cat docs/record/2*.md`.

An entry that a branch added to `engineering.md` moves to a file here when the branch next brings `main` in. The check fails until then. Its links need `../` in front, as in `../plans/cargo.md`.
