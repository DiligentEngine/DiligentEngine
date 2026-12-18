# Roboto

`Roboto-Regular.ttf` is the GUI's built-in font: Diligent.Engine.GUI carries it, and a project that
names no default UI font draws its text with it. New projects are seeded with it as their default.
The font tests use it too, as a real typeface to parse and bake. `LICENSE.txt` is the Apache
License 2.0 text, which the third-party notices carry.

- **License:** Apache License 2.0
- **Source:** https://fonts.google.com/specimen/Roboto

A real font rather than a synthesised one: the parsing paths under test are the name table,
the glyph tables and the kerning tables, and a hand-built fixture would only exercise the
shapes it was built to have. What it costs is that the tests assert RELATIONS between
metrics rather than exact numbers, since the numbers belong to this typeface.
