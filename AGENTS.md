# AGENTS.md

Guidance for coding agents working with WinEnvEdit.

**See also:** [docs/xaml.md](docs/xaml.md), [docs/mvvm.md](docs/mvvm.md), [docs/deployment.md](docs/deployment.md),
[docs/aot.md](docs/aot.md) for WinUI, MVVM, deployment, and Native AOT patterns. For shipping:
[packaging/store/README.md](packaging/store/README.md) (Microsoft Store) and [packaging/README.md](packaging/README.md)
(Scoop, Chocolatey, WinGet).

> This app ships as self-contained Native AOT. Several common WinUI patterns fail **silently** under AOT
> (`x:Bind`/`x:Load` in templates, `DataTemplateSelector`, in-template event handlers, lists nested in a
> `DataTemplate`). Read [docs/aot.md](docs/aot.md) before touching `Resources/VariableTemplates.xaml` or adding
> bound/templated UI.

---

## Platform Detection

`<Platform>` is used throughout this document. Detect once per session:

```bash
./scripts/Platform.ps1   # prints "ARM64" or "x64" to stdout
```

---

## Commands

All build/test commands require `-p:Platform=<Platform>`.

**Develop** (prebuild, build, test, run):

```bash
./scripts/Prebuild.ps1
dprint fmt   # markdown, settings in dprint.json; CI runs dprint check
dotnet build WinEnvEdit.slnx -c Debug -p:Platform=<Platform>
dotnet test --solution WinEnvEdit.slnx -c Debug -p:Platform=<Platform>
WinEnvEdit/bin/<Platform>/Debug/net11.0-windows10.0.26100.0/WinEnvEdit.exe
```

**Release** (self-contained):

```bash
dotnet build WinEnvEdit.slnx -c Release -p:Platform=<Platform>
WinEnvEdit/bin/<Platform>/Release/net11.0-windows10.0.26100.0/win-<Platform>/WinEnvEdit.exe
```

**Scripts** (all in `scripts/`):

- `Platform.ps1` – Detects host platform (`ARM64` or `x64`)
- `Prebuild.ps1` – Formats code, generates icons, syncs versions. **Run before full builds or after changing VERSION**
- `Publish.ps1 -Platform <Platform>` – Builds MSI via WiX

---

## Project Structure

- **WinEnvEdit.Core** – Business logic library (no UI dependencies, fully testable)
- **WinEnvEdit** – WinUI 3 application (UI, ViewModels, integration)
- **WinEnvEdit.Tests** – Pure unit tests (xUnit, FluentAssertions, no mocks needed)
- **WinEnvEdit.Installer** – WiX MSI installer project

Solution: `WinEnvEdit.slnx`

---

## Workflows

**Pipeline:** `.github/workflows/pipeline.yaml`

| Job          | Runs on        | Condition                                                    |
| ------------ | -------------- | ------------------------------------------------------------ |
| **version**  | all pushes/PRs | Detects if `VERSION` has a new tag                           |
| **validate** | all pushes/PRs | Checks formatting, version sync, builds, tests               |
| **publish**  | release        | Builds MSI for all platforms (if version changed)            |
| **release**  | release        | Creates GitHub release with MSIs, ZIPs, and signed checksums |
| **package**  | stable release | Submits WinGet update PR via wingetcreate                    |

A release is a stable `VERSION` pushed to main, or a prerelease (`1.2.0-rc.1`) pushed to its `rc-<version>` branch.

**Publishing:** after a stable release the pipeline calls `store.yaml` (Microsoft Store) and `distribution.yaml` (Scoop,
Chocolatey). Both are gated by repository variables and environment secrets, and both can be dispatched manually against
an already published version. See [packaging/store/README.md](packaging/store/README.md).

Always run `Prebuild.ps1` locally and commit before pushing — the validate job fails if it produces uncommitted changes.

---

## Git Safety (CRITICAL)

- **NO AUTOMATIC COMMITS:** Only commit when explicitly asked
- Safe: `git status`, `git diff`, `git log`, `git fetch`
- Never without explicit request: `git push`, `git reset`, `git checkout -- <file>`, `git clean`

---

## Coding Rules (priority order)

1. **var**: Always use `var` for local variables (takes precedence over collection expressions)
2. **Naming**: camelCase fields (no underscore), PascalCase public members, no `Async` suffix
3. **Usings**: System → Third-party → Project (blank lines between groups), no fully qualified names
4. **Expressions**: `=>` for simple members, `[]` for collections when type is known
5. **Initialization**: Simple types inline, complex types/collections in constructors (see [docs/mvvm.md](docs/mvvm.md))
6. **Style**: 2-space indent, LF line endings, UTF-8 without BOM, K&R braces, trailing commas
7. **Tests**: Pure unit tests only (no registry, OS APIs, file system access)
8. **CLI-first**: All tasks must work without the Visual Studio IDE. Native AOT publishing still needs the MSVC build
   tools and a Windows SDK — see [packaging/README.md](packaging/README.md)

---

## Testing

- Pure unit tests only (no registry, OS APIs, file system)
- xUnit with FluentAssertions; no mocks needed (Core is pure code)
- Naming: `{Method}_{Scenario}_{Expected}`
- Use `EnvironmentVariableBuilder` for test data
- Coverage: Core >90%, ViewModels >80%, Validation 100%
