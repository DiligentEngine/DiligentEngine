# Sprite sheets: our own format, importers in the pipeline

PROPOSED.

## Why

A sprite atlas asset's file today is a foreign property list (`.plist`) that every cook reads
again, and the reader for it sits in `Diligent.Sprites`, the runtime library, named for the
engine whose format it is. So the engine has no sprite sheet format of its own: only a foreign
one with a texture, a scale and clips laid over it.

The engine proper should know only our format. Foreign formats are the pipeline's to import,
as image formats import to textures: many importers, one asset format.

## What stays

- The runtime: the cooked product `SpriteAtlasSource` (texture id, sheet size, pixels per unit,
  frames, clips), `SpriteAtlas`, `SpriteFrame`, `SpriteClip`, the clip clock and the frame quad.
  Games use only these and keep working unchanged.
- The names. `SpriteAtlas` and `SpriteAtlasAsset` stay; the fault is the format, not the name,
  and the saved type name `Diligent.Sprites.Pipeline.SpriteAtlasAsset` keeps loading.
- The tools' interface: `asset_import` of a `.plist` is one call answering the atlas's guid,
  and `sprite_atlas_edit` keeps its arguments, `framePrefix` included.
- The property list parser in `Diligent.Xml`: it reads Apple property lists, a general format.

## The asset

`SpriteAtlasAsset` holds the sheet itself:

- `Texture`: the texture asset.
- `PixelsPerUnit`.
- `SheetWidth`, `SheetHeight`: nought when not known, as in the cooked product.
- `Frames`: every frame, in order. Each has the fields `SpriteFrame` has: name, rectangle, trim
  offset, source size, rotation.
- `Clips`, as now.
- `FileName`: the file the frames were imported from, or empty for a sheet made in the editor.
  Only a reimport reads it; the cook never does.

The three new fields are appended: a text asset saved before them reads with them empty. (A
data version bump would not do: a generated body refuses a payload saved before its type had a
version.) An atlas that names a file and has no frames is one saved before atlases held their
frames (`HasOwnFrames` false).

### The frames' stored form

The text backend writes every field of an object on a line of its own, so a frame written the
generic way takes about 450 bytes. Across OpenDuel's 1,273 sheets (69,098 frames) that is about
31 MB of text, against 5.9 MB for all their atlas assets today.

So the frame list has a hand-written body. In text, a frame is one string:

```
x y width height flags [offsetX offsetY sourceWidth sourceHeight] name
```

- `flags` is always present: `-`, `r` (rotated), `t` (trimmed) or `rt`. The four trim numbers
  follow only a `t`. So a name never reads as a flag, whatever it holds.
- A frame is written as trimmed when its offset is not nought or its source size differs from
  its size, so an offset on an untrimmed frame is kept.
- Offsets are floats (some are fractional, some negative), written in the invariant culture with
  the shortest form that reads back exactly.
- The name is everything after the one space that follows the last number, untrimmed: leading
  and trailing spaces are kept. An importer refuses an empty name and a name holding a line
  break, with InvalidArgument naming the frame's place in the source.

A frame's line averages 45 bytes over OpenDuel's frames, about 65 to 70 in the file with its
tags and indent: about 5 MB across their sheets. The binary backend stays positional.

## Importers

A foreign format is read by a file importer in a pipeline package. Each fills the same asset:

- it claims the atlas and its texture as now, so a reimport keeps both guids;
- it replaces `Frames`, `SheetWidth` and `SheetHeight`, and sets `FileName`;
- it keeps `Clips` and `PixelsPerUnit`.

Frame names are taken exactly as the source gives them (`.png` and all): clips list frames by
name, and tools match on prefixes.

The first is the property list sheet importer (frame layouts 0 to 3), which is today's reader
moved out of `Diligent.Sprites` into `Diligent.Sprites.Pipeline` and named for what it reads. It
refuses a property list that is not a sprite sheet (a particle system's) with NotSupported, as
now. Others (Aseprite JSON, TexturePacker JSON, a grid slicer over a plain image) join later the
same way; none is needed now.

`Diligent.Sprites` then no longer references `Diligent.Xml`.

## The cook

The builder reads the asset alone and writes `SpriteAtlasSource` from it. It reads no file, so a
sheet made in the editor cooks as one imported does. The warnings stay (no texture, a duplicate
clip name, a clip with no frames) and one joins: a clip naming a frame the sheet lacks.

## Moving existing assets

An atlas saved before atlases held their frames names a file and has none. Migrating one reads the property list its
`FileName` names and fills only `Frames`, `SheetWidth` and `SheetHeight`. It does not run the
importer: `Texture`, `Clips`, `PixelsPerUnit` and the texture asset are left as they are, so an
atlas whose texture was moved, renamed or chosen by hand keeps pointing at it. Guids and frame
names are unchanged.

- **The editor and the MCP hosts** migrate on opening a project and write each atlas back with
  its frames, logging the count. Each asset is written whole, so stopping half way is safe: the
  next open carries on with those still without frames. The pass is general (`IUpgradableAsset`,
  `EditorProject.UpgradeAssets`): it reads only assets of a type with an upgrade the manifest
  does not list, and once every asset has it the manifest lists it (`AssetUpgrades`), so a later
  open reads no atlas to ask. A plugin's content is its plugin's to upgrade.
- **The cook tool and the exporter** never write sources. They migrate in memory, reading the
  property list for such an atlas at cook time, so a build neither dirties a checkout nor
  needs write access. That in-memory path is the only old-format code that stays.
- An atlas whose source is missing is reported and left as it is; its cook fails with NotFound,
  as it does today.

Every migrated atlas cooks once more, since its recipe changes.

## The editor

An atlas page shows the sheet: the texture with the frames outlined, a frame list filtered by
name, and for the selected frame its rectangle, trim and rotation. Imported frames are read only
there (a reimport replaces them); a sheet with no `FileName` edits them. Clips keep their own
editor.

## MCP

`sprite_atlas_read` reads frames from the asset. `asset_import` and `sprite_atlas_edit` answer
and take what they do now. McpGuide and the shipping docs describe the sheet in our terms and
name the property list as one source format.

## Tests

- The property list importer on each frame layout, and on OpenDuel's sheets with both rotated
  and trimmed frames (`fx_distortion_hex_shield`, `tiles_board`, `tiles_action`, `rays`) as
  fixtures. They come unchanged from OpenDuelyst (github.com/open-duelyst/duelyst), dedicated
  to the public domain under CC0 1.0: taken from there, with the CC0 text beside them and the
  source credited. The import test's picture is a small one of our own under the same file name.
- A reimport keeps guids, clips and pixels per unit and replaces frames.
- The frame form round-trips in text and binary: names beginning `r ` and `trim `, names with
  leading and trailing spaces, fractional and negative offsets, an offset on an untrimmed frame.
- An empty name and a name with a line break are refused at import.
- An atlas saved before it held frames migrates to the same frames the old cook produced, leaves its texture,
  clips and scale alone, and a texture moved by hand stays the one it names.
- A migration stopped half way resumes on the next open.
- The cook tool and the exporter write no source file when cooking such atlases.
- A sheet with no source file cooks.
- The builder reads no file (a test double for the file system).

## Rollout

1. Diligent: this spec, built with its tests.
2. OpenDuel, with the user's word to update its engine checkout: save every frame as today's
   reader gives it, migrate its 1,273 sheets, compare all frames, clips, pixels per unit and
   guids, then run its tests and an export.
3. The C++ engine, the same change.
4. Port notes to Sedulous.

## Not in this

- A new source format.
- Packing sheets from loose images.
- Renaming atlas to sheet.
