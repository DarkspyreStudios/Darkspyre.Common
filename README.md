# Darkspyre.Common

Shared libraries for Darkspyre applications. Each library is its own project and DLL under `src/`, with its tests under
`tests/`. This file is the design record: one section per library.

Consumers build these libraries from source. A consuming repository sets `DarkspyreCommonSourceRoot` to a
Darkspyre.Common checkout and imports `eng/SourceReferences.targets` from its `Directory.Build.targets`; each
`Darkspyre.Common.*`, `Darkspyre.Agent.Common.UI` and `Darkspyre.Mobile.*` `PackageReference` then becomes a
`ProjectReference` with its asset metadata kept. No package is published.

Licensed under the [MIT License](LICENSE.md). Copyright (c) 2026 Darkspyre Studios, LLC. Contributions are subject to
the Contributor Assignment Agreement in [CONTRIBUTING.md](CONTRIBUTING.md). Third-party material carries its own notices
in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

`Darkspyre.Common.slnx` builds every library except `Darkspyre.Mobile.Maui`, on macOS, Linux and Windows, from this
repository alone. `Darkspyre.Mobile.slnx` builds `Darkspyre.Mobile.Maui`; it needs the .NET MAUI iOS workload and the
sibling `oauth-broker` and `SecureStore` worktrees, which only that project imports. Missing source fails its build.

## Darkspyre.Common.Git

Git operations over the installed `git` executable. The library supports Git 2.34 or newer and uses no Git feature newer
than 2.34: each Git action has one implementation, with no branching on the Git version.

### Starting it

```csharp
GitCapabilities git = await GitVersion.ReadAsync(new SystemGitProcessLauncher(), workingDirectory, cancellationToken);
if (!git.IsAvailable) throw new NotSupportedException(git.Diagnostic);
GitRepositoryLocks locks = new(); // one per process
GitClient client = new(new SystemGitProcessLauncher(), UnrestrictedGitPathPolicy.Instance, locks);
GitRepositorySnapshot? snapshot = await client.InspectAsync(directory, cancellationToken);
```

`GitClient` checks no version. A consumer reads `GitVersion` once before its first call; an older Git fails per command.
Its optional `readPolicy` argument defaults to `GitReadPolicy.Configured`. Search passes `GitReadPolicy.LocalOnly`:
all read commands, including the persistent blob process, receive an empty `GIT_ALLOW_PROTOCOL` transport allowlist.
They cannot fetch from network, file or helper transports, even when repository configuration allows them.
This process-local policy changes no Git configuration and does not change explicit mutation operations.
The setting is supported by [Git 2.34](https://git-scm.com/docs/git/2.34.0#Documentation/git.txt-codeGITALLOWPROTOCOLcode).

### Command lines

`GitCommandLine.RunAsync` runs `GitCommandLineRequest.Arguments` exactly as given, with no added option, path check,
repository lock or version check. The caller confines the working directory and every folder in the arguments.
It starts a `Change` child through the supplied launcher and returns `GitCommandLineResult` with the exit, both output
channels, timeout state and every byte read, including bytes dropped at the output bound.

Its environment derives from the library's one environment list. It clears ambient repository overrides and
`GIT_CONFIG_PARAMETERS`, inherits `GIT_OPTIONAL_LOCKS` and `LC_ALL`, clears `GIT_EDITOR` and `GIT_SEQUENCE_EDITOR`,
and sets `GIT_TERMINAL_PROMPT=0`. Environment config supplies `core.editor=false`; a caller's `-c core.editor=...`
still wins. Standard input is closed. A command that needs an editor or credential prompt fails without waiting.
The command-line and client entries share `GitCommands.StartAndCaptureAsync` for start, disposal and capture.

Every variant of that list names the home directory of the account the process runs as, so each Git child reads that
account's own global configuration and SSH settings whatever environment block the process was started with. `HOME`
names the account's profile folder, read from the account rather than its environment, and a home rooted at a drive
letter also names `HOMEDRIVE` and `HOMEPATH`. Git for Windows prefers those two over `USERPROFILE`, and a Windows
service's block can name another folder in them, which would leave a service's Git reading no global configuration at
all; Git's own shell and ssh recompute the home from the same two, so all three agree.

There are two kinds of entry into that one capture path:

| Entry | Caller | Adds | Environment | Bound and timeout |
| --- | --- | --- | --- | --- |
| `GitCommands.RunAsync`, `RunReadAsync`, `RunSequenceAsync` | Every `GitClient` operation | `--no-pager -c core.fsmonitor=false`, and the read options for reads | The library environment, or its read or sequence variant | As each operation sets them; the configured commands set neither |
| `GitCommands.RunCommandLineAsync` | `GitCommandLine.RunAsync` only | Nothing | The command-line environment | The caller's |

The `GitClient` operations check paths through the path policy, take the repository gate and classify failures into
`GitFailure` values with library-written messages; the command-line entry does none of these.

### Seams

- `IGitProcessLauncher` starts every Git child. `GitProcessStart` carries the arguments, working directory, environment
  entries (a null value removes the entry) and `GitProcessKind`. A `Read` child's output can name files the caller may
  not see, so a launcher keeps no copy of it; a `Change` child's output may be kept. `SystemGitProcessLauncher` starts
  `git` from PATH with `System.Diagnostics.Process`. Its stop request and forced stop both kill the child only; a
  descendant exits when its pipes to the child close.
- `IGitPathPolicy` is the caller's view of the file system. The library asks it before any Git child starts for a
  caller's directory (`GetReadAccessAsync`, then it locates the working tree in `Resolve(directory)`), before every
  change (`RequireWriteAsync`), and for each path a read returns; a path it refuses is left out of the result.
  `GetCloneWorkingDirectoryAsync` names the existing directory `git clone` runs in. `UnrestrictedGitPathPolicy`
  permits every path, resolves links in every component with `FileSystemInfo.ResolveLinkTarget`, does not fold letter
  case, and runs a clone in the nearest existing ancestor of the destination.
- `GitRepositoryLocks` serializes changes per Git common directory. The key is the path as given, so every caller passes
  a path resolved through the path policy. One instance is shared by every client of a process.

### Behaviour

- Every Git run captures through one internal path, `GitCapture`: it writes the input and closes standard input, drains
  both output channels together, applies an optional output bound across both channels (output past the bound is read
  and dropped), reports every byte read across both channels, and on a timeout requests a stop, then forces it after
  5 seconds.
- Reads run with `--no-replace-objects --no-optional-locks`, `GIT_NO_REPLACE_OBJECTS=1`, and every inherited trace,
  namespace and `GIT_CONFIG_*` variable cleared.
- Object existence replaces lazy-fetch suppression. A blob reader reads once whether the repository is a partial clone
  (`extensions.partialclone`, or a `remote.<name>.promisor` that Git reads as true). Only then does each blob read first
  run `git rev-list --objects --no-object-names --no-walk --ignore-missing --missing=print`. A missing object throws
  `GitReadException` with `GitReadFailure.ObjectMissing` and nothing is fetched. Other reads (tree listings, diffs,
  history, patch IDs) run no existence check and can fetch in a partial clone under `Configured`, as plain Git does.
  `LocalOnly` prevents those transports; failed reads and content-read diagnostics report unavailable local content,
  never a complete empty tree. Existing object-existence checks still apply to blobs.
- A file read lists the entry with `ls-tree` without `-l`; the byte limit is checked from the `cat-file --batch` header
  before the body is read.
- A commit runs `git add` on the named paths present in the worktree, so new files are known to Git, then
  `commit --only` on every named path. A named path absent from the worktree is committed as its deletion, also when
  that deletion is already staged. Other staged entries stay staged.
- `CommitStagedAsync` commits the index as it is with `commit --no-edit -m`; it runs no `add` and no `--only`, so a
  working edit made after staging stays pending. A detached HEAD throws `StaleState`; a refused commit throws
  `CommandFailed`. `UnstageAsync` runs `restore --staged --source=HEAD` on the named paths, or, on a branch with no
  commits, `update-index --force-remove`, which keeps the working file even when its bytes differ from the staged ones.
- `ReadFileAtIndexAsync` lists the path with `ls-files --stage -z` and reads its stage-zero blob through the blob reader,
  with the same header byte check as a commit read. A path with only conflict stages throws `NotClean`; a path the
  index does not hold returns `Present` false.
- `ReadIgnoredAsync` sends the requested paths NUL-separated on the standard input of one `check-ignore -z --stdin`:
  the ignored ones come back in request order, a tracked path is never reported, and an empty request runs no Git.
- `ReadBranchesAsync` lists `refs/heads/` and `refs/remotes/origin/` with one `for-each-ref`: each branch's commit, a
  local branch's upstream and the worktree it is checked out in. Symbolic refs such as `origin/HEAD` are left out, and
  a worktree the path policy refuses is reported as null.
- `CheckoutAsync` takes a full ref from that list and never forces, resets or cleans. A local branch runs
  `switch --no-guess`. An origin branch switches to the local branch of the same name when it tracks that ref, refuses
  with `BranchExists` when it tracks another, and otherwise runs `switch --create <name> --track <ref>`. An operation in
  progress throws `StaleState`; a local branch checked out in another worktree throws `BranchCheckedOut` before Git runs;
  Git's "would be overwritten by checkout" refusal throws `NotClean`.
- `ReadFileHistoryAsync` resolves the revision once and runs `log --follow --find-renames --name-status -z` for
  `Skip + Limit + 1` commits from the start, because `--follow` cannot skip and still follow renames. Each version names
  the file's path in that commit; the history ends before the first path the path policy refuses.
- `ReadCommitMessageAsync` resolves the commit and runs `show -s --format=%B`: the commit's full message, subject, blank
  line and body as Git stores it, without the trailing line break. A commit that does not resolve throws
  `RevisionNotFound`.
- `FetchConfiguredAsync`, `PullConfiguredAsync` (`pull --no-edit`), `PushConfiguredAsync` (`push --porcelain`) and
  `ResolveConflictAsync` (`mergetool --gui --no-prompt`) live in the internal `GitConfiguredCommands`. They run under
  the repository gate through `GitCommands.RunAsync` with no timeout, so Git's remotes, refspecs, upstreams, pull policy,
  credential helpers and merge tool configuration apply. Each returns a `GitCommandResult`: `Completed` for exit 0;
  `Failed` with a `GitFailure` for another exit; `Unknown` after a cancellation or a lost process, never retried. A
  porcelain `!` line is `RemoteRejected`; Git's fixed English text classifies `AuthenticationFailed` ("Authentication
  failed", "could not read Username"), `NoUpstream` ("has no upstream branch", "There is no tracking information") and
  a merge tool that cannot start ("is not available as"); anything else is `CommandFailed` with the exit code and Git's
  reason. Resolve first requires the path to be unmerged and `merge.guitool` or `merge.tool` to be set, and otherwise
  returns `MergeToolUnavailable` without starting anything. A classified failure's diagnostic is the library's sentence.
- A failure the library cannot handle bubbles up with Git's own reason and is never hidden. A Git exit the library does
  not classify throws `IOException`, or `GitOperationException` with `CommandFailed` after Git may have changed the
  repository, or returns a `CommandFailed` diagnostic. Each message names the exit code and carries up to three of the
  `fatal:` and `error:` lines Git wrote to standard error, such as "Could not commit the staged changes: Git exit code 128.
  fatal: bad boolean config value ...". A credential never surfaces: every URL in those lines loses its user name and
  password, and no message holds the command line.
- A fetch reads the commit of each `source:destination` destination with `for-each-ref` before and after
  `fetch --atomic`. `GitFetchResult.UpdatedRefs` lists each destination whose commit changed, in request order. A failed
  fetch returns its diagnostic, and a push whose outcome Git never reported returns its unconfirmed diagnostic. Each
  carries Git's own reason after its sentence, on the same terms as a failure the library cannot handle, so a refused
  key, an unverified host key or an unreachable remote names itself. Git writes no such line for a ref it only refuses
  to fast-forward, and that diagnostic is the sentence alone. Neither copies a remote URL of the library's own into the
  result.
- A rebase runs `git -c rebase.updateRefs=false rebase`, so it moves no other branch.
- A cherry-pick runs a plain pick. When a pick stops with `CHERRY_PICK_HEAD` present, no unmerged path and an index equal
  to HEAD, the commit was already applied: the library runs `cherry-pick --skip`, at most once per source commit. A stop
  with staged changes, such as one a hook caused, stays stopped. Skipped commits are named by stable patch ID.
- `InspectAsync` identifies both the common directory and the individual worktree administrative directory.
  A caller can watch that worktree's HEAD/index without inferring an administrative name from its absolute checkout path.
  Its status lists untracked and ignored files one by one, so in a worktree with large ignored build output it is slow.
- `LocateAsync` returns a `GitRepositoryLocation`: the worktree root and its administrative and common directories,
  from `rev-parse` alone, or null outside a repository. It reads no status, so it takes the same few Git runs in any
  worktree. A caller that needs only where a repository is uses it.
- `ReadWorktreesAsync` lists registered worktrees, their observed HEAD and branch, including unavailable locations.
  Paths the caller's policy refuses are omitted. `ReadLocalBranchesAsync` lists local branch refs and exact commit IDs.
  Neither read contacts a remote or changes Git. A failed read throws and never represents an empty inventory.
  Inventory diagnostics also fail the read: Git can omit broken refs with a warning while returning exit zero.
- Every caller of `git worktree list --porcelain` uses one parser. Incomplete or unsupported output throws, including
  newline-containing paths that the line protocol cannot represent. Callers cannot infer deletion from that failure.
- `LockWorktreeAsync` locks a linked worktree with a reason and leaves an existing lock as it is; `UnlockWorktreeAsync`
  unlocks one that is locked. `UnlockWorktreeRecordAsync` unlocks the record of a worktree whose folder may be gone:
  `git worktree prune` keeps a locked record, and its branch stays checked out there. Git refuses to remove a locked worktree, so a caller that removes its own locked worktree
  unlocks it first. `PruneWorktreesAsync` runs `git worktree prune`. `AttachWorktreeAsync` adds a worktree on a branch
  that may exist: the local branch, else a new untracked branch at `origin/<branch>`, else a new untracked branch at the
  base; the result says which ([DSA-1028](https://darkspyre.atlassian.net/browse/DSA-1028)).
- `RemoveWorktreeAsync` removes a linked worktree only when nothing would be lost and never forces.
  `ForceRemoveWorktreeAsync` removes an unlocked linked worktree whatever it holds, with `git worktree remove --force`;
  when Git fails or leaves the folder, the library deletes the folder and runs `git worktree prune`. It refuses the
  primary checkout. `RemoveOwnedWorktreeAsync` forces the same way while the worktree still holds the repository, path
  and branch a core module recorded. None of the three deletes the branch
  ([DSA-1203](https://darkspyre.atlassian.net/browse/DSA-1203)).
- A repository-relative path has no empty, `.` or `..` component.
- `GitPathChecks.NamedPathExists` reports whether a directory entry exists at a path without following a final link, so
  a new clone or worktree never takes the place of a dangling link.

### Tests

`tests/Darkspyre.Common.Git.Tests` runs against the real `git` on PATH. Every folder the tests create lives in a
per-process scratch root, `<parent>/darkspyre-common-tests-<process id>`. The parent is `AGENTDS_TEST_SCRATCH` when set,
else the stored Core `default-temp-location` setting; with neither, the tests fail at start. `GitVersionTests` writes
the Git version a run used to the test output.

## Darkspyre.Common.Pdf and Darkspyre.Common.Pdf.Pdfium

A PDF engine in two DLLs. It opens documents and inspects their pages, renders pages, extracts text with positions, and
reads bookmarks and internal links.

- `Darkspyre.Common.Pdf` is the portable contract every consumer compiles against: `IPdfEngine`, `IPdfDocument`, their
  result records, and `UnavailablePdfEngine`, which a build with no PDF implementation returns. Every coordinate is in
  points from the top-left of the page as displayed, after the page's rotation. Pixels are 8-bit RGBA, top row first,
  with no row padding.
- `Darkspyre.Common.Pdf.Pdfium` is the PDFium implementation, `PdfiumEngine`, for 64-bit macOS, Linux and Windows
  (`[SupportedOSPlatform("macos")]`, `[SupportedOSPlatform("linux")]`, `[SupportedOSPlatform("windows")]`). It holds
  the native bindings, so it is a platform implementation under the operating-system boundary rule. The bindings use
  `CULong` for C `unsigned long`, which is 64 bits on macOS and Linux and 32 bits on Windows, and every other type in
  them has one size on all three.

### Starting it

```csharp
IPdfEngine engine = new PdfiumEngine(); // on a platform without PDFium: new UnavailablePdfEngine()
PdfOpenResult open = await engine.OpenAsync(bytes, password: null, cancellationToken);
if (open.Status != PdfOpenStatus.Opened) { /* ask for a password, then open again with it */ }
await using IPdfDocument document = open.Document!;
PdfBitmap? tile = await document.RenderAsync(0, 2, new PdfPixelArea(0, 0, 512, 512), cancellationToken);
```

`Darkspyre.Common.Pdf.Pdfium` references no native package. The consumer's platform build links its runtime's PDFium
native package (`bblanchon.PDFium.macOS`, `bblanchon.PDFium.Linux` or `bblanchon.PDFium.Win32`), and
`LibraryImport("pdfium")` resolves `libpdfium.dylib`, `libpdfium.so` or `pdfium.dll` in the
load context of `Darkspyre.Common.Pdf.Pdfium.dll`. No portable code checks the operating system.

### Behaviour

- PDFium is not thread-safe. One lock per load context serializes every PDFium call, and the library is initialized on
  first use and never destroyed. A consumer shares one engine instance, so every caller in an application goes through
  one lock.
- An open copies the bytes into native memory that lives until the document is disposed. A file that needs a password
  reports `PasswordRequired` when none is given and `IncorrectPassword` when the given one fails.
- A render draws an area of a page with its annotations and form fields. The area is at most 1024 pixels a side; a
  larger page is drawn as tiles.
- Text comes as lines in reading order, each with its box. A valid blank page returns an empty list. An invalid page index
  throws `ArgumentOutOfRangeException`; failed native page/text reads throw `IOException` with
  `PDF page text could not be read.`. Search can distinguish unreadable pages from pages that need OCR.
  Links list only targets inside the document.

### Tests

`tests/Darkspyre.Common.Pdf.Tests` runs the real PDFium engine against the fixtures `three-pages.pdf` and
`three-pages-protected.pdf` (password `secret`). The test project references the three PDFium native packages, and the
runtime picks its own native file. The test class carries the three `SupportedOSPlatform` attributes.

## Darkspyre.Common.Markdown

The one Markdown safety policy every Darkspyre surface parses with, the Mermaid renderer both surfaces draw diagrams with, and
the attachment file-kind icon artwork. It references Markdig and Mermaider and no UI framework. The desktop's `MarkdownViewer`
and the mobile `MarkdownView` both build their pipelines from it.

### Starting it

```csharp
MarkdownPipelineBuilder builder = MarkdownSafety.CreateBuilder(linkSource); // null: the allow-list alone
builder.Extensions.Add(new MyRendererExtension());                         // the caller's own extensions
MarkdownPipeline pipeline = MarkdownSafety.Build(builder);                  // turns HTML off and builds
```

### Behaviour

- `CreateBuilder` takes Markdig's advanced preset without `GenericAttributesExtension` and `MediaLinkExtension`, so
  Markdown cannot add attributes such as `{onclick=x}` or embed players, and adds the link check. `Build` applies
  `DisableHtml`, so raw HTML is parsed as text, and builds the pipeline.
- `MarkdownSafety.IsAllowedTarget` allows an absolute http or https address with a host, a mailto address, and a
  relative path. It refuses an empty target, one with surrounding white space, a control character, `"`, `<`, `>` or
  `\`, and one starting `//`.
- Without a link source, a refused link or image target is emptied, so it cannot be followed or loaded, and a refused
  autolink such as `<javascript:alert(1)>` keeps no address.
- With an `IMarkdownLinkSource`, an http, https or mailto target is still checked by `IsAllowedTarget`, and every other
  target is a link only when the source's `Accepts` is true. A refused link shows as its own text, a refused image is
  emptied and a refused autolink becomes literal text. `MarkdownLinkSpan` is the span a source's `Find` returns; the
  desktop viewer uses `Find` to add links to plain text.
- `IMarkdownLinkSource.LinksCodeSpans` says whether the desktop viewer also links a code span whose whole trimmed text
  `Accepts` accepts; the default is true. `MarkdownFileTargets.Instance` is the file-path source the remote transcript
  uses: `Accepts` is true for every non-empty target without a URI scheme of two or more characters, so a relative or
  absolute path, and false for `javascript:`, `file:` and `data:` targets; its `Find` returns no spans and it links no
  code spans, so only Markdown links draw as links and what the path names is the remote Harness's decision.
- `Mermaid/` holds the diagram renderer, which has no UI types. `IMermaidRenderer.RenderSvgAsync(source, theme, token)` returns
  the SVG for a diagram, or null when it cannot be drawn. `MermaiderRenderer` is the one implementation: Mermaider draws the
  diagram, then `SvgCssFlattener` resolves the CSS custom properties and colour mixes in its SVG to literals so a renderer
  without CSS, such as Svg.Skia, draws every element. `MermaidTheme(Background, Foreground, Line, Accent, FontFamily)` holds
  the colours as `#rrggbb` strings and the family all text uses; each surface converts its own theme to it.
- `MermaidImages` draws the closed `mermaid` fences of a parsed document for a surface that shows HTML. `FencesIn(document)`
  lists their sources (a fence a streamed reply has not closed is left out), `DrawAsync(sources, theme)` draws each one not yet
  drawn on the thread pool and keeps the result by source and theme, `IsSettled` says whether every source has finished, and
  `Apply(document, theme)` replaces each drawn fence with a `MermaidImageBlock`. A renderer that returns null or throws leaves
  that fence as the code block it was. The pipeline must add `MermaidImageExtension`, which writes the block as
  `<img alt="diagram" src="data:image/svg+xml;base64,...">`. The SVG reaches the page only as base64 in `src`, never as markup,
  and an SVG in an `img` runs no script and loads nothing. The cache has no limit.
- `AttachmentIconPaths` holds the SVG artwork of the file-kind icons (`Image`, `UnavailableImage`, `Pdf`, `Office`, `Text`,
  `Other`) as markup strings in `ViewBox` `0 0 16 16`, drawn in `currentColor`. The desktop's `AttachmentPreviewIcons` and the
  phone's `FileKindIcon` both build from it.

### Tests

`tests/Darkspyre.Common.Markdown.Tests` parses links, autolinks and an attribute block with the pipeline and checks that
only web and mail links keep their targets and that no attribute reaches the HTML. `MermaidFenceRendersAsAnImageOnThePhone`
checks that a closed `mermaid` fence becomes an `img` with a base64 SVG data address and no `script`, and that a fence that
cannot be drawn and an unclosed fence stay code.

## Darkspyre.Agent.Common.UI

One library of shared Avalonia UI that any Darkspyre application can reference. It references no agent-ds project.
Each folder is its own namespace, `Darkspyre.Agent.Common.UI.<folder>`:

| Namespace | Holds |
| --- | --- |
| `.Controls` | `Forms` and `ButtonSize`, `Sizes`, `Badge`, `Spinner`, `LoopingAnimation`, `IconPicker`, `ColorPicker`, `StatusLight` and `StatusLightState`, `QuotaRing`, `PickerChip`, `TextCopy` and `CopyRequestedEventArgs`, `CopyFeedback`, `TextSelection`, `TextSelectionMode`, `TextSelectionScope`, `SelectionMenu`, `EditCommand`, `IEditCommandTarget`, `ITextEditTarget`, `EditRouting`, `RowCopy`, `Watching<TShown>` and `UiChangeSubscription`, `Remount`, `KeyedViews`, `KeyedChildren`, `UiRefresh`, `ShownList`, `PanelTabs`, `PanelTab` and `PanelTabsOverflow`, `PanelParts`, `ZoomScale` and `ZoomHost` |
| `.Icons` | `Icon`, `IconSource`, `AppIcons` (including `Refresh` and `Search` for a panel bar's icon buttons, and the Lucide `Goal` (`target`), `Trash` (`trash-2`), `Pause` (`circle-pause`) and `Resume` (`circle-play`) in `ViewBox` `0 0 24 24`), `ProjectIcons`, `PluginPanelIcons`, `AttachmentPreviewIcons` (built from `AttachmentIconPaths` in `Darkspyre.Common.Markdown`) |
| `.Dialogs` | `ModalLayer`, `FocusReturn`, `Sheet`, `ConfirmDialog`, `PaletteSheet`, `DialogPresenter` with `SheetRequest`, `ISheet` and `ConfirmationRequest`, `DialogSize` and `DialogSizes` |
| `.Errors` | `UiRegion`, `UiFailure`, `FailureView` |
| `.Composition` | `CompositionTarget`, `CompositionSlot`, `ICompositionPresenter`, `SurfaceScopeContext`, `AppearanceSection`, `IAppearanceSectionRegistry` |
| `.Themes` | `CommonTheme`, holding `ControlStyles` |
| `.Code` | `SourceView`, `DiffView`, `TextDiff` with its line types, and `TextFiles` |
| `.Markdown` | `MarkdownViewer` |
| `.Pdf` | `PdfViewer`, `PdfZoom` |
| `.Terminal` | `TerminalView`, `TerminalKeys` |
| `.Transcript` | `TranscriptPane`, transcript rows and scrolling, tool cards, preview leases, neutral presentation records and owner callbacks |
| `.Composer` | `ComposerState`, `ComposerChip`, `ComposerActions`, `PermissionLevel`, `ClipboardPaste`, `ComposerCommandLine`, the command namespace, entry, argument and prepared-offer records, `CommandMenuActions`, `CommandReviewResult` and `CommandReviewStatus`, `ModelPicker`, the model section, row and choice records, `ModelChipsState` and `ModelChipsActions`, `ModelChipsView`, `ComposerView` and `CommandMenuView` |
| `.Status` | `StatusBarState`, `StatusCount`, `StatusBarActions` and `StatusBarView` |

`TranscriptPane` draws local and remote transcripts from neutral records. Its owner supplies Markdown bindings, authorized preview reads, file actions and queue operations. The owner supplies steered prompts with their status separately from waiting prompts. A steered row shows that status and hides the queue actions. A held row offers the owner's Resend and Discard actions, whose automation ids are the row's id with `.resend` and `.discard`. A queue hold arriving after its row is removed or pane is released is cancelled through the captured owner. `AttachmentPreviewImages` shares one lazy decoded image per leased key and releases it when no shown row holds it. `FollowLatest` lives in `.Controls` and keeps a scroll viewer at the newest content until the person scrolls away.

A transcript releases its older messages in two draws. A bounded draw, whose window is already clipped or hidden, releases at once without measuring; an ordinary draw requests its release on a measured layout pass that follows the latest message, and a clipped draw defers its automatic refill of older messages until its owner confirms a shown window. Rows carry the zero-based ordinal of the first message they show, so a release cut counts visible messages. `TranscriptList.Show` takes the reasoning still arriving's transient keys as `liveReasoningKeys`; a work stretch that shares a stored member id, a tool call id or a reasoning identity with the stretch it replaces keeps a person's expansion, and a stretch whose reasoning was open elsewhere stays open across a regrouping. A reader that supplies no keys keeps each row's own expansion with no identity carry. `TranscriptMessage.ReasoningKeys` carries those transient keys in order and is not serialized.

`TranscriptPane` takes a surface automation prefix and session id. Its automation status records the first visible
layout after each show, or `hidden`; its entry and queued row ids are scoped to that pane.

`ComposerView` and `ModelChipsView` take a surface automation prefix; the composer's input, actions and model pickers
use that prefix for their automation ids. `PickerChip` applies its required id to the picker it wraps. `StatusBarView`
uses its surface prefix for status item ids, including the owner's allowance control, and tags its fixed-width
`status-automation` composition slot with that prefix. Its counters use the remaining width and clip at the trailing
controls; the token count trims when space is limited. `PanelTabs` accepts optional tab
ids and statuses. Its `InvokableToggleButton` peers invoke the same selection path as a click; the right dock uses the
same control for its panel icons.

`ComposerCommandLine` reads a `/namespace` draft with the command menu's neutral entries and keeps the text-argument rule: an entry with a text argument takes the rest of the line under that argument's name. Command reads, completion and invocation carry the captured session id and the owner's optional source. Catalogs and offers stay scoped to both; the source is null for a local session. A failed catalog read stays visible in the slash menu, and each fresh entry into `/` retries a failed root catalog once. `ComposerState`, `ComposerChip` and `ComposerActions` describe the composer's owner-fed presentation; a chip's preview is the transcript's `TranscriptPreview`, and `ClipboardPaste` carries the files, text, image or nothing a paste takes. `ModelChipsView`, `StatusBarView`, `ComposerView` and `CommandMenuView` are owner-fed presentation controls. Their records carry the values a surface shows; their action records carry only the owner's callbacks, never an SDK or host type. `ModelChipsAccess` supplies the security-access label, chosen state and unavailable tooltip. Model chips show it as a Standard/access bounded choice, or as a lock button whose owner callback opens enrollment. `ComposerView` accepts the owner's model chips and shows command messages from its state. Its `Input` lets the owner restore focus; the view never focuses itself. Its image factory creates window-bound preview images on attach and the view releases them on detach. The view prevents overlapping commands for the same session and releases that guard before an ordinary send waits. After a clearable command, the owner clears only the captured session's draft at its captured revision. The composer target carries its owner's scope, and chips carry tooltips. `ModelPicker.Show` supplies the same section and selection presentation to each owner; each section carries its title tooltip. Model chips notify the owner when their list opens and closes, and disable release while it runs. `StatusBarView` accepts the owner's allowance control and shows bottom-panel availability and visibility from its state. `PickerChip` centres a bounded or filtering picker in one chip shape while the picker keeps its own behaviour.

`TranscriptMessage.Created` carries the owner's recorded time; null produces no header. The transcript puts a centred,
muted `transcript-time` header before the first drawn timed message, a local-day change or a gap of at least 15 minutes.
The gap compares every timed message, including an answer folded into its call or a message with no row. Those
messages do not carry a header. The day and first-row rules compare the last drawn timed row, so a folded answer
cannot consume a new day's header. Untimed messages advance neither predecessor. Headers do not count as loaded
messages for older-turn prefetch. An activity stretch splits at the same boundary, keeping its absolute-position keys. `TranscriptTimeHeader.Format` labels the local day as
Today, Yesterday, the weekday within six days or the month and day. The required `TranscriptContext.FormatTime` callback formats the time of day through
the owner's local-time service.

A tool call's card takes its times from the same records: `ToolCallItem.Started` is the call message's `Created`, which
the owner records as the call starts, and `ToolCallItem.Ended` is its result message's `Created`. An open card's body
starts with a `tool-call-time` line: "Started" and the time of day, then "Running" and the time so far, or "Took" and the
time the call ran. A recorded end is final: a call whose result is in shows "Took" even while a question it opened still
waits, because answering updates that result in place and keeps its time. A card with no recorded start shows no line.
The running time counts up each second only while the card is open, attached, its call runs and it has no recorded end;
otherwise no timer runs.

`TranscriptPane.PageUp` and `PageDown` scroll its viewer by a visible page without taking focus. `TranscriptScroll.Page`
uses `FollowLatest.Page` to classify the move as the person's input, even when the composer handles the key. Paging
away stops following; paging to the bottom follows again. Paging up at the top uses the existing older-turn request.
The pane's owner also passes one `ZoomScale`, kept for that area's lifetime. `ZoomHost` wraps the transcript with a
layout transform and handles Ctrl+wheel in the tunnel: each notch changes the scale by 0.1 between 1.0 and 3.0. Plain wheel stays scrolling.
The same scale can drive a new host after a panel remount; detaching releases the host's change subscription. The scale
is in memory only, so a new application starts at 1.0 and no setting changes.

agent-ds's `Darkspyre.Agent.Plugin` references the library, so a plugin compiles against it and loads the
application's copy (agent-ds `SharedLibraries.props` excludes its runtime assets from plugin packages).

### Starting it

An application adds `new CommonTheme()` to its styles before its own. `CommonTheme` holds the common control styles,
including the panel tab (`ToggleButton.plugin-panel-tab`: muted text, an accent underline on the checked tab, the
faint colour on a disabled tab; a long title trims), the `PanelTabs` row (the background colour over a 1 px line), its
second-row size (class `second`: the Secondary text entry, 12×5 px padding), the scrolling row's text (class `scroll`:
the Titles entry), the side panel parts that `PanelParts` builds (the `panel-*` classes below), the shared composer and
status bar that `ComposerView` and `StatusBarView` draw, so a host panel takes the same fonts, sizes and colours as the
conversation, the colour picker's templates, AvaloniaEdit's Fluent templates for the `TextEditor` that `SourceView` and
`DiffView` draw with, the palette, failure-card, quota-ring and status-light styles, and the
`CompositionTarget` template. Three static hooks connect the library to its application, each set once at startup:

| Hook | Receives | Without it |
| --- | --- | --- |
| `CompositionTarget.Presenter` (`ICompositionPresenter`) | Each target entering and leaving a window, and a request for each of its four inline slots | A target shows its own content and empty slots |
| `AppearanceSection.Registry` (`IAppearanceSectionRegistry`) | Each control joining or leaving a typography section | A section changes no font |
| `UiRegion.Log` (`Action<UiFailure>`) | Every failure a region shows, and every `UiRegion.Report` no region encloses (`UiRegion.NoRegion`) | Nothing is logged |
| `FocusReturn.SetFallback(window, Func<IInputElement?>)` | A request, per window, for the element that takes focus there when a closing surface's recorded element can no longer take it and no dialog remains open | Focus stays where it is |

`ModalLayer.Attach(window)` makes Escape dismiss the topmost dialog of that window. `ModalLayer.Show` puts each
dialog's view in its own `TextSelectionScope` and focuses the view, so a drag and Select All in a dialog stay in it. It
first clears the window's selection: the window's adorner layer, which draws plain text's highlight, sits above the
modal layer, so a highlight left behind would draw over the dialog. The layer keeps its latest 16 close records with
an id, an owner-recorded outcome and a monotonic timestamp. A `Sheet` accepts an automation id and its owner records
`Saved` only after committing; closing without an outcome records `Dismissed`. Open sheets and confirmations expose
`modal` as their automation item status; the sheet close and confirmation buttons have stable automation ids.

`ModalLayer.Show` records the element the window has focused before the dialog takes focus (`FocusReturn.Capture`).
`ModalLayer.Close` moves focus only when it was in the closing dialog or nowhere, so focus the person moved elsewhere,
such as into the top dialog while one below it closes, stays. While another dialog stays open, focus stays inside the top
one: on the element the closing dialog recorded when that sits in the top dialog and is still attached, visible, enabled
and focusable, otherwise on the top dialog's view. Only when no dialog remains does focus go to the recorded element, or
to the window's fallback. Each window has its own fallback: a surface registers it with `FocusReturn.SetFallback` for
the window it attaches to and removes it with `FocusReturn.ClearFallback`, which leaves a fallback another surface set
since. `FocusReturn.Track(surface)` records the element focused before each move into
a surface from outside it, for a surface outside the modal layer such as a Prompts panel card. Focus moves with
`NavigationMethod.Unspecified`, so a container that holds focus against moves the person did not ask for still refuses
it.

The application's clipboard service handles `TextCopy.RequestedEvent` at each window: it writes the text with
`TextCopy.WriteAsync`, sets the request's `Completion` and shows the one "Copied" feedback. Without a handler, every
copy request completes false and writes nothing. The first `TextSelectionScope` the application creates installs the
window handlers of "Selection and copy" below.

### Controls and dialogs

- **`UiRegion`** is one region of a window. A failure reported inside it through `UiRegion.Report`, or thrown while
  its content is laid out, replaces the region with a `FailureView` offering Reload this area and the error details;
  the rest of the window keeps working. A failure belongs to the `Scope` that was showing: another scope shows the
  content again, and the failed scope shows its card again until Reload this area. Its style class is `ui-region`.
- **`FailureView`** is the card a failed area shows: an optional title and subtitle, a sentence, the caller's actions
  with Show details, an optional status line, and the hidden details table and stack trace.
- **`Watching<TShown>`** is a view that reads a record from its owners and renders only when the record changed. It
  subscribes to each `Owners` entry, an owner's `SubscribeChangesAsync` method group as a `UiChangeSubscription`,
  while it is in a window. One refresh runs at a time, requests during a refresh coalesce into one more, and an equal
  record renders nothing. A failing read or render goes to `UiRegion.Report`.
- **`DialogPresenter`** shows a `SheetRequest` as a `Sheet` and a `ConfirmationRequest` as a `ConfirmDialog` in one
  window's `ModalLayer`, from any thread. The returned `ISheet` closes when disposed; its `Completion` is true only
  after `Complete()`. A confirmation answers true only for an explicit confirm; a cancelled token closes it and answers
  false. `ConfirmDialog.AskAsync` takes the same cancellation token.
- **`DialogSize`** sets a dialog's width: `Narrow` 512 px, `Medium` 720 px, `Wide` 960 px. `Sheet` and
  `SheetRequest.Size` default to `Medium`; `ConfirmDialog.AskAsync` and `ConfirmationRequest.Size` default to `Narrow`.
  `DialogSizes.StyleClass` gives the size's style class (`dialog-narrow`, `dialog-medium`, `dialog-wide`), which sets
  an exact `Width` on a `Border.sheet` or `Border.alert-dialog`; a dialog that builds its own `Border.alert-dialog`
  adds that class itself. The backdrop's 24 px padding and the dialog's 24 px margin keep a dialog 48 px inside each
  window edge. `ModalLayer` caps each open dialog's `MaxWidth` at that room, so a narrower window narrows the dialog
  and its content scrolls inside. `Border.system-dashboard` keeps its own 1120 px and `Border.palette` its 560 px.
- **`StatusLight`** is a round light for a `StatusLightState`, pulsing at a pace and offset derived from its key, with
  style classes `light-active`, `light-off`, `light-failed`, `light-fallback` and `light-busy`. **`QuotaRing`** is a
  14 px gauge whose fill and colour follow the used fraction, grey with a question mark when unknown, dimmed when stale
  and pulsing while updating.
- **`PanelTabs<TKey>`** is a row of panel tabs, shown from `PanelTab<TKey>` records (`Key`, `Title`, `Checked`, and
  `Enabled`, default true; a disabled tab takes no click). `PanelTabsOverflow` sets what a row does when its titles do
  not fit. `Trim`, the default, keeps one line and trims long titles: a panel's second row. `Scroll` adds the class
  `scroll`, keeps every title whole in a sideways `ScrollViewer` with a hidden scrollbar, and moves the row sideways for
  a vertical mouse wheel (50 px a notch) as well as a trackpad's sideways scroll. `BringCheckedIntoView` scrolls a
  Scroll row to its checked tab after the next layout, and `Show` calls it when the checked tab changes; a Trim row
  does nothing. A row with no tab holds one invisible, unfocusable `placeholder` tab, so it keeps one tab's height at
  any text size.
- **`PanelParts`** builds a side panel's parts in the Git panel's look: `Bar`, `Section` and `ShowSection`,
  `CollapsibleSection` (an `Expander.panel-section` whose header keeps no fill while hovered or open; `plain-when-open`
  hides its chevron while open), `Row`, `FlatRow`, `TextButton` (24 px at the default size, taller with its text;
  primary and destructive keep their fill, every other variant is drawn as secondary), `RowButton`, `IconButton`,
  `Note`, `Status`, `Detail`, `Name` and `Tag` (tones `ok`, `warn`, `danger`). Each part's text follows one entry of
  its typography section:

  | Entry | Classes |
  | --- | --- |
  | Titles (`font-title`, `font-size-title`) | `panel-title`, `panel-selector` and its items, `panel-search`, `panel-text`, `panel-button`, `panel-row`, `panel-name`, `panel-check` (a `ToggleSwitch` or `CheckBox`), and a `scroll` row's tabs |
  | Secondary (`font-secondary`, `font-size-secondary`) | `panel-detail`, `panel-note`, `panel-status`, `panel-button.in-row`, the message of a `panel-failure` card, and a `second` row's tabs |
  | Small (`font-small`, `font-size-small`) | `panel-section-title`, `panel-count`, `panel-tag` |

  The selector, search box and text button hold the extra-small control height (`control-h-xs`) as a minimum and grow
  with their text; `panel-text` takes its height from its own `MinLines` and `MaxLines`. Layout-only classes are
  `panel-bar`, `panel-section`, `panel-flat-row`, `panel-icon` (22 px), `panel-buttons` (a `StackPanel` or `WrapPanel`
  6 px apart) and `panel-failure`, the frame a `FailureView` takes with `kind: "panel-failure"`: no box, its message
  read as a note.
- **`RowCopy`** puts the Copy items at the top of a row's `ContextMenu`: `Add` inserts Copy (the row's text,
  `TextOf`: its visible text blocks in reading order, joined by one space), then the caller's items such as Copy path,
  then a separator when the menu already had items. `Menu` builds a menu of the Copy items alone. Each item requests
  its copy from the row; a value that is null or empty copies nothing, and one that throws shows in the row's region.

### Selection and copy

Every copy leaves the library as one request: **`TextCopy.RequestAsync(source, text)`** raises
`TextCopy.RequestedEvent` from the control the text came from and returns true once the text is on the clipboard. The
window's handler, the application's clipboard service, calls **`TextCopy.WriteAsync`**. **`CopyFeedback.CopyAsync`**
requests a copy from a button and, when it succeeds, `CopyFeedback.Show` puts a check in place of the button's icon
(`AppIcons.Check`), its label ("Copied") or the code block's glyph for two seconds (`CopyFeedback.Duration`), named
Copied; a second copy restarts the two seconds.

**`TextSelectionScope`** is the root of one surface, a `Decorator` that owns the selection of every text inside it that
no inner scope owns. A left press on text clears the window's selection, anchors a new one and focuses the scope; a drag
of 4 px or more extends it across every text that joins, in the depth-first order of the visual tree. A drag held within
24 px of the top or bottom edge of the scroll viewer the anchor sits in scrolls it 20 px per move. A double click on
plain text selects a word, a triple click its whole text. Over text that joins, the pointer is the text pointer. A press
on a control, or on a skipped container, starts no selection and keeps the selection. Text joins unless it sits inside
a button, menu item, combo box or its item, tab, list or tree item, text box or tooltip, or is empty or not visible; the
nearest element whose attached `TextSelection.Mode` is not `Auto` decides instead: `Skip` keeps it out, `Include`
brings it in while a press on it still goes to its control. A plain `TextBlock` stays a `TextBlock`: the scope draws its
range in an adorner in `color-primary.brush.40`. A `SelectableTextBlock`, such as the Markdown viewer's text, shows its
range through its own selection, and gets it back when it clears it itself outside a press. `SelectedText` is the text as
shown: Markdown text gives its rendered words, a line break separates two texts, and a blank line separates texts
whose nearest containers marked `TextSelection.IsBlock` differ. A window holds one selection:
`TextSelection.CurrentScope(window)` is the scope that holds it. `HasSelectionIn(visual)` tells whether some of the
selected text lies in a given visual, such as one row of the surface. A scope is not focusable until a press that starts a
selection focuses it, and stops being focusable when it loses focus, so a press on empty space leaves a focused text
box focused.

**`EditRouting.Run(window, command)`** sends an `EditCommand` to one place: the focused `TextBox` takes every command;
else the nearest view on the focus path that implements `IEditCommandTarget` (not a scope) takes Copy and Select All,
and Cut and Paste when it is an `ITextEditTarget`; else Copy goes to the window's selection. Select All goes to the
nearest scope of the focused element, or else to the window's selection only when it lies in the top open dialog, or in
the window when no dialog is open. The window handlers the first scope installs are: the platform's Copy and Select All
keys, through `EditRouting.Run`, while no text box or `IEditCommandTarget` other than a scope is focused; a text box's own
copy and cut, through the copy request (a box with a `PasswordChar` copies and cuts nothing, revealed or not); and a
selectable text block's own copy, which copies the window's selection.

**`SelectionMenu`** holds the three shared right-click menus, set by style in `ControlStyles`, each item showing the
platform's key:

| Menu | Set on | Items |
| --- | --- | --- |
| `SelectionMenu.Text` | every `SelectableTextBlock` and `TextSelectionScope`, and the code views' editors | Copy (enabled while the window has a selection) and Select All (the scope it opened in). Opened on a view that copies its own text, both act on that view |
| `SelectionMenu.TextBox` | every `TextBox` | Cut, Copy, Paste and Select All from the box's `CanCut`, `CanCopy` and `CanPaste`; Cut and Copy are off in a secret box. Shown at an `ITextEditTarget`, it acts on that target |
| `SelectionMenu.Terminal` | the terminal | Copy, Paste and Select All, with the terminal's own keys |

The `SelectableTextBlock` style also sets its `SelectionBrush` to `color-primary.brush.40`, so both kinds of text
highlight alike.

### Resource keys

The styles and controls read these application resources through `DynamicResource` or a resource lookup, so a theme
change restyles at once. agent-ds's theme supplies all of them.

| Keys | Type |
| --- | --- |
| accent.brush, accent.brush.10, accent.brush.30, bg.brush, color-accent-foreground.brush, color-accent.brush, color-background.brush, color-border.brush, color-border.brush.40, color-border.brush.60, color-destructive.brush, color-destructive.brush.90, color-foreground.brush, color-info.brush, color-input.brush, color-muted-foreground.brush, color-muted.brush, color-popover-foreground.brush, color-popover.brush, color-primary-foreground.brush, color-primary.brush, color-primary.brush.20, color-primary.brush.40, color-primary.brush.90, color-ring.brush, color-secondary-foreground.brush, color-secondary.brush, color-secondary.brush.80, color-success.brush, color-warning.brush, danger.brush, faint.brush, line.brush, muted.brush, ok.brush, panel.brush, raised.brush, text.brush, text.brush.3, warn.brush | `IBrush` |
| danger, faint, line, ok, warn (`QuotaRing`) | `Color` |
| control-h, control-h-lg, control-h-sm, control-h-xs, font-size-body, font-size-code, font-size-control, font-size-heading-1 to font-size-heading-5, font-size-secondary, font-size-small, font-size-title | `double` |
| font-body, font-code, font-control, font-heading-1 to font-heading-5, font-secondary, font-small, font-title | `FontFamily` |
| radius, radius-lg, radius-md, radius-sm, shell-radius | `CornerRadius` |
| shadow-panel | `BoxShadows` |

The styles also restyle these Fluent resources: ComboBoxBackgroundBorderBrushUnfocused, ComboBoxBackgroundUnfocused,
ComboBoxDropDownBackground, ComboBoxDropDownBorderBrush, ComboBoxDropdownBorderPadding, ComboBoxDropdownBorderThickness,
ComboBoxDropdownContentMargin, ComboBoxPlaceHolderForeground, OverlayCornerRadius and TextControlPlaceholderOpacity.

### Document viewers

Each viewer is a `TemplatedControl` with its own API; the third-party library behind it is an implementation detail,
so replacing one changes one folder and no caller. Each viewer carries its own styles, so a host adds nothing to its
application. Colours and fonts come from these resource keys when the host supplies them, and
fall back to light or dark defaults when it does not: `panel`, `text`, `accent` and `line` as `Color`; `x.brush` and
the translucent `x.brush.NN` variants as brushes; the text entry fonts `font-body`, `font-code` and `font-heading-1` to
`font-heading-6` as `FontFamily`; and their sizes `font-size-body`, `font-size-code` and `font-size-heading-1` to
`font-size-heading-6` as `double` layout units. agent-ds supplies all of them from the theme.

`MarkdownViewer` draws every link from two more keys: `link` as a `Color`, and `link-underline` as a `bool`. A link
takes the `link` colour, else the `accent` colour, and is underlined only when `link-underline` is `true`; without the
key, or with `false`, a link is not underlined. The key is a `bool` because a host may build its resources on a thread
other than the UI thread, and the viewer makes the underline on the UI thread. The viewer follows both keys when they
change.

`MarkdownViewer` sets every text block's font from these keys after LiveMarkdown's own styles, which otherwise fix
Arial at 14 (headings 24 to 16) whatever the parent's font: paragraphs, quotes, list items, table cells and list
markers take `font-body` at `font-size-body`, a heading of level N takes `font-heading-N` at `font-size-heading-N`,
and inline code and code blocks take `font-code` at `font-size-code`. LiveMarkdown classes heading text
`Heading1` to `Heading6`, the other text `ParagraphBlock`, and list markers `ListBlockBullet` and `ListBlockNumber`.

- **`MarkdownViewer`** renders Markdown through LiveMarkdown with the policy of `Darkspyre.Common.Markdown`. Raw HTML is
  shown as text; generic attributes and media embeds are off. A link or image target that is not an absolute http or https address with a host, a mailto address
  or a relative path is emptied, so it cannot be followed or loaded. Activating an allowed link raises `LinkActivated`;
  the viewer opens nothing itself. `ActivateLink(text)` activates the first rendered link with matching text through the
  same policy as a click. A caller that sets `LinkSource` (an `IMarkdownLinkSource`) gets its own parse
  pipeline: an http, https or mailto target is still checked as above, every other target is a link only when the
  source's `Accepts` is true, and a refused link shows as its own text, not as an inert link. The source also adds
  links: each span its `Find` returns in plain text outside links, with adjacent literals searched as one text, and
  each code span whose whole trimmed text it accepts, but only when the source's `LinksCodeSpans` is true. `Find` and
  `Accepts` may run off the UI thread; a click on a link
  that is not a web or mail address activates only when `Accepts` is true for its target. Setting the source parses the
  whole text again. When the source raises `Changed`, the viewer parses the shown text again on a worker thread and
  compares its links with the drawn document's there; the UI thread draws the new document only when a link changed and
  the text is still the one shown. A change that arrives during that parse causes one more. Without a source, links
  follow the allow-list alone.
  Tables use `FittedTableNode`, registered through `MarkdownNode.Edit` after removing the built-in `TableNode`.
  Its grid shares the available width between star columns weighted by each column's longest unbroken cell text,
  limited to 4–40 characters. Every cell is a wrapping `MarkdownTextBlock`; the registered inline renderers preserve
  emphasis, links and code spans, including an over-long code word. The header class and cell borders use the viewer's
  existing fonts and palette resources. No horizontal viewer wraps the conversation or its tables.
  Selection, copy, the right-click menu and the Copy and Select All keys come from the enclosing
  `TextSelectionScope`, whose drag crosses from one viewer into the text around it; copied text is the rendered
  text. LiveMarkdown's text block ends its pointer-released handling before Avalonia raises `ContextRequested` for a
  right-click on it, so the viewer raises that request itself for a right release that reaches it unhandled, and the
  request reaches the scope's menu. Code blocks have a copy button and no syntax colouring; the button copies the code
  through `CopyFeedback.CopyAsync`, so once the code is on the clipboard it shows a check and is named Copied for two
  seconds, then the copy glyph and the name Copy return. A second press restarts the two seconds. While `Streaming` is true
  and the new text extends the old, only the tail is appended. A `mermaid` fence becomes a diagram drawn by
  `IMermaidRenderer` from `Darkspyre.Common.Markdown.Mermaid` (default `MermaiderRenderer`), rasterized with Svg.Skia. The
  viewer converts its `panel`, `text`, `line` and `accent` colours and `font-body` family to a `MermaidTheme`. A fence the
  renderer cannot draw stays a code block. Diagrams are
  drawn again when the theme changes their colours or font, and not for a resource change that leaves them as they
  were. The colour tokens are read whole on each resource or theme change and handed to LiveMarkdown as one resource
  dictionary, only when a colour differs, so a change restyles the rendered text once and an unrelated one not at all
  ([DSA-1102](https://darkspyre.atlassian.net/browse/DSA-1102)). The pipeline is `MarkdownSafety.CreateBuilder` with
  the viewer's Mermaid fences, its link-source links and LiveMarkdown's code-block span fixer, then `MarkdownSafety.Build`.
- **`SourceView`** shows read-only text in AvaloniaEdit with line numbers and TextMate highlighting chosen by file
  extension or language id. `Find` marks every case-insensitive match; `FindNext` and `FindPrevious` wrap. `GoToLine`
  scrolls to a line; asked for before the text is set, it applies when the text arrives. A new `Text` keeps the
  scroll position. The highlighter exists only while the view is in a window. The view is an `IEditCommandTarget`: the
  platform's Copy key copies the selected text through the copy request, ahead of the editor's own copy, Select All
  selects the whole file, and the right-click menu is `SelectionMenu.Text`.
- **`DiffView`** compares `OldText` and `NewText` with `TextDiff` off the UI thread, once per pair of texts, with three
  lines of context, as one unified column. Each hunk starts with a header on the background colour, `@@ -a,b +c,d @@`
  and the section it is in: the nearest old line above the hunk that starts with a letter, an underscore or a dollar
  sign, as git names it, or a Markdown heading without its hashes. Each line has one line number, the old number for a
  removed line and the new number for the others, right-aligned in a column at least 34 px wide, then a 14 px mark
  column: a minus on the danger colour, a plus on the ok colour. Removed lines sit above the added lines that replace
  them, shaded with the same colours. A last line with no line break is followed by a "No final newline" note. The
  view scrolls no further than its last row, so a diff that fits shows no scroll bar. The
  view names neither version: its caller shows which versions it compares. A null text compares as an empty file. Line
  endings take part in the comparison. Equal texts show "No text differences."; a comparison over the work limit (4
  million table cells) shows its error. `ShowHunks` shows hunks computed elsewhere, such as by a remote Harness,
  instead: it cancels a running comparison, and its headers name no section. `Find` marks every case-insensitive match and `FindNext` and `FindPrevious`
  wrap, as in `SourceView`; in both views the selected match's line sits on an accent band. Copy, Select All and the
  menu work as in `SourceView`; the gutter draws the numbers and marks, so copied lines hold neither. `TextDiff` and its
  line types are public for callers that compare without a view.
- **`TextFiles.Decode`** turns a text file's bytes into text for the viewers: UTF-8 with or without a byte order mark,
  UTF-16 or UTF-32 with one, up to `TextFiles.MaximumBytes` (8 MiB). Larger, undecodable or NUL-holding bytes throw an
  `IOException` whose message the viewers show.
- **`PanelTabs<TKey>`** is one line of `ToggleButton.plugin-panel-tab` tabs, shown from `PanelTab` records (key,
  title, checked). When the titles do not fit, a tab narrower than an equal share keeps its width and the others share
  the rest, so the row never wraps and long titles trim, with the full title as the tooltip. A title that changes
  after layout, such as a count, lays the row out again, so a tab that fits shows its whole new title. A click checks its tab
  and calls the owner, which decides the checked tab on its next `Show`. The side panel's tab row and a panel's own
  second row (class `second`) use it.
- **`PdfViewer`** shows an `IPdfDocument` the caller opened (password included) and disposes after the viewer. It has a
  toolbar (side panel, zoom out, zoom list, zoom in, page status) and a side panel with thumbnails and bookmarks.
  Pages are drawn in tiles of up to 1024 device pixels, two at a time, only near the visible area. A zoom change
  redraws the tiles; a resize that leaves the scale as it was keeps them. Find highlights are redrawn only when the
  matches, the shown match or a page's text layer change. Each page's text is
  read once in the background into transparent text lines over the page, which the surface's selection scope selects
  across; internal links scroll to their
  target. `Find`, `FindNext` and `FindPrevious` search the text read so far; `CurrentMatch` is the shown match. `Zoom` is a percentage from 50 to 400,
  fit width or fit page.
- **`TerminalView`** is a VT screen over RoyalTerminal with no process of its own. `Write` feeds the process's output
  in; the person's keystrokes come out of `InputReceived` already encoded, and `ScreenSizeChanged` reports the cell
  size when the view is resized. Both run through a transport the view owns, so RoyalTerminal starts no shell. The
  screen's background and text colours follow `panel` and `text`, and a resource pass that leaves a colour as it was
  sets nothing. The owner disposes the view when its panel closes. `TerminalView.KeysFor` gives the Copy, Paste and
  Select All keys from the platform's command modifier: Cmd+C, Cmd+V and Cmd+A with Meta, and Ctrl+Shift+C, Ctrl+Shift+V
  and Ctrl+Shift+A with Control, so Ctrl+C, Ctrl+V and Ctrl+A reach the program. RoyalTerminal keeps only Paste; the view
  runs Copy and Select All itself. Copy goes through the copy request and copies nothing with nothing selected; after
  Select All it copies the whole buffer, scrollback included, until the next press or another key. A modifier pressed
  alone keeps the Select All. `Paste` sends the clipboard's text to the program. The right-click menu is
  `SelectionMenu.Terminal`.

## Darkspyre.Mobile.Components

A Razor class library (`net11.0`, no MAUI) of what every Darkspyre mobile app's screens share. It references
`Darkspyre.Common.Markdown` and `Microsoft.AspNetCore.Components.Web`. Its web assets are served under
`_content/Darkspyre.Mobile.Components/`.

| Item | Holds |
| --- | --- |
| `MarkdownView` | Renders Markdown as HTML for transcript entries, streaming text and prompt messages. With a `FileLinkTapped` callback it keeps `MarkdownFileTargets` file-path targets as links and calls the callback on a tap |
| `wwwroot/mobile.css` | The mobile theme: light and dark colours, `header`, dense `list` and `row`, `empty`, `card`, `button`, `input`, `icon`, `error`, the Markdown styles and the code colours |
| `Icons/` | `Prompt`, the desktop's Prompts panel icon (`AppIcons.Prompt`), and Lucide icons as inline SVG components (`Camera`, `ChevronLeft`, `ChevronRight`, `Download`, `Folder`, `Image`, `LogIn`, `LogOut`, `MessageSquare`, `Monitor`, `Paperclip`, `RefreshCw`, `Send`, `Settings`, `TriangleAlert`, `X`) drawn in the current text colour; `Class` adds classes after `icon`. `FileKindIcon` (`Kind` of `FileKind` Image, Pdf, Office, Text or Other) draws the attachment file-kind icons from `AttachmentIconPaths`, the artwork the desktop's attachment icons use |
| `wwwroot/highlight/` | highlight.js 11.11.1, the common-languages build, and its licence |
| `ITextClipboard` | Plain-text device clipboard contract; a missing text value is null and native failures reach the caller |
| `wwwroot/markdown.js` | Code highlighting and copy controls, Mermaid theme and file-link interception |

### Starting it

The app's host page loads the theme and the two scripts before the Blazor script:

```html
<link rel="stylesheet" href="_content/Darkspyre.Mobile.Components/mobile.css" />
<script src="_content/Darkspyre.Mobile.Components/highlight/highlight.min.js"></script>
<script src="_content/Darkspyre.Mobile.Components/markdown.js"></script>
```

A screen writes `<MarkdownView Text="@text" />`.

### Behaviour

- A `.header` keeps its left padding at 12px unless `--window-controls-left` names a greater window-controls reach.
  The property defaults to 0px; a nonzero value leaves 12px between that reach and the header content.
- A row's `row-body` can shrink between its icons. Its `row-title` and `row-detail` are block lines, so their ellipses
  end within that body before the trailing marker, including when the lines are spans.
- `MarkdownView` parses with `MarkdownSafety.CreateBuilder` and a link source that accepts and finds nothing, plus one
  rule of its own: every image becomes its alt text, so no remote image loads. Only http, https and mailto targets stay
  links; every other link or autolink target, relative ones and `javascript:` included, shows as its own text. Raw HTML
  shows as text, and no attribute, style or embed reaches the page. The HTML is parsed again only when `Text` changes or a
  diagram has finished drawing.
- With `FileLinkTapped` set, `MarkdownView` parses with a second pipeline built on `MarkdownFileTargets`, so Markdown links
  whose targets are file paths, relative or absolute, stay links; plain text and code spans stay text. After the first
  render it calls `interceptFileLinks` once with a `DotNetObjectReference` to itself, and the script's one click listener
  turns a tap on a link that is not http, https or mailto into `FileLinkActivated`, which raises the callback instead of
  navigating. The reference is disposed with the view; a page without the function leaves taps navigating as before.
  Without the callback the view is unchanged, so the phone's file-preview screens keep showing file targets as text.
- A closed `mermaid` fence shows as a code block until it is drawn. After a render that holds one, `MarkdownView` calls
  `readMermaidTheme`, which reads `--panel`, `--text`, `--line`, `--accent` and `--font-body` from `mobile.css` as the diagram's
  `MermaidTheme` (a value that is not `#rrggbb`, or a page without the function, leaves every fence as code), draws each closed
  fence with `MermaidImages` on the thread pool, not in the render pass, and renders again with an `img` whose `src` is the SVG
  as a base64 data address. Drawn diagrams are kept by fence source and theme for the life of the app, so a streamed reply
  draws only its new fences, and a change of the system appearance redraws them in the new colours. A fence that cannot be
  drawn stays code. No SVG or other markup from a diagram enters the page (P2).
- After each render, `MarkdownView` calls `highlightNew` on its element. The function colours each `pre code` block not
  yet coloured whose `language-<name>` class names a language highlight.js knows. A block in an unknown language, or one
  highlight.js fails on, stays plain text, and a missing or failing script leaves every block plain; no error reaches
  the renderer. highlight.js wraps text in `span` classes and runs no content.
- `MarkdownView` adds one Copy code button to each displayed code block, including Mermaid fences shown as text. It copies
  the displayed DOM text through `ITextClipboard` only on activation. A successful copy shows Copied for two seconds; a
  native failure shows a fixed inline error. Drawn diagrams have no source-copy control. Disposal removes the delegated
  listener and pending feedback timers.
- A tapped link navigates the web view unless the host keeps it on the app's pages; a MAUI app uses
  `UseDarkspyreLinkPolicy` from `Darkspyre.Mobile.Maui`. A `FileLinkTapped` callback intercepts file-link taps before
  that policy sees them.
- The desktop keeps plain code blocks; only the mobile view colours them.

### Tests

No automated test of its own. The diagram drawing and the `img` output are tested in `Darkspyre.Common.Markdown.Tests`. The
rule beyond the shared policy, images as alt text, the code colouring, the link rules, the theme read from `mobile.css` and the
second render when a diagram finishes are checked by hand in a MAUI host on the iOS simulator.

## Darkspyre.Mobile.Maui

A .NET MAUI library (`net11.0-ios`) with what every Darkspyre MAUI app needs. It is
built by `Darkspyre.Mobile.slnx`. It references `Darkspyre.Mobile.Components`, `Darkspyre.OAuthBroker.Client` and
`SecureStore.iOS`, and imports the oauth-broker and SecureStore `eng/SourceReferences.targets` in its own project file.
It compiles against `Microsoft.AspNetCore.Components.WebView.Maui` without that package's build targets, which belong to
the app: they would make the library a web app with its own `_framework/blazor.modules.json`, colliding with the app's.

### Starting it

```csharp
builder.UseMauiApp<App>().AddDarkspyreMobile("com.example.app"); // the app's own stable credential service name
blazorWebView.UseDarkspyreLinkPolicy().UseDarkspyreWindowInsets();
```

### Behaviour

- **`AddDarkspyreMobile`** adds the Blazor WebView, `ITextClipboard` through MAUI's main-thread clipboard and the
  platform's `ICredentialStore` for the service name. Clipboard reads and writes are plain text; native failures propagate.
  The
  platform registration is the partial method `AddPlatformCredentials`, which each `Platforms/<platform>/` folder
  implements; on iOS it is SecureStore's `IosKeychainCredentialStore`, the app's device-only Keychain. No shared file
  names an operating system. MAUI's `SecureStorage` is not used.
- **`UseDarkspyreLinkPolicy`** keeps a `BlazorWebView` on the app's own pages. A URL outside the app's origin is
  cancelled; an http, https or mailto URL is then opened with `Launcher.Default`, so a tapped web link opens in the
  system browser. Every other scheme, including `tel:`, other apps' schemes and the app's own redirect scheme, opens
  nothing.
- **`UseDarkspyreWindowInsets`** keeps the page's `--window-controls-left` property equal to the iOS window controls'
  reach from the web view's left edge, or zero when they do not extend beyond the safe area. The web view must fill the
  window from its left edge. The platform implementation observes each document load and measures after size changes;
  it disposes the old web view's observation when its handler changes. Shared code names no operating system.
- **`WebAuthenticatorSignIn`** runs `BrokerSignIn`'s browser step through MAUI's `WebAuthenticator`; one instance is
  both its `IBrowserLauncher` and its `ISignInCallbackFactory`. Its callback's `RedirectUri` is the redirect it was
  created with. `OpenAsync` starts the system sign-in sheet on the main thread without waiting for it, and `WaitAsync`
  returns the redirect's query parameters. A sheet the person cancels makes `WaitAsync` throw
  `OperationCanceledException`. The token passed to `WaitAsync` stops the wait but cannot dismiss the sheet.

### Tests

No automated test. The Keychain write and read through `ICredentialStore`, the link policy opening an https link in
Safari, and the window's `Stopped` and `Resumed` events are checked by hand in a minimal MAUI host on the iOS simulator.
An app built with the iOS 27 SDK declares the UIKit scene life cycle: a `SceneDelegate` derived from
`MauiUISceneDelegate` and a `UIApplicationSceneManifest` in `Info.plist`, as the MAUI templates do.

## Darkspyre.Common.Workspaces

Workspace folders: a folder holding one git worktree per repository, all on one branch, each locked, and the folder
`tmp` with `tmp/home`. `WorkspaceFolders` is the one implementation that creates, inspects, removes and repairs them.
It runs every Git operation through `Darkspyre.Common.Git` and holds no state; it knows nothing of sessions or of who
uses a workspace ([DSA-1028](https://darkspyre.atlassian.net/browse/DSA-1028)).

### Starting it

```csharp
GitClient git = new(launcher, paths, locks);
WorkspaceFolders folders = new(git, paths, logger);
WorkspaceCreateResult created = await folders.CreateAsync(
    new(folder, "dsa-1/work", [new("agent-ds", agentDsRepository, "origin/dev")], SkipFailures: false),
    new WorkspaceActor($"session {sessionId}", "new session"), cancellationToken);
```

The path policy must be the Git client's own, so the library compares paths the way Git reports them. Every call takes
a `WorkspaceActor`, the acting owner and the trigger, which each log line names.

### Behaviour

- Every step writes one Information line naming its path, the actor and the trigger: creating the folder, fetching a
  base, creating, locking, unlocking and removing a worktree, deleting a branch or the folder, stashing, pruning,
  re-creating, moving an item and re-applying a stash.
- Every worktree the library makes is locked with `WorkspaceFolders.LockReason`, "Darkspyre session workspace; do not
  remove", so Git and tools that clean up worktrees leave it alone. The library unlocks a worktree just before it
  removes it.
- `CreateAsync` refuses an existing folder. For each repository in order it fetches a base that names a
  remote-tracking branch, creates the worktree at `<folder>/<name>` on the new branch and locks it; then it creates
  `tmp/home`. With `SkipFailures` a repository whose fetch or worktree fails is skipped and reported with its reason;
  otherwise, and on cancellation, the first failure undoes everything and is thrown. A creation that makes no
  worktree deletes the folder. It changes nothing outside the folder and the repositories. A repository with no
  commits is not fetched, and its worktree's new branch starts with no commits (`git worktree add --orphan`), whatever
  its base names; the repository itself still has no commits
  ([DSA-1088](https://darkspyre.atlassian.net/browse/DSA-1088)). The same rule holds for every worktree
  `Darkspyre.Common.Git` creates: a prepared worktree in a repository with no commits has a null `BaseCommit`, and its
  branch starts with none even when the repository has gained a commit by the time it is created.
- `InspectAsync` reports each configured repository as healthy (a worktree's own folder with the repository's common
  directory, locked or not), missing or broken; every other top-level folder that is a git worktree's own folder, such
  as one made for a single task, as another worktree; and every remaining top-level item except `tmp` as a stray, so
  a caller can warn instead of refusing.
- `RemoveAsync` takes a workspace folder or a single worktree and removes it whatever it holds. For each worktree it
  unlocks it, removes it with `ForceRemoveWorktreeAsync`, and deletes its local branch while the branch still names the
  head the worktree had, logging that head commit so `git branch <name> <commit>` recovers it until Git collects it.
  A workspace folder is named after the branch it was created on, so when a worktree was switched to another branch,
  `RemoveAsync` also deletes the branch named like the folder, logged the same way, unless a worktree has it checked
  out. Then it deletes the folder with whatever remains in it, such as `tmp` and `.agent-ds`. Uncommitted and untracked
  files and commits on no remote branch go with it. A detached worktree and a branch with no commits have no ref to
  delete. A failure stops the removal with an `IOException` and leaves the rest in place
  ([DSA-1203](https://darkspyre.atlassian.net/browse/DSA-1203)).
- `RepairAsync` stashes each healthy worktree's uncommitted and untracked changes (`darkspyre-repair <timestamp>`);
  moves each broken repository folder into `tmp/repaired-<yyyyMMdd-HHmmss>`; unlocks each missing worktree's record and
  prunes the repositories; re-creates each missing worktree on the branch (the local branch, else a new branch at
  `origin/<branch>`, else a new branch at the base, fetched first); locks every configured worktree, keeping existing
  locks; moves every stray item, folder or file, into the repair folder, and leaves another worktree where it is and
  reports it; then re-applies each stash by its commit and
  drops it only when it applied cleanly. A conflicting stash stays, the worktree keeps its conflicts, and the result
  names the repository, the paths and the stash commit. Nothing is deleted.

### Notes for callers

- The library does not track which workspaces an owner created. When a session ends, the caller removes every
  workspace that session created, so it records them as it creates them (Brandon, 2026-10-14).

### Tests

`tests/Darkspyre.Common.Workspaces.Tests` runs against the real `git` on PATH, in the same per-process scratch root as
the Git tests. Each test builds two repositories with bare origins.

## Darkspyre.Common.Telemetry

The independent telemetry library holds sealed primitive observation/correlation records, fixed operational enums,
a process clock and a bounded process ingress. It references .NET only. It owns no setting, privacy catalogue,
file writer, retention, read authorization, metric processing or export implementation.

`TelemetryIngressBuffer.Bind` copies authoritative code provenance into a publisher. `TryWrite` accepts only the
fixed value shape and identifier strings, copies the notice and never waits for storage or a consumer. The queue
holds at most 2,048 envelopes; a notice encodes to at most 4 KiB. Full admission drops the new notice and preserves
already queued beginnings. Each publisher exposes monotonically accumulated accepted/dropped/rejected counts, including
loss reported by its transport. The single collector takes and resets process-wide dropped and rejected deltas from the
buffer; that process-wide health's accepted count is zero.
Only the collector or a remote forwarding pump consumes `Reader`; it is not a general plugin service, and switching
that consumer does not discard the process-lifetime buffer. The queue retains no caller formatter, exception,
callback, request, plugin object or arbitrary attribute payload.

`TelemetryStamp.Capture` pairs UTC with a monotonic reading, its frequency and one process clock identity.
`TelemetryContextFlow.Enter` copies correlation into `AsyncLocal` and returns a value-only restore lease.
Detached writers and pumps suppress inherited execution context. These values grant no ownership or read authority.
`RemoteTelemetryBinding` is private bootstrap metadata: endpoint/capability arrays are copied on input and output,
and its string representation is redacted. It is never an observation or provider setting.

`TelemetryTransport.cs` declares `ITelemetryTransport` and `ITelemetryListener` in the `Darkspyre.LocalServices`
namespace, so every consumer keeps its existing imports and the neutral assembly carries no platform reference.
`LocalIpc.ListenBacklog` is the one listen backlog local listeners ask the operating system for.
On macOS a Unix socket listener that awaits `AcceptAsync` must bind a name of at least 13 characters. A shorter name
makes .NET throw on a thread-pool thread outside the awaited call when a peer connects, and the process ends.

`TelemetryFrameCodec` writes a network-order 16-byte producer UUID plus a 32-byte capability, then little-endian
length-prefixed camel-case primitive JSON. Each frame has one scope, at most 16 items and a 128 KiB encoded payload.
It checks the declared length before allocation and the 4 KiB notice bound before admitting decoded values. Capability
header copies are cleared after I/O. Authentication authority stays with the binding issuer, not the codec.

## Darkspyre.LocalServices.Contracts

The independent contract library contains service installation, ownership and subscription interfaces,
wire messages and the shared launch/package/result types. It references .NET and the neutral telemetry value library.
Consumers can use
`IServiceConnector`, `IServiceSubscription` and `IServicePlatform` without referencing the implementation,
Connect, Search or Harness. Existing types retain their namespaces.
`ServiceProtocolException` preserves the stable `Code` and, when constructed from a reported `ServiceError`, its
`ServiceReason` unchanged. Consumers compare the reported reason without parsing the formatted exception message.
A locally constructed failure has no `ServiceReason`.

`ServiceProtocol.Version` is 6. The existing handshake/discovery gate rejects a different wire version before
subscription, metadata binding or business dispatch. There is no alternate reader or telemetry-specific restart.
`ServiceProtocol.MaximumConnectionRequests` is `LocalIpc.ListenBacklog` from the telemetry library. The telemetry
transport interfaces moved to `Darkspyre.Common.Telemetry`. `LocalServicesBuild` names one build: the operating
system, the Darkspyre.LocalServices assembly version and the protocol wire. Each platform library's
`ServicePlatform.Build` exposes it with the operating system fixed in source and no runtime detection. Nothing pushes
a build into telemetry; readers pull it.
`SubscribeMessage.TelemetryBinding` and `telemetry-bind` carry copied private bootstrap values. Whole service envelopes
are never diagnostic payloads. `RequestMessage.Telemetry` carries only opaque correlation for the one protocol RequestId;
`InvokeAsync` uses that carrier's id for the request itself. An unobserved call keeps the ordinary new-id path.
`ServiceCallWait.RequestId` identifies that same call and never identifies it by operation name alone.
A correlated call delivers its actual aggregate frame wait even below `ReportedFrameWait`; ordinary call reporting and
the client's general log observer keep that threshold. Missing metadata is not an inferred zero wait.

## Darkspyre.LocalServices

The runtime implements the connector, subscription, request transport, launch budget and service drain.
It references Contracts. A subscriber library installs its verified package through `IServicePlatform`,
constructs `ServiceConnector`, and owns the returned `IServiceSubscription`. The first connection launches
the service; subsequent connections join it. The final departure starts the existing drain.
The subscriber library names the owner's folders in `ServiceFolders` at every install. The service keeps every file
it writes under the owner's Plugin data folder: its store in `<PluginData>/store`, and its registration, package cache,
connection point and scratch in the private `<PluginData>/service` the library creates. The registration records the
Model files folder, and each launch passes it as `--model-path`. Only the owner creates the folder. A program that
joins passes `CreateIfMissing` false and gets `NotInstalled` when no registration is there, and every installation
operation refuses the same way once the registration is gone.
The families are `ServiceFamily.Memory`, `Tickets`, `HostTools`, `Chromium` and `PostgreSql`. The PostgreSQL family's
owner folder is the data folder the application names when it starts `Darkspyre.PostgreSQL.Inline`; its cluster lives
under `<PluginData>/store`. Two families keep their temporary folder outside `<PluginData>/service/scratch`:
Chromium on Linux and PostgreSQL on every platform, each under a short user runtime root because of the `AF_UNIX`
address limit; `docs/local-services.md` names the roots and the native calls that supply them. On Linux the detached
launcher forwards a nonempty `XDG_RUNTIME_DIR` so a nested service selects the same root. The first-subscriber,
connect and drain deadlines are the same for every family; a backend whose store opens slowly publishes control first
and reports its store state itself.
The registration holds the store identity that the subscriber's hello and the service's store check compare. When the
owner's install creates the registration, it calls `ServicePackageInstallation.StoreIdentity` with `<PluginData>/store`.
A store already there keeps the identity it records, so the service does not refuse it with `StoreMismatch`. A folder
with no store, or an installation without the reader, gets a new identity.
`IServiceConnector.StopAsync` stops a running service: it joins without launching, sends `StopMessage`, and waits
through `IServicePlatform.WaitUntilStoppedAsync` until no process owns it. The service drains, so every connection
closes, other programs' too, and their owners connect again for their next call.
A subscription closes only when its connection fails, the service ends it or its owner disposes it:
one call's cancellation, deadline or wait behind other frames ends only that call, and no timer closes a live
connection on either side. The service host reports why each connection ended. `CloseReason` names
what closed it. A closed subscription never reconnects; its owner connects again for the next call, and a
call the close interrupted is never sent again. The service admits at most
`ServiceProtocol.MaximumConnectionRequests` requests per connection and frees a request's slot before it sends the
result. A subscription call waits for the slots its `ServiceRequestClass` needs before it is sent; a call that does not
get them within its deadline returns Failed with Busy and was never sent. The class reserves slots for the classes that
hold fewer: a write holds one of `ServiceProtocol.MaximumConnectionWrites` as well as one of the connection's requests,
so the rest are only ever given to reads, and a long save holds one of
`ServiceProtocol.MaximumConnectionLongSaves` as well, so a quick write always has the rest. The class is the caller's
own classification, it is not on the wire, and the service does not read it; a service whose store a class does not
apply to admits every operation as a read. Without the reservation, writes queued on a service's own write lock took
every slot of the connection and a read costing a few milliseconds waited its whole deadline for one
([DSA-1291](https://darkspyre.atlassian.net/browse/DSA-1291)). `docs/local-services.md` describes the write rules.
The application Host does not register, install or start the service.
The package cache copies a payload into a staging folder and syncs each file with `ServiceFileSystem.SyncFile`. It then
flushes the device once with `ServiceFileSystem.FlushDevice` and only after that publishes the build by rename. On macOS
the one flush is F_FULLFSYNC; on Linux and Windows the per-file sync already flushes the device.
Only an owner installation selects its build as preferred and removes cached builds that no launch or running service
pins. A join-only installation reads the registration without installing, selecting, changing Model files or collecting.
An owner whose cached build was removed reinstalls it from its complete immutable source.

`RequiredBuildDigest` constrains successful data connections to the paired payload. Stop still authenticates the same
store/layout with any digest so the existing drain can release a different owner. A startup input is opaque copied bytes
in the separate private `startup-state.json`, published under the catalog lock before preferred selection. A new process
acquires family/store ownership, validates its digest is still preferred and captures the input under that lock. Completion
compare-clears only the named operation. Null input never deletes state, and registration.json keeps its original shape.
`IServiceOwner.PackageDirectory` publishes the verified immutable payload location from the adopted launch pin.
Backend readers use that directory for their packaged metadata; they do not derive payload paths from the cache root.

The platform installation prepares a private per-attempt stdout/stderr file before launch. Standard input stays detached.
A private attempt identity under runtime/attempts records its digest and start time. Only the actual native Completion
marks exit observed; budget accounting and backend Complete do not. The catalog-locked cleanup preserves active/unknown
attempts and the latest complete failure pair per digest, even after disposable cache collection. A valid typed failure
wins over an exit code of zero. Cleanup failure retains attribution and never replaces the process result.
`WriteStartupFailureAsync` publishes a safe typed summary for the validated start through one `ServiceStartupFiles` writer.
The writer derives its destination and validates attempt, build and output identity, without requiring ownership first.
`ReadStartupFailureAsync` transports copied owner evidence opaquely. The connector preserves the failed observed attempt's
stage/code/output and does not substitute an unrelated older attempt. Domain initialization can use the early authenticated
transport while ordinary domain requests remain fenced by the service.

`TryInspectStoppedStoreAsync` holds the existing family/store leases without launching, publishing or changing preference.
The service-owned consumer can inspect its database read-only during that lease. An active owner returns no lease.
Both the live owner and stopped inspection read copied opaque committed state through `ReadStoreStateAsync`.
The live owner or the exclusive stopped-store inspection publishes the complete `store/owner-state.json` through
`PublishStoreStateAsync`. A domain restores a retained committed record under the stopped-store lease before launching
its retained reader. The existing private-file publisher flushes data, atomically replaces the record and makes the
directory replacement durable before acknowledging it.
The record has no discovery-size cap. Existing discovery, registration and startup callers retain their explicit size limits.
An inspection removes its exact retired owner folder through `RemoveOwnerFolderAsync` while retaining its native leases.
The caller must prevent new subscriptions and authorize that root's retirement. Windows stopped inspections share deletion
on their ownership handles for this operation; normal ownership and package-pin sharing stay unchanged.
Request deadline `ServiceProtocol.NoDeadlineMilliseconds` (0) means caller/subscription lifetime; cancellation, revocation,
drain and shutdown remain effective. Positive request deadlines retain their meaning, and negative values are invalid.
Transport setup keeps `ConnectDeadline` and the original connector contract.

`TelemetryTransportPump` is the sole background reader of its process ingress and sends only immediately available
batches partitioned by producer and scope. Its private route entries borrow only that buffer's actual primitive
publisher for health, verified through the Common implementation boundary; arbitrary ingress implementations and
plugin/module callbacks are refused. Frames read the same publisher's current loss counts, never sequence-as-loss.
An issued binding update replaces only that producer's stream. Withdrawal matches the retained prior issued value,
so stale cleanup cannot remove a replacement. Withdrawal releases the health reference. Failed streams do not reconnect
or replay business work. Pump startup suppresses invocation execution context; callers never await its frame I/O.
No scope registry, signal processor, file writer or detached service is created by this transport.

`ServiceControlHost` takes the composed platform transport and fixed producer component. Every host in a process shares
one primitive ingress/pump. A connection attaches its copied issued binding and actual library publisher on subscribe or
publication update; explicit withdrawal/close removes only that issued route. The process owner calls
`CompleteProcessTelemetryAsync` after joining its control hosts. One host's disposal never closes another host's pump.
`ServiceRequestContext.Timing` observes receipt, true body completion and actual handler start/end on the service clock.
`ServiceControlHost.RequestStoppedBeforeHandler` hands a service the same timing for a request stopped before its handler
starts, so it can log one that never reached it.
The handler's existing settlement publishes only copied intervals and a fixed outcome before result-body transport;
Search's domain dispatcher does not duplicate those boundaries. Missing transport/binding or an explicitly unbound
scope produces no owned server notice. It never delays, retries or changes ordinary request work.

## Darkspyre.LocalServices.Platform.MacOS, Linux and Windows

Each platform library implements `IServicePlatform` and owns locks, the service listener and detached launch.
The paired `Darkspyre.Common.LocalIpc.Platform.<OS>` library holds the native file calls, the private-directory,
thread-directory, file-lease and peer-verification helpers, and the `ITelemetryTransport` implementation with an
ephemeral same-user channel below the supplied scratch location, without service discovery/installation. Mac/Linux
reuse their private directories, short socket addressing and peer-UID checks. Windows reuses the private directory,
pipe ACL/name and peer-SID checks. The platform library references its LocalIpc library, and internal helpers cross
the two assemblies through `InternalsVisibleTo`.
The listener owns its endpoint resources; the accepting owner disposes transferred streams. Opaque endpoint bytes are
private bootstrap data. Capability authentication and telemetry policy remain outside the platform implementation. It references LocalIpc, Contracts and Runtime. `build/LocalServices/ServicePlatform.props` selects the
implementation from the target RID. The runtime and contracts contain no platform selection.
The libraries build from Common without Harness build imports. The disposable fixture executable lives
in `tests/Darkspyre.LocalServices.TestBackend`; AgentDSPlugins retains its existing lifecycle tests.
`tests/Darkspyre.LocalServices.Platform.Windows.Tests` covers the Windows driver's private access control list. Its
checks run on Windows only, because .NET's Windows principal types throw `PlatformNotSupportedException` on every
other operating system; each one returns at once elsewhere and proves nothing there.
The Chromium sandbox tests share the isolated installation fixture through friend access to the runtime and platform
libraries. They never install into the application's per-user service cache.
The Linux implementation supports glibc on x64 and ARM64. It selects the architecture's file-status
layout and directory/no-follow open flags inside the Linux library. Consumers use the same contracts.
Each platform reaches the connection point by a short name, so a long Plugin data path works: macOS binds and connects
from inside the runtime directory through the calling thread's own working folder (`pthread_fchdir_np`), Linux through
the directory's `/proc/self/fd` entry, and Windows through a pipe name hashed from the runtime folder and the user.
On macOS a private directory opens with `O_NOFOLLOW_ANY` on the permitted path. Missing components are created from the
nearest existing ancestor opened the same way. The leaf stays owner-only, mode 0700, without an extended ACL, and on a
host-local filesystem. The macOS installer uses `HOME` when `UserProfile` resolves to an empty string; the launcher
still validates the full home path.

The .NET runtime creates its diagnostic socket in `TMPDIR`, and on macOS a scratch folder under Plugin data is too
long for it, so no diagnostic tool can attach by process id. The macOS launcher therefore also gives the `Memory`
family, the Search service, `DOTNET_DiagnosticPorts=<PluginData>/service/diag,nosuspend`. The service never waits for
a tool; its runtime connects whenever one listens on that path:
`dotnet-counters collect --diagnostic-port <PluginData>/service/diag --counters System.Runtime`. The port stays under
Plugin data because whoever listens on it controls the service's diagnostics: an application's command sandbox denies
that folder, so the tool runs outside the sandbox. A Plugin data path that puts the port past the 104-byte socket
address has no diagnostic connection. Temporary files stay in the scratch folder.

[Local service contracts and lifecycle](docs/local-services.md) describes the wire, installation and
ownership behavior. The [shared service design](https://darkspyre.atlassian.net/browse/DSA-855) records this boundary.

## Darkspyre.Common.LocalIpc.Platform.MacOS, Linux and Windows

Each library holds the same-user IPC primitives its operating system's service path and telemetry transport share:
the native syscall wrappers, the private directory and its file lease, the peer check (`MacPeerVerification` /
`LinuxPeerVerification` through `getpeereid`/`SO_PEERCRED`, `WindowsPipeIdentity` through the pipe and process tokens,
`WindowsPipeFactory` for the hashed pipe name and its ACL) and the `ITelemetryTransport` implementation. The service
listeners stay in `Darkspyre.LocalServices.Platform.<OS>` and reach these helpers by reference; telemetry owners
construct the transport directly. The sockets listen with `LocalIpc.ListenBacklog`. No service discovery,
installation, telemetry policy or OS branching for consumers lives here. The neutral `Darkspyre.Common.LocalIpc`
library holds the shared `ServiceDirectory` abstraction and `IServicePackageLease`; `Darkspyre.LocalServices` and the
Linux/Windows LocalIpc libraries reference it, `Darkspyre.LocalServices.Contracts` carries the lease contract for
service consumers, and no LocalIpc library references `Darkspyre.LocalServices` or its contracts.

`MacProcessIncarnation` reads the current process's audit token and a connected socket peer's kernel audit token. It
formats each as a process id and pid version and extracts the process id from an incarnation.

## LocalServices packaging tool

`build/Darkspyre.LocalServices.Packaging` supplies the shared `ServicePackageBuild` API and a
`finalize <directory>` CLI. It captures actual service files through the existing platform file seam.
Its portable DLL selects the running OS inside its composition and needs no Harness or Search dependency.
The tool runs during builds/signing and is excluded from subscriber payloads.

Mac signers sign inner files first, then refresh each `service/manifest.json` from its sibling
`service/payload/`. The helper processes deepest paths first, with an ordinal tie-break, so each enclosing inventory
measures the final bytes of the manifests nested in its payload. It writes changed canonical inventories only and
returns their paths in that order.
The signer signs those manifests before sealing/verifying the containing package. Unchanged retained
copies keep their bytes and signatures. Runtime installation verifies the final manifest and every
payload file through the existing immutable cache. This ordering follows
[DSA-855](https://darkspyre.atlassian.net/browse/DSA-855), Tech Design section 5.12.4a.
