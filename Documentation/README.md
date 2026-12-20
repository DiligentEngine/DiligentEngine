# Documentation

The engine's own documents: designs, plans and what a user of the engine reads. How to build, test
and change the engine is in `AGENTS.md` at the root, and the record of the port from the Beef
engine, row by row, is `PORT_STATUS.md` beside it.

- `Specs/`: a design for work not built yet, one file each, with its status at the top
  (proposed, approved, in progress) and the decisions taken in it. A spec leaves this folder when
  the work it describes is done, and what it decided is then the code's and the documents' to
  say.

- `Plans/`: `backlog.md`, the work queue: what is in flight on a branch, what is owed before it
  merges, and what waits.

A folder joins this list when its first document does.
