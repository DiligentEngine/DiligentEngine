# Player

The application that runs a game, on each platform: the startup every player shares
(`Diligent.Player`), the desktop and web boots (`Diligent.Player.DesktopMain`,
`Diligent.Player.Web`) and the desktop and Android executables over them; an export generates a
game's own executable over a boot. A host of the engine, as the editor and the tools are, rather than
part of it.

`Diligent.Player.Web` also holds what a browser build needs: `browser/` (the settings, the native
code's link and the copy of the page into the build), `wwwroot/` (the page, which fetches the dist
and requests the device before Main) and `player.js` (the player's calls into the page). Its
package carries all of it, `browser/` as the package's build files, so a game's web player built
from the feed gets the same build as one built from the checkout, which imports `browser/`
directly, as the web samples do.

The boots and the startup are packages a game's generated player references at the project's
engine version; the executables are not packed.
