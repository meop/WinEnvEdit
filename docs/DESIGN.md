# Design

What the code does not say on its own: the invariants, the flows, the decisions and what they were chosen over, the
limits, and where it is headed. Change this file in the commit that changes the design. Detail on WinUI, AOT and
deployment lives in the topic docs ([xaml.md](xaml.md), [mvvm.md](mvvm.md), [aot.md](aot.md),
[deployment.md](deployment.md), [upstream.md](upstream.md)); this file links them and does not repeat them.

## Purpose and scope

WinEnvEdit edits the Windows environment variables kept in the registry: User (`HKCU\Environment`) and System
(`HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment`). It is a single-window, unpackaged desktop app for
Windows 11 (minimum build 22000) on x64 and ARM64. It stays Windows-only. The UI never runs elevated: only a System save
asks for UAC, and only for the moment of the write.

Volatile variables (`HKU\<sid>\Volatile Environment`, and process variables found in neither registry key, shown as
System) are listed read-only. They are hidden by default and are never saved, exported, snapshotted or overwritten.

The README has why WinUI 3 was chosen over the other frameworks, and why the elevation prompt comes at save time rather
than at launch.

## Layers

`WinEnvEdit.Core` holds the logic and has no WinUI or resource dependency, so it is unit-tested without mocks. That is
why validator messages in Core are English only, while everything the app shows goes through `Localize`. `WinEnvEdit`
holds the view models, the XAML and the code that has to touch WinUI. The view models do their own filtering and
management inline; a parallel set of Core services for that was removed because the app never wired it in.

## Editing model

- The registry is read once into `EnvironmentVariableModel`s. A variable is identified by scope plus name, compared
  case-insensitively.
- `IsAdded` and `IsRemoved` are pending state. A removed variable stays in its pane's list, hidden, until a save deletes
  it; re-adding the same name restores that entry in place, so a delete followed by an add is not a change.
- The snapshot is the non-volatile, non-removed state at the last load or save. A variable is changed when it is absent
  from the snapshot, added, or differs in name, data or type. A snapshot entry missing from the current state is a
  pending delete. The Save button, the changed set and the confirmation text all come from this one comparison.
- The path-list view is tied to the registry type, not to the data: a variable is a path list exactly when it is
  `REG_EXPAND_SZ`, and Toggle Type is what turns it on and off. The data string is the source of truth. The rows are
  derived from it by splitting on `;`, and edited rows are joined back. Flags (`isParsing`, `isSyncingFromPaths`,
  `isReordering`) stop the two directions from feeding each other.
- A mutation that touches several variables (import, Paste All, a move between panes) runs inside `RunBatch`, so it is
  one dirty check and one undo step.

## Undo and redo

History stores deltas, not whole states, to a depth of 50. Removed variables count as absent when deltas are computed.
Edits to one variable coalesce into a single step until something closes the run: focus leaving a text field, a save, an
undo or a redo. A drag reorder of path rows is a Remove plus an Insert, and `BeginPathReorder`/`EndPathReorder` fold
them into one step, since syncing after the Remove would record the path as missing.

Restoring a state (undo, redo, refresh, import) reconciles the existing view models in place, including a type flip,
which keeps their expanded state and their path lists. Rebuilding the panes instead flickers, bounces the scroll
position and loses what is expanded. A save does not clear the history; it pushes the saved state and closes the
coalescing run.

## Save

1. The changed set is computed against the snapshot and the user confirms. `IsBusy` then blocks every other command and
   the window input until the save ends.
2. User changes are written in-process to `HKCU`. Each variable is deleted and then set, so a change between `REG_SZ`
   and `REG_EXPAND_SZ` takes effect.
3. System changes are serialized to a temp file. The app starts a second copy of its own exe with `runas` and
   `--apply-system <file>` through `ShellExecuteExW`, hidden. `Program.Main` handles that argument before any UI exists,
   writes `HKLM` and exits; a nonzero exit code is a failed save. The temp file is removed either way.
4. `WM_SETTINGCHANGE` is broadcast from a background task and not awaited, because other windows can take seconds to
   answer.

A failed or refused System save leaves the User part written and everything still pending, so the next save repeats it
without harm. On success the snapshot is retaken and added/removed flags are cleared.

## Import and export

Export and import use TOML with `[[System]]` and `[[User]]` arrays of entries with lowercase `name`, `data` and `type`
keys; `type` is the `RegistryValueKind` name. Volatile and removed variables are not exported. Import replaces the whole
editable environment: the variables in the file become the state, anything absent from it becomes a pending delete, and
nothing is written until Save. The file is read and written through a typed DTO and a source-generated Tomlyn context,
which is what keeps it safe under Native AOT.

## The window

The window's place is written to `%LOCALAPPDATA%\WinEnvEdit\window.txt` when it closes or Windows ends the session, not
as it moves, so a crash or a forced end leaves the one before. It is Windows' own window placement:
`GetWindowPlacement`'s restored rectangle, in workspace pixels, and whether the window was maximized, so a window closed
maximized or minimized keeps the place it had before. At start it is set with `SetWindowPlacement` while the window is
hidden, twice, since the first call can move it to a monitor of another DPI, which rescales it, and the window is
maximized before it is shown if it was. Windows moves a place on no monitor now back onto one; a place partly off its
monitor is then moved wholly onto that monitor's work area, shrunk to fit but never below 1280x720, with the frame's
invisible resize border allowed past it on the sides and bottom so a window at an edge stays where it was. With no place
kept, the window opens centered on the primary monitor at the largest of 1920x1080, 1600x900 and 1280x720 that fits in
80% of its work area.

A snapped window comes back at its size from before the snap: the placement keeps that one, and taking the snapped
rectangle instead needs the window's invisible borders and each monitor's taskbar worked out by hand, which Windows'
placement does itself.

## Decisions and the alternatives dropped

- **Self-contained Native AOT.** Chosen so there is no runtime to install, which is also why the WinGet manifest has no
  dependencies. It costs a build where several WinUI features fail silently ([aot.md](aot.md)). The framework-dependent
  build (about 10 MB MSI, needs the .NET and Windows App runtimes) stays documented in [deployment.md](deployment.md) as
  a fallback, not as a shipped mode. Trimming without the CsWinRT optimizer fails with WinUI, which is why deployment.md
  rejects trimming outside the AOT build.
- **Root the app assemblies instead of annotating types.** Source generators cover static bindings, not types reached
  only through XAML. Removing the root builds with no trim warning and breaks the path list at run time. Per-type
  annotations were rejected because every new converter would be a silent breakage; the two app assemblies are small
  next to the native WinUI runtime.
- **One visibility-gated card template, not a `DataTemplateSelector`.** A selector-applied template gets no codegen
  under AOT. The path rows are a `ListView` created in code and fed by an attached property, since a list declared in a
  template never produces containers ([aot.md](aot.md) has the failed attempts in order). This is the part to delete
  first when WinUI closes the gap.
- **Self-elevated relaunch instead of a PowerShell script.** The first design wrote System variables through an elevated
  PowerShell; the AOT release replaced it with the app relaunching itself, which is faster and needs no PowerShell. The
  reason for `ShellExecuteExW` over `Process.Start` is in [deployment.md](deployment.md).
- **MSI and portable ZIP as the GitHub release, MSIX only for the Store.** An unsigned MSIX needs Developer Mode, and
  signing costs money, so MSI plus WinGet is the practical open-source route. The Store MSIX bundle is unsigned in the
  pipeline and signed by Microsoft after certification. It declares `unvirtualizedResources` so `HKCU\Environment`
  writes are not virtualized.
- **Component SDK packages, not the `Microsoft.WindowsAppSDK` metapackage.** The metapackage drags in the Windows ML
  libraries (about 40 MB) with no supported way to strip them.
- **Prune the publish folder by switches, then a delete target.** The AOT symbols are stopped at the source because the
  SDK copies them after any post-publish delete. What the target deletes, and which deletion can break the app (the
  `.winmd` files), is in [aot.md](aot.md).
- **Strings in `.resw` through the MRT Core `ResourceLoader`.** The UWP loader needs package identity, and `x:Uid` is
  one of the features that fail silently under AOT, so XAML uses a `Localize` markup extension. English only so far; a
  language is a new `Strings/<lang>/Resources.resw`, and the `.mui` pruning keeps only `en-us`.
- **Version in one file.** `VERSION` holds the full semver. Numeric versions (assembly, manifests, MSI) cannot carry a
  prerelease suffix, so `Prebuild.ps1` writes the numeric part into the manifests and `InformationalVersion` keeps the
  full string, which About displays. Because an MSI for `1.1.1-rc.1` and `1.1.1` both read `1.1.1`, the installer allows
  same-version upgrades; otherwise the final install sits beside the RC.
- **Tests run on x64 and ARM64.** Releases ship both, so CI tests both before it publishes.

## Release and distribution

A version without a tag is released by CI: a stable one from `main`, a prerelease only from its `rc-<version>` branch. A
release builds an MSI and a ZIP for each architecture and signs the checksums. A stable release also opens the WinGet
update PR and calls the Store and distribution workflows; a prerelease does none of those. Each architecture is one job
that tests, and on a release builds and packages, so a runner is reserved once for both. A failed release or publish job
can be rerun: the tag, the Chocolatey push and the WinGet PR are each skipped when the first run made them, and the
Store refuses a second submission while one is pending. "Re-run all jobs" releases again only while the tag on this
commit has no GitHub release; after that, the failed jobs are rerun. The per-channel state, what was never exercised and
the Store setup are in [packaging/README.md](../packaging/README.md) and
[packaging/store/README.md](../packaging/store/README.md); this file does not track them.

## Limits

- Under AOT, `x:Bind`, `x:Load`, in-template events and nested declared lists do nothing; the list is in
  [aot.md](aot.md). A platform change can break any of the workarounds silently, so a Windows App SDK bump is verified
  in the running AOT build, not only in the build.
- The collection-expression CCW problem (CsWinRT #2475) is closed upstream as expected and only works in CsWinRT 3.0, so
  WinRT calls that take a list pass an explicit `new List<T>` or an array. Tomlyn's public-constructor request was
  declined. [upstream.md](upstream.md) keeps the filed and resolved record.
- Tests cover Core only; the test project does not reference the app, so view models and XAML are checked by running the
  app.
- Every System save is a UAC prompt, and System variables cannot be saved without it.
- Chocolatey is awaiting moderation, and the ARM64 runtime, cross-version upgrades and a clean-machine install are not
  tested ([packaging/README.md](../packaging/README.md)).

## Where it is headed

Retire workarounds as the platform closes the gaps they cover, starting with the code-hosted path list; the ranked list
of keepers and workarounds is in [aot.md](aot.md). Revisit the CCW workaround when the Windows App SDK ships CsWinRT
3.0. Add languages through `.resw` files.
