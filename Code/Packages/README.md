# Packages

Packages with no code of their own, whose dependencies give a project one reference per role
instead of one per assembly. `Diligent.Game` is the engine for a game's code; a plugin is named by
its own package beside it. Every library in the solution is a package too, made by
`Code/Tools/pack.py`.

`Diligent.FromSource.targets` is how a game inside an engine checkout builds against the source
instead: with `DiligentFromSource` set, each engine package the game names becomes a reference to
the project that packs it, found by the package's id, which is its project's name. A third party's
package stays a package. Nothing of the engine's is copied beside a library; an executable, the
game's player, carries the engine as it would a package's.

A new game starts from the template in `Data/Templates/Game`: its `Project.xml`, its solution, the
engine version pinned once in `Directory.Packages.props`, the checkout detection that turns
`DiligentFromSource` on, and the game's code as the project's own plugin package under
`Code/<Game>/` (its `Plugin.xml` and its Engine part, `<Game>.Engine`). Editor, Pipeline and
Tooling parts go beside the Engine part when the game needs them; each host builds and loads the
parts its role takes. There is no player project: export generates one.
`dotnet new install Data/Templates/Game` makes it `dotnet new diligent-game -n <Game>`, with
`--engineVersion` naming the packages' version.
