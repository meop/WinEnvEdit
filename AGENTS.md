# AGENTS.md

WinEnvEdit is a WinUI 3 Windows environment-variable editor, shipped self-contained Native AOT. Build and test need
Windows; every project targets `net10.0-windows10.0.26100.0`.

Read [docs/DESIGN.md](docs/DESIGN.md) before changing save, undo, the dirty snapshot, import/export, the path list, or
the release and version flow. It links the topic docs: [docs/aot.md](docs/aot.md) (read before touching
`Resources/VariableTemplates.xaml` or adding bound or templated UI), [docs/xaml.md](docs/xaml.md),
[docs/mvvm.md](docs/mvvm.md), [docs/deployment.md](docs/deployment.md) and [docs/upstream.md](docs/upstream.md)
(workarounds filed upstream; check it after a Windows App SDK or CsWinRT bump). For distribution:
[packaging/README.md](packaging/README.md) (Scoop, Chocolatey, WinGet, local build prerequisites) and
[packaging/store/README.md](packaging/store/README.md) (Microsoft Store).

`docs/index.html`, `privacy.html`, `support.html`, `site.css` and `images/` are the project's website, not agent docs.

## Commands

`<Platform>` is `ARM64` or `x64`; detect it once with `./scripts/Platform.ps1`. Every build and test command takes
`-p:Platform=<Platform>`.

```bash
./scripts/Prebuild.ps1
dprint fmt   # markdown, settings in dprint.json; CI runs dprint check
dotnet build WinEnvEdit.slnx -c Debug -p:Platform=<Platform>
dotnet test WinEnvEdit.slnx -c Debug -p:Platform=<Platform>
WinEnvEdit/bin/<Platform>/Debug/net10.0-windows10.0.26100.0/WinEnvEdit.exe
```

Release (self-contained):

```bash
dotnet build WinEnvEdit.slnx -c Release -p:Platform=<Platform>
WinEnvEdit/bin/<Platform>/Release/net10.0-windows10.0.26100.0/win-<Platform>/WinEnvEdit.exe
```

- `./scripts/Prebuild.ps1` first fails on any unresolved IDE style or analyzer hint (`dotnet format ... --severity
  info`), then formats code and XAML, generates icons from `scripts/App.png`, and syncs `VERSION` into `App.manifest`
  and `Package.appxmanifest`. Run it before a full build and after changing `VERSION`. The validate job fails if it
  leaves uncommitted changes, so commit what it produces before pushing.
- `./scripts/Publish.ps1 -Platform <Platform> -Runtime <win-arm64|win-x64>` builds the MSI with WiX; CI also fails if it
  leaves changes.
- Everything works from the CLI without the Visual Studio IDE. Native AOT publishing still needs the MSVC build tools
  and a Windows SDK; see [packaging/README.md](packaging/README.md).

## Publishing

Releases follow the `git` skill: the version bump goes in the commit with the change, CI tags and publishes a version
that has no tag yet, a stable version from `main` and a pre-release version only from its `rc-<version>` branch.

The version lives in `VERSION`; do not hand-edit the versions in the manifests. A release ships an MSI and a ZIP for x64
and ARM64 with signed checksums; a stable release also opens the WinGet PR and calls `store.yaml` (Microsoft Store) and
`distribution.yaml` (Scoop, Chocolatey). The pipeline skips WinGet, the Store and distribution for a pre-release. The
Store and distribution workflows are gated by repository variables and environment secrets, and can be dispatched by
hand against a published version ([packaging/store/README.md](packaging/store/README.md)).

## Coding rules (priority order)

1. `var` for every local; it wins over collection expressions.
2. camelCase fields without an underscore, PascalCase public members, no `Async` suffix.
3. System, then third-party, then project usings, a blank line between groups; no fully qualified names.
4. `=>` for simple members, `[]` for collections when the type is known.
5. Simple types initialize inline; collections and anything with `[NotifyPropertyChangedFor]` dependencies initialize in
   the constructor ([docs/mvvm.md](docs/mvvm.md)).

Layout, braces, line endings and trailing commas come from `.editorconfig` and Prebuild.

## Where the code misleads

- Under AOT, `x:Bind` or `x:Load` in a template, `DataTemplateSelector`, in-template `Loaded` or `DataContextChanged`
  handlers, a list declared inside a `DataTemplate`, `x:Uid`, and a code-set `{Binding}` on `ItemsSource` all do nothing
  and raise no error. A `[GeneratedBindableCustomProperty]` view model cannot use `[RelayCommand]` (build error
  `MVVMTK0046`), so `VariableViewModel` declares its commands by hand. [docs/aot.md](docs/aot.md) has the list and the
  fixes.
- The path rows are a `ListView` created in code by `VariableTemplates`, not XAML. The sections on
  `DataTemplateSelector` and Style-setter context menus in [docs/xaml.md](docs/xaml.md) describe the JIT build and do
  not apply.
- A collection expression passed to a WinRT API that takes `IList<T>` throws at run time; use `new List<T>` or an array
  (`DialogService`, `DialogHelper`).
- `Program.Main` is hand-written (`DISABLE_XAML_GENERATED_MAIN`) because the exe also runs as the elevated
  `--apply-system` writer; startup code goes after that branch.
- A variable is a path list when it is `REG_EXPAND_SZ`, not when its value contains `;`.
- After changing `TrimPublishOutput` in `WinEnvEdit.csproj`, smoke-test every dialog, file picker and the path list in a
  published build; deleting `.winmd` files can break activation silently.
- WinUI strings come from `Strings/en-US/Resources.resw` through `Localize`; the Core validator messages stay English.
- The repository is public: keep credentials, account identifiers and dated status out of docs.

## Tests

- Pure unit tests only: no registry, OS APIs or file system. xUnit and FluentAssertions, no mocks.
- Name tests `{Method}_{Scenario}_{Expected}`; build test data with `EnvironmentVariableBuilder`.
- Coverage targets: Core above 90%, validation 100%. The test project references Core only, so view models are not
  covered.
- The markdown check is `dprint check`; CI runs it on Linux.
