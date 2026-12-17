# WinXotic dev.14 transition preview

A recoverable local checkpoint contains the previous Git HEAD, tracked patch, new source files, and an inventory of files with interaction and routing hooks. The inventory covered 45 source files matching click, selection, modal dialog, and navigation registrations. It is a static inventory rather than recorded runtime coverage of all controls.

## Shared changes

- RForm initializes its Cosmic background immediately and themes child controls during Load. This covers the existing RForm inheritance tree, including top-level WinXotic settings and embedded pages.
- ScreenNavigation prepares the route while its shell is hidden. It explicitly fits the shell and document area to the client viewport, applies the theme, then reveals the destination and hands off input. Back commits after the invoking input handler, with existing ownership and order restoration. The former positional slide no longer changes a dialog's client frame during opening or closing.
- The HUD viewport buffers its paint and updates the native clipping region only when it actually changes.
- The trailer host is added behind artwork. The existing playback-confirmation and fade logic reveal the running decoder.

Modified for this milestone are app/UI/RForm.cs, app/UI/ScreenNavigation.cs, app/Settings.Hud.cs, app/Library/LibraryTrailer.cs, app/GHelper.csproj and README.md. Prior dev.13 metadata, diagnostics, and ROM changes are included.

## Limits

Native Windows common-dialog rendering, media rendered by separate apps, and the Windows compositor are outside the managed route. The route checks cover initial geometry and color state and focus. They cannot establish the absence of single-frame flashes across every DPI, display, or render backend. Physical controller, live trailer playback, mixed-DPI and high-refresh visual verification remain open.
