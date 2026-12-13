# sheenbidi.Net

What this binds and where it came from.

| | |
|---|---|
| upstream | [SheenBidi](https://github.com/Tehreer/SheenBidi), version 3.0.0 |
| licence | Apache-2.0; the text beside the sources in `sheenbidi/LICENSE`. The project ships no NOTICE file. |
| native half | HERE, moved in when the Beef binding was deleted. `build-native.sh` builds `sheenbidi` for every target from the upstream sources. |
| translated from | `sheenbidi-Beef/src/SheenBidi.bf`, in git history, declaration for declaration |

## Why a binding at all

The bidirectional algorithm is UAX #9, and the half of it that matters here needs the Unicode
character database: which characters are strong, weak or neutral, and in which direction. That is
data, not logic, and vendoring the data would mean keeping it current with every Unicode release.
SheenBidi is the data and the algorithm over it.

The engine's own `BidiReorder` keeps rules L1 and L2, which are simple enough to own, so what the
library is asked for is only the levels.

## The surface

Seven entry points, the whole of what the engine's resolver calls. An **algorithm** over a
codepoint sequence, a **paragraph** from it, and the paragraph's base level and resolved levels.

- `SBAlgorithmCreate`, `SBAlgorithmRelease`, `SBAlgorithmCreateParagraph`
- `SBParagraphGetLength`, `SBParagraphGetBaseLevel`, `SBParagraphGetLevelsPtr`,
  `SBParagraphRelease`

Both handles are **opaque**: the Beef declared empty `[CRepr]` structs so a signature said which
handle it took, and these are `void*` behind named parameters for the same reason. Nothing above
`Fonts.Bidi` sees either.

## The two Default levels are not 0 and 1

`SBLevelDefaultLTR` (0xFE) and `SBLevelDefaultRTL` (0xFD) mean "take the direction from the first
strong character, and fall back to this one if there is none". Passing a plain 0 or 1 instead
**forces** the direction, which is a different answer for any paragraph that has a strong
character of its own. That distinction is what `TextDirection.Auto` rests on, and the suite pins
it both ways.

## The levels pointer is borrowed

`SBParagraphGetLevelsPtr` points into the paragraph. It is valid until `SBParagraphRelease`, so
the resolver copies the levels out before releasing, which is what `BidiLevels` is for.

## What the suite pins

The Beef's probe checked two things and both are here: `"abc "` then three Arabic letters resolve
to a left-to-right paragraph whose Arabic sits at level 1, and a paragraph with no strong
character takes whichever base level it was given. Those prove the library linked, the sequence
struct's layout matches, and the levels pointer is read right.

Three more that a probe would not bother with: a run of pure Arabic is right to left throughout
and says so without being told, a paragraph stops at the separator inside its text rather than
running to the end of the buffer, and the handles release in order.
