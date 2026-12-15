# Packages

Packages with no code of their own, whose dependencies give a project one reference per role
instead of one per assembly. `Diligent.Game` is the engine for a game's code; a plugin is named by
its own package beside it. Every library in the solution is a package too, made by
`Code/Tools/pack.py`.
