# Code as files

**Status:** APPROVED 2026-12-21 (the design and its three decisions); BUILT 2026-12-22 on the
`code-as-files` branch, not merged.

## The problem

A project's code is two things at once. Its `.cs` files live under `Code/` as files, but each
behaviour class a scene can use also has an asset of its own, a `BehaviorClassAsset` in a content
group, holding the class's short name (`ClassName = "Door"`). Scenes, prefabs, a scene's own
behaviour and the project's run behaviour refer to the class through that asset's guid; the cook
builds the game to describe the class (its properties, their defaults and display data) into a
`BehaviorClassSource` product, and the player reads the class from that product.

The asset adds bookkeeping and no safety:

- **Every class needs an asset made by hand.** The New Asset creator leaves the class empty; the
  sample games make theirs with a `Tools/behaviors.py` each, 58 assets in all.
- **The asset names the class by its short name**, and the registry keys by short name too, so two
  classes named alike in different namespaces collide: the second registration silently replaces
  the first (`BehaviorRegistry.Register`).
- **A renamed class is caught late.** The asset keeps the old name, its cook fails, and a scene
  learns at run time that its class is "not registered in this build".
- **The export does not need it.** The generated player registers every class the game declares,
  whatever the assets name.

## The design

Code is code: files under `Code/` and `Plugins/`, built by their projects, and named where it is
used by what it is. Content stays as it is.

### A behaviour is named by its full type name

- Scenes, prefabs, a scene's own behaviour and the project's run behaviour store the class's full
  type name, `Holdout.Turret` (a nested class as `Outer.Inner`), where they store a guid today.
  The scene and prefab text says which class it means, and a rename shows in a diff.
- The registry keys by full type name. Two classes can share a short name in different namespaces.
- An entity behaviour's record keeps its property overrides as it does now, by name hash.

### A class describes itself

- The source generator that writes each class's field accessors also writes its description: its
  kind, and per property the name, hash, value kind, asset type, description, replicated flag and
  display data, read from the attributes at compile time. The class registers it with the
  registry, from the module initializer that registers its fields.
- A property's default is what a fresh instance holds, read through the generated getter.
- So the player describes a class without reflection and without a cooked product, and the editor
  reads the same description from the game it has loaded; the cook-time describer and its
  reflection go.
- A class's display text is what its attributes say, compiled into the game: changing it is
  changing the code.

### What is missing is a check, not a cook failure

- A validation pass reports every scene, prefab and setting naming a class the game does not
  declare, with the class names it does declare that are nearest, as the cook's NotFound does
  today. The editor runs it when the game is rebuilt; an export runs it before it builds.
- A run that meets a missing class reports it and runs without that behaviour, as now.

### The export ships the game's code whole

- The player already registers every class the game declares; nothing changes there but the key.
  No class product rides in the content pak.

### The editor

- **The inspector's class field** is a picker over the classes the loaded game declares (and the
  loaded plugins), by kind, showing the short name with the namespace beside it.
- **Hot reload** keys a bound class by the registry's generation instead of a resource hold: a
  rebuild makes a new generation, and an entity whose class changed is made again, as it is when
  its class product is swapped now.
- **MCP:** `behavior_add` and the tools that name a behaviour class take the full type name;
  `behavior_list` already answers names. The asset-based arguments and their descriptions go, and
  the guide says so.

### The Assets panel

The Code and Plugins nodes become a file system browser that looks and behaves like Content:

- The tree lists folders only; selecting one shows its folders and then its files on the right,
  and the breadcrumb follows (Code > Enemies). A folder's row opens it; a file's row opens where
  the Code Editor preference says.
- A file or folder row has the code menu (Open, the other way to open, Reveal in File Manager, Copy
  Path); the empty area offers Reveal and Copy Path for the folder shown.
- Search looks in the folder shown and under it. The type filter is Content's and hides while a
  code folder is shown. Code rows do not drag.
- **The Code node comes first**, then Content, then Plugins.

### Migration

- Each old reference is a guid of a `BehaviorClassAsset`, whose `ClassName` and the game's
  declared classes give the full type name. The editor rewrites a project's scenes, prefabs and
  settings once, when it opens one with class assets, then deletes the class assets. The sample
  games are migrated this way and committed, and their `Tools/behaviors.py` go.
- A short name two classes share is reported and left for the author to choose.
- The player never reads the old format: an export recooks.

## Not in this work

Making, renaming, moving or deleting files from the Code browser. When that comes, a rename of a
file or class rewrites the references to it across the project.

## Steps

1. The registry by full type name, and each class's generated description registered with it;
   the editor and the player describe classes from it. Tests: a class's description from the
   generator; two classes sharing a short name both registered.
2. References by type name: entity behaviours, a scene's behaviour, the run behaviour; their data
   versions bumped; the migration from class assets. Tests through scenes, prefabs and settings,
   and the migration of a project with class assets.
3. The editor: the class picker, the missing-class validation, hot reload by generation, the MCP
   tools and their guide. Tests for each.
4. The class asset, its creator, builder, product and pipeline registration removed; the sample
   games migrated, their class assets and `Tools/behaviors.py` deleted.
5. The Assets panel's file system browser, the Code node first. Tests through the panel.
