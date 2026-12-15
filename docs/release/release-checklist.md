# Aeternal: Release Build and Test Checklist

Roadmap P1-11 (application identity) and P1-13 (quality assurance).
Status as of 2026-12-15. A ticked box was done and checked; the note says how.

## Identity (P1-11)

- [x] Product name is Aeternal (`ProjectSettings.asset`; set by `Aeternal > Apply Release Identity`).
- [ ] Studio name. `companyName` is still `DefaultCompany`: the team has to choose one. Set it in Player Settings, then add the old `<company>/Aeternal` folder to `SaveMigration.LegacyFolders` if any tester has saves under it.
- [ ] Application identifier: still the template's `com.DefaultCompany.2D-URP` (seen in the built app's Info.plist). Set `com.<studio>.aeternal` once the studio name is chosen.
- [x] Application icon: `Assets/Branding/AppIcon.png` (from `tools/content/gen_app_icon.py`), assigned as the default icon.
- [ ] Logo: the title is set in the game's font; no separate logo art exists.
- [x] Version numbering: MAJOR.MINOR.PATCH in `ReleaseBuild.Version` (0.1.0), shown bottom-right on the main menu and written to every playtest-log line.
- [x] Saves and Chronus progress carry over from the old `Card Game` folder (`SaveMigration`): copies only where the new folder has no save; the old folder is left alone.
- [x] Development Build is off in `ReleaseBuild.Build` (debug shortcuts and the scripted playtest driver are compiled out with it).
- [ ] Release archive contains only required files: check the zipped build by hand.

## Building

Editor: `Aeternal > Build Release Player` (output in `Builds/Aeternal/`).

Batch (macOS example; close the editor first, or build from a copy of the project):

```
/Applications/Unity/Hub/Editor/6000.2.6f2/Unity.app/Contents/MacOS/Unity -batchmode -quit \
  -projectPath <project> -buildTarget OSXUniversal \
  -executeMethod Aeternal.EditorTools.ReleaseBuild.Build \
  -releaseOut "<out>/Aeternal.app" -logFile <out>/build.log
```

Windows: `-buildTarget Win64 -releaseOut "<out>\Aeternal\Aeternal.exe"`. The
Windows Build Support module must be installed in the Hub.

## Release build made so far

2026-12-15, macOS (OSXUniversal), from a copy of the project: build succeeded,
0 errors, 245 MB. Info.plist: name Aeternal, version 0.1.0, icon PlayerIcon.icns.
Launched for 20 seconds: player log has no errors or exceptions. Not looked at
on screen, not played by hand, not notarised or signed. No Windows build made.

## Automated coverage (scripted playtest, development build)

The scripted driver plays the whole game and checks it as it goes: prologue,
guided fight, Shift lesson, all four regions and bosses, merchants, rests,
rewards, the defeat path, Chronus's page, the run summary, pause and settings,
save/continue, card forecasts against resolved effects, statuses and enemy
tactics. Latest result: see the newest `report-scripted-run*.md` in
`production/qa/evidence/`.

It does not cover: sound, how anything feels, real mouse input, other
resolutions than 1280x720, Windows, long sessions, memory or frame rate.

## Manual pass on the release build (per platform)

| Check | macOS | Windows |
|---|---|---|
| Fresh install, first launch, window title "Aeternal", icon shown | | |
| New Game → prologue → guided fight | | |
| Skip Prologue | | |
| Save and quit from the pause menu, then Continue | | |
| Old `Card Game` saves appear on first launch of the renamed build | | |
| Give up a run → Chronus page → new loop | | |
| Buy a Chronus bonus; still there after restart | | |
| Fullscreen on/off; setting kept after restart | | |
| 1280x720, 1920x1080, 2560x1440, an ultrawide and a 16:10 screen | | |
| Alt-tab / focus loss during an enemy turn | | |
| Mute, music and effects volume; boss theme on a boss; region themes | | |
| Screen shake Off/Low/Full and reduced flashes visibly differ | | |
| F-key / debug shortcuts do nothing | | |
| 60-minute session: no slowdown, memory steady | | |
| Player log free of errors and exceptions | | |
| Quit closes the application | | |
