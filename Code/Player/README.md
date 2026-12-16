# Player

The application that runs a game, on each platform: the startup every player shares
(`Diligent.Player`), the desktop and web boots (`Diligent.Player.DesktopMain`,
`Diligent.Player.Web`) and the desktop and Android executables over them; an export generates a
game's own executable over a boot. A host of the engine, as the editor and the tools are, rather than
part of it.

`Diligent.Player.Web` also holds what a browser build needs: `browser/` (the settings and the native
code's link, imported by the generated web player and the web samples), `wwwroot/` (the page,
which fetches the dist and requests the device before Main) and `player.js` (the player's calls
into the page).
