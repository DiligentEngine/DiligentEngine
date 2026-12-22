# The Code node in the Assets panel

**Status:** BUILT 2026-12-21 and merged. Its layout (files in the tree) is replaced by
`code-as-files.md`: the Code and Plugins nodes become a file system browser shown like Content,
the Code node first.

## The problem

The Assets panel shows the source database's groups under "Content", and nothing else. A
project's `Code/` folder is linked into the sources mount as the code group (`ProjectLayout.CodeDir`),
but code assets join ordinary groups (`EditorProject.AdoptNewCode`), and a C# game's own files (its
package's `Plugin.xml`, each part's `.csproj` and `.cs` sources) are no assets at all. They are
reachable only through the code opener: a log line's file reference, or Project > Open Code
Folder. An author cannot browse the game's code from the editor.

What already exists: `EditorPages.OpenFile` opens a file that is no asset in a `TextFilePage`
(plain text in the code editor, saved to disk), the code opener opens a file where the Code Editor
preference says (the built-in page, VS Code or a command), and `CodeWatch` sweeps `Code/` and
`Plugins/` on the editor's watch lane for the code reload.

## The design

- **A "Code" node beside "Content"** in the panel's tree, listing the folders and files under
  `Code/` as they are on disk, folders first. Build output and dot-folders (`bin/`, `obj/`, any
  name starting with a dot) are not listed: the same skip rule as `CodeWatch`, which takes the
  dot-folders on too. The game's own package is here (`Code/<Game>`, as the game template and the
  samples lay it out).
- **A "Plugins" node beside them** when the project has a `Plugins/` folder: the project's local
  plugins, packages it carries that are not its game's code. The same tree, opening rule and menu
  as the Code node.
- **Opening a file:** a file an asset owns opens as that asset (its page, or its usual opener). Any
  other file opens where the Code Editor preference says, the same path a log line's file
  reference takes, so one rule covers both. The preference wins for every kind of file, a `.cs`
  file included.
- **The node's menu:** Open, Open in Outside Editor (when the preference is the built-in editor:
  the program the desktop opens the file with), or Open in Built-in Editor (when it is an outside
  one), Reveal in File Manager, Copy Path (within the project).
- **Kept in step with the disk:** the node refreshes from what `CodeWatch` finds, rather than
  walking the folder a second time. The watch sees files, so a new folder shows once a file is
  in it.
- **MCP:** nothing new; `code_open` already opens a file by its `Code/...` path.

## Not in the first pass

Making, renaming, deleting or moving files from the node. A plain file operation can break a
project (a renamed `.csproj`, a moved part, a folder a package's manifest names), so those need
rules of their own.

## Decided

- **Plugins/ is a node of its own** (2026-12-21), shown when the folder is there: `Code/` holds the
  game's code and `Plugins/` the project's local plugins, two things, as Content is apart from
  Code. Building this found that Add Native Code and `plugin_scaffold` looked for the game's
  package at `Plugins/<Game>`, by an id taken from the project's name; the game's package is now
  the project's package under `Code/`, whatever its id.

## Steps

1. The code folders' trees as a model (folders, files, the skip rule, refreshed from the watch's
   changes), with tests.
2. The panel's nodes, the opening rule and the menu, with tests through the panel.
