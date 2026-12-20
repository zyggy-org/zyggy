---
paths:
  - "**/*.cs"
  - "**/*.razor"
  - "**/*.csproj"
  - "Directory.Build.props"
  - ".editorconfig"
---
<!-- guideline: coding -->
# Coding in C#: how the code inside a file is written

How the C# of this repository is written, on current .NET and the C# that comes with it, whatever the architecture of its solution. The skills and agents find this file by its first line, `<!-- guideline: coding -->`, not by its name. It loads for the C# and Razor files and for the build files. The architecture of a solution is its architecture guideline's (in a solution of the `dotnet-scaffold` pack, `.claude/rules/architecture-dotnet-solution.md`), which says what it adds to a rule here; the order of the tests and which tests are worth writing are the testing guideline's.

The rules follow Microsoft's guidance on Microsoft Learn: the C# coding conventions, the C# identifier naming rules and conventions, the code-style and code-quality analyzers, the async, logging, options, EF Core and unit-testing best practices. One type per file (C-1) is the owner's own rule.

## How to use it

- **When writing code**: keep every rule below. Where the build checks a rule, the build says so before the slice gate is green; where no tool can, the builder (`build-slice`, `bugfix`, a port's `port-item`) keeps it.
- **When judging a diff**: report what breaks a rule, with the rule's number (C-6). The final review's `spec-reviewer` reads the rules whose **Enforced by** names the reviewers over the whole diff.

Each rule ends with **Enforced by**: what reports a break. "The build" means a build with the settings of § The build settings, which a solution of the `dotnet-scaffold` pack has from its first build; a repository without them has those rules checked by the reviewers until it copies the settings. The build reports a break only in a file it compiles: an incremental build recompiles a project only when one of its inputs is newer than its last output, and a settings file copied in keeps the date of the original (a copy on Windows, `Copy-Item` or `cp -p` does), so after `.editorconfig` is replaced that way the incremental build passes while a clean build fails. The check of these rules is therefore `dotnet build --no-incremental`: the feature gate builds that way by itself (`verify.mjs` adds `--no-incremental` to its `dotnet build`), the slice gate does not, and after a change of `.editorconfig` or `Directory.Build.props` run it by hand. "The format check" means `dotnet format --verify-no-changes`, run once per feature in the final review. A rule marked ⚠️ is a security rule: it is applied in full, and never weakened for convenience.

## The rules

### C-1: One type per file

- Every `*.cs` file under `src/`, outside `obj` and `bin`, declares at most one top-level type (class, interface, record, struct, enum or delegate), and the file is named after it: `<Type>.cs`, the name without its type parameters. Types that differ only in their type parameters (`ServiceResult<T>` and `ServiceResult`) share that file. A Razor component's code-behind `<Component>.razor.cs` counts as named after `<Component>`. Nested types stay inside their type. A file with no type (global usings) passes.
- In a repository whose sources are not under `src/`, `src/` reads as the folders that hold them.

**Enforced by**: the architecture tests, where the solution has them (in a solution of the `dotnet-scaffold` pack, its guideline's BR-19); otherwise the reviewers.

### C-2: Names

- PascalCase for namespaces, types, methods, properties, events and constants; camelCase for parameters and locals.
- An interface starts with `I`; a type parameter is `T` or starts with `T` (`TKey`); an attribute class ends in `Attribute`.
- A private instance field is `_camelCase`; a private static field, `static readonly` included, is `s_camelCase`; a constant is PascalCase, whatever its access.
- No other prefix (`m_`, Hungarian notation) and no abbreviation that is not in common use.
- A method that returns a task ends in `Async`, except a name the architecture fixes (the `dotnet-scaffold` solution's `Handle` and `Execute`), a test method, and a name a framework gives (a controller action, a Blazor lifecycle method).

**Enforced by**: the build (IDE1006 on the naming rules of § The build settings: the `I` prefix, PascalCase constants, `s_` and `_` fields) and the format check in the final review; the rest by the reviewers. Neither renames anything: `dotnet format` has no fix for IDE1006 (its naming fix does not support fix-all), so a wrong name is renamed by hand or with the IDE's rename.

### C-3: The style the build checks

- File-scoped namespaces; usings outside the namespace, `System` first, none unnecessary.
- The namespace is the project's root namespace followed by the folder path.
- Braces on every block; `int` and `string`, never `Int32` and `String`.
- No project file turns a setting of § The build settings off for itself.

**Enforced by**: the build (IDE0161, IDE0065, IDE0005, IDE0130, IDE0011, with `EnforceCodeStyleInBuild`) and the format check (`dotnet format --verify-no-changes`) in the final review. `int` over `Int32` (IDE0049) and `System` first in the usings by the format check only: the build does not report IDE0049, even with its severity set. A project file that turns a setting off by the reviewers.

### C-4: Null and the arguments of a public method

- Nullable reference types are on everywhere; no `#nullable disable`.
- The null-forgiving `!` only where the compiler cannot know a value is set, with a comment of one line why.
- A public method that may be called with null or empty input checks it first with the throw helpers: `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`, `ArgumentOutOfRangeException.ThrowIfNegative` and the like.

**Enforced by**: the build (the nullable warnings; CA1510, CA1512 and CA1513 for `ThrowIfNull`, the range helpers and `ObjectDisposedException.ThrowIf`); `ThrowIfNullOrEmpty` and `ThrowIfNullOrWhiteSpace` (the build does not report CA1511), `#nullable disable` and a `!` without its reason by the reviewers.

### C-5: Exceptions

- An exception is caught only by its own type, where the code can do something about it; anything else reaches the host's exception handler, which logs it and answers without its detail.
- No `catch (Exception)` and no bare `catch` outside the tests; never an empty catch; a rethrow is `throw;`.
- Exception: the loop of a hosted service that must keep running (`BackgroundService.ExecuteAsync`) may catch `Exception`, log it with the exception and go on to the next round; a reviewer recognises it by `[SuppressMessage("Design", "CA1031", Justification = "...")]` on `ExecuteAsync` itself, the catch inside its loop, a log call at Error level with the exception in that catch, and the stop not swallowed (`OperationCanceledException` on the stopping token caught first, ending the loop).
- An exception thrown on purpose is a specific type of the base library (`ArgumentException`, `InvalidOperationException`) or the project's own; never `Exception`, `SystemException` or `ApplicationException`.
- A failure the caller is expected to handle (not found, invalid input, a conflict) is returned as a result where the project has a result type, not thrown (in the `dotnet-scaffold` solution, `Either<Error, T>`).

**Enforced by**: the build (CA1031 in every `.cs` file outside the test projects, a Razor component's `.razor.cs` code-behind included; CA2200, CA2201). The build does not see a general catch with a `when` filter, nor one in the code block of a Razor component's `.razor` file (the analyzers skip the code Razor generates): those, a CA1031 suppression anywhere but a hosted service's `ExecuteAsync`, and where a failure is returned, by the reviewers.

### C-6: Async

- Async all the way: I/O is awaited.
- No `async void`, except an event handler a framework requires to be `void` (a Blazor event handler returns `Task`, so none there).
- No blocking wait on a task: no `.Result`, no `.Wait()`, no `.GetAwaiter().GetResult()`.
- A method that awaits takes a `CancellationToken` as its last parameter when its caller has one, and passes it to every call that takes one; a controller action takes the request's.
- No `ConfigureAwait(false)` in application code: ASP.NET Core and Blazor have no synchronization context, so it changes nothing there (CA2007 off). A class library meant for other applications awaits with `ConfigureAwait(false)`, with CA2007 on in that project.

**Enforced by**: the build (CA2016, the token passed on). `async void` and a blocking wait by the reviewers, on purpose: no threading analyzer package is added for them (the owner's decision of 2026-12-16).

### C-7: Logging

- A class logs through an injected `ILogger<T>`, with a constant message template whose named placeholders are PascalCase, never an interpolated string; a log method is a `[LoggerMessage]` partial method.
- No personal data, sign-in code, token or secret in a log line; a user is named by id.

**Enforced by**: the build (CA1848, CA2254, CA1727, CA1873); what a line holds by the reviewers.

### C-8: Types

- A class is `sealed` unless it is a base class on purpose.
- A DTO, a command and a value object are `sealed record`s, immutable once made; an entity changes only through its own methods.
- Dependencies come through the constructor, a primary constructor where the class does nothing else with them; no service locator (`IServiceProvider` passed in to resolve from) outside the hosts' registration code.

**Enforced by**: the reviewers.

### C-9: Configuration and secrets ⚠️

- A setting is read in the host's start-up code, or bound there to an options class (`AddOptions<T>().BindConfiguration(...)`, validated, with `ValidateOnStart`) that a class takes as `IOptions<T>`; no class outside the start-up code takes `IConfiguration`.
- No secret in code, in `appsettings*.json` or in any tracked file: in development it is a user secret or an environment variable, once deployed a setting of the host or a Key Vault reference.
- A missing required secret stops the host at start outside Development.

**Enforced by**: the reviewers and, when a slice is ⚠️, `security-review` in the final review; in a `dotnet-scaffold` solution also its architecture test over the root for credential-named files.

### C-10: Data access with EF Core

- A read that changes nothing does not track (`AsNoTracking`, or a context that never tracks) and projects to what it returns with `Select`; no lazy loading.
- No query inside a loop over rows: what belongs together is read in one query (a projection or an `Include`).
- Every database call is async and takes the cancellation token (C-6).
- SQL in code is parameterised: `FromSql` or `ExecuteSql` with an interpolated string, never a string built by concatenation and never `FromSqlRaw` or `ExecuteSqlRaw` with input in it.

**Enforced by**: the build (EF Core's EF1002, an interpolated string handed to a raw SQL method); the rest by the reviewers.

### C-11: Test names and arrange, act, assert

- A test is named for the behavior and the outcome it proves, so that its name reads as a sentence (`Adding_a_sample_with_a_short_name_is_invalid`); underscores are allowed in a test's name (CA1707 off for the test projects), and it carries the id of the criterion it proves.
- A test reads in three parts, arrange, act, assert, in that order, with one act.
- No logic in a test: no `if`, loop or `switch` (the testing guideline's T-7); a second case is a second test or a data row.
- A value with a meaning has a name (a constant or a well-named local), never a bare literal whose role the reader must guess.

**Enforced by**: the reviewers (the testing guideline's T-7 for the logic).

## The build settings

What a repository's root `.editorconfig` and `Directory.Build.props` hold so that the build checks the rules above. A solution of the `dotnet-scaffold` pack has them from its first build; any other repository copies them as § Adopting them in an existing code base says, then runs `dotnet build --no-incremental` and fixes what it reports. `dotnet format <solution> --exclude-diagnostics IDE0130` fixes the unnecessary usings, the order of the usings, file-scoped namespaces and braces; it renames nothing (IDE1006) and moves no namespace (IDE0130): those are fixed by hand or with the IDE, and so is `Int32` for `int` (IDE0049) where it is left (on the same file it changed it in one run and not in another). Without `--exclude-diagnostics IDE0130`, `dotnet format` stops with "Changing document properties is not supported" and fixes nothing as long as one namespace does not match its folder.

`Directory.Build.props`:

```xml
<Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings>
<AnalysisLevel>latest-recommended</AnalysisLevel>
<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
<GenerateDocumentationFile>true</GenerateDocumentationFile>
<NoWarn>$(NoWarn);CS1591</NoWarn>
```

The documentation file lets the build report IDE0005 (without it the SDK warns `EnableGenerateDocumentationFile` and reports none). The .NET 10 SDK reports IDE0130 with these settings alone; no `CompilerVisibleProperty` is needed.

`.editorconfig`, under `[*.cs]`:

```ini
csharp_style_namespace_declarations = file_scoped:warning
csharp_using_directive_placement = outside_namespace:warning
dotnet_sort_system_directives_first = true
dotnet_diagnostic.IDE0005.severity = warning
dotnet_style_namespace_match_folder = true
dotnet_diagnostic.IDE0130.severity = warning
csharp_prefer_braces = true:warning
dotnet_style_predefined_type_for_locals_parameters_members = true:warning
dotnet_style_predefined_type_for_member_access = true:warning
dotnet_diagnostic.CA1031.severity = warning
dotnet_diagnostic.CA2201.severity = warning
dotnet_diagnostic.CA2007.severity = none
dotnet_diagnostic.IDE1006.severity = warning

dotnet_naming_rule.interfaces_start_with_i.severity = warning
dotnet_naming_rule.interfaces_start_with_i.symbols = interfaces
dotnet_naming_rule.interfaces_start_with_i.style = starts_with_i
dotnet_naming_symbols.interfaces.applicable_kinds = interface
dotnet_naming_style.starts_with_i.required_prefix = I
dotnet_naming_style.starts_with_i.capitalization = pascal_case

dotnet_naming_rule.constants_are_pascal_case.severity = warning
dotnet_naming_rule.constants_are_pascal_case.symbols = constant_fields
dotnet_naming_rule.constants_are_pascal_case.style = pascal_case
dotnet_naming_symbols.constant_fields.applicable_kinds = field
dotnet_naming_symbols.constant_fields.applicable_accessibilities = *
dotnet_naming_symbols.constant_fields.required_modifiers = const
dotnet_naming_style.pascal_case.capitalization = pascal_case

dotnet_naming_rule.private_static_fields_are_s_camel_case.severity = warning
dotnet_naming_rule.private_static_fields_are_s_camel_case.symbols = private_static_fields
dotnet_naming_rule.private_static_fields_are_s_camel_case.style = s_camel_case
dotnet_naming_symbols.private_static_fields.applicable_kinds = field
dotnet_naming_symbols.private_static_fields.applicable_accessibilities = private
dotnet_naming_symbols.private_static_fields.required_modifiers = static
dotnet_naming_style.s_camel_case.required_prefix = s_
dotnet_naming_style.s_camel_case.capitalization = camel_case

dotnet_naming_rule.private_fields_are_underscore_camel_case.severity = warning
dotnet_naming_rule.private_fields_are_underscore_camel_case.symbols = private_fields
dotnet_naming_rule.private_fields_are_underscore_camel_case.style = underscore_camel_case
dotnet_naming_symbols.private_fields.applicable_kinds = field
dotnet_naming_symbols.private_fields.applicable_accessibilities = private
dotnet_naming_style.underscore_camel_case.required_prefix = _
dotnet_naming_style.underscore_camel_case.capitalization = camel_case
```

IDE1006 makes the build report a break of any naming rule; a constant is matched before the static fields, since a `const` is also static. The test projects (`[src/Test/**.cs]`) set `dotnet_diagnostic.CA1707.severity = none` and `dotnet_diagnostic.CA1031.severity = none`. A class library meant for other applications sets `dotnet_diagnostic.CA2007.severity = warning` for itself (C-6).

### Adopting them in an existing code base

An existing code base that copies these settings gets every break at once: on a code base of about 300 files that meant hundreds of field names (IDE1006) and many files with more than one type (C-1). Adopt them in a clean-up of their own, on a branch of their own, never in the middle of other work, and count first:

- the build's findings by rule, each counted once (the SDK lists each finding twice, and with warnings as errors a failing project hides the findings of the projects that depend on it, so the count builds with warnings as warnings): in PowerShell `dotnet build <solution> --no-incremental -nologo -v q -p:TreatWarningsAsErrors=false | Select-String 'warning IDE1006' | ForEach-Object Line | Sort-Object -Unique | Measure-Object`, in bash `dotnet build <solution> --no-incremental -nologo -v q -p:TreatWarningsAsErrors=false | grep 'warning IDE1006' | sort -u | wc -l`; the same with IDE0130, IDE0005, CA1031 or any other id;
- the files with more than one type: the kit has no counting command for C-1 yet; its architecture test, where the solution has it, lists them, and otherwise the reviewers find them.

Then `dotnet format <solution> --exclude-diagnostics IDE0130` for what it can fix, the names, the namespaces and `Int32` by hand or with the IDE, and `dotnet build --no-incremental` until it is clean.

## Anti-patterns

| Never | Because |
|---|---|
| More than one top-level type in a file, or a file not named after its type | A type is found by its name, and a grouped file teaches grouping (C-1) |
| A private field without its prefix, or `m_` and Hungarian names | The names no longer say what is a field and what is static (C-2) |
| `catch (Exception)` that logs and goes on outside a hosted service's loop, or an empty catch | The fault is hidden and the caller gets a wrong answer that looks right (C-5) |
| `async void`, `.Result` or `.Wait()` on a task; a cancellation token taken and not passed on | An exception ends the process, a thread is blocked, and a cancelled request keeps the database busy (C-6) |
| A log message built by string interpolation | The values are formatted even when the level is off, and the log loses its named fields (C-7) |
| A secret in `appsettings.json`, in code or in a test host's settings | It is in every clone and every build output (C-9) |
| A query in a loop over rows; a tracked read; SQL built by concatenation | One query becomes a thousand, a read pays for change tracking, and input becomes SQL (C-10) |
| A test with an `if` or a loop, or two acts | It can pass for the wrong reason, and its name no longer says what failed (C-11) |
